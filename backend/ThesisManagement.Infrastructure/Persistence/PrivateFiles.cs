using System.Buffers;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.ValueObjects;
using UglyToad.PdfPig;

namespace ThesisManagement.Infrastructure.Persistence;

internal sealed record FilePart(Guid FileId, int Position, byte[] Data);

internal sealed class FilePartMapping : IEntityTypeConfiguration<FilePart>
{
    public void Configure(EntityTypeBuilder<FilePart> builder)
    {
        builder.ToTable("PrivateFileParts");
        builder.HasKey(p => new { p.FileId, p.Position });
        builder.Property(p => p.Data).HasColumnType("longblob");
    }
}

public sealed class PrivateFiles(ThesisDbContext db) : IPrivateFiles
{
    private const int PartSize = 1024 * 1024;

    public async Task<FileRef> StageAsync(Upload input, long limit, bool pdfOnly, CancellationToken token)
    {
        var name = input.Name;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name != name.Trim() ||
            name.IndexOfAny(['/', '\\', ':', '"', '*', '?', '<', '>', '|']) >= 0 || name.Any(char.IsControl))
            throw new UploadException("Invalid file name.");

        var pdf = name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
        if (!pdf && (pdfOnly || !name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
            throw new UploadException("Invalid extension.");
        var mime = pdf ? "application/pdf" : "text/plain";
        if (!string.Equals(input.ContentType.Split(';')[0].Trim(), mime, StringComparison.OrdinalIgnoreCase))
            throw new UploadException("Invalid content type.");

        using var data = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            int count;
            while ((count = await input.Content.ReadAsync(buffer.AsMemory(), token)) > 0)
            {
                if (data.Length + count > limit) throw new UploadException("File too large.");
                data.Write(buffer, 0, count);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
        if (data.Length == 0) throw new UploadException("Empty file.");
        Validate(data, pdf);
        var key = Guid.NewGuid();
        for (var offset = 0; offset < data.Length; offset += PartSize)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(PartSize, (int)data.Length - offset);
            db.Add(new FilePart(key, offset / PartSize, data.GetBuffer().AsSpan(offset, length).ToArray()));
        }
        return new FileRef(name, mime, data.Length, key.ToString("N"));
    }

    private static void Validate(MemoryStream data, bool pdf)
    {
        var bytes = data.GetBuffer().AsSpan(0, (int)data.Length);
        if (!pdf)
        {
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException ex) { throw new UploadException("Invalid UTF-8.", ex); }
            if (text.Any(c => char.IsControl(c) && !char.IsWhiteSpace(c)))
                throw new UploadException("Binary content.");
            return;
        }
        if (!bytes.StartsWith("%PDF-"u8) || !Encoding.ASCII.GetString(bytes[^Math.Min(1024, bytes.Length)..])
                .TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal))
            throw new UploadException("Invalid PDF.");
        data.Position = 0;
        try
        {
            using var document = PdfDocument.Open(data, new ParsingOptions { UseLenientParsing = false });
            if (document.IsEncrypted || document.NumberOfPages < 1) throw new InvalidDataException();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
        {
            throw new UploadException("Unreadable PDF.", ex);
        }
    }

    public async Task<Download> ReadAsync(FileRef file, CancellationToken token)
    {
        if (!Guid.TryParseExact(file.StorageKey, "N", out var key)) throw new KeyNotFoundException();
        var parts = db.Set<FilePart>().AsNoTracking().Where(p => p.FileId == key).OrderBy(p => p.Position);
        using var result = new MemoryStream();
        await foreach (var part in parts.AsAsyncEnumerable().WithCancellation(token))
            result.Write(part.Data);
        if (result.Length != file.SizeBytes) throw new KeyNotFoundException();
        return new Download(file, result.ToArray());
    }
}
