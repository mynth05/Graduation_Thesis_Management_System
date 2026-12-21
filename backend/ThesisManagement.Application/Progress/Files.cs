using ThesisManagement.Domain.ValueObjects;

namespace ThesisManagement.Application.Progress;

public sealed record Upload(string Name, string ContentType, Stream Content);
public sealed record FilePolicy(int ChatBytes = 10 * 1024 * 1024, int ProgressBytes = 20 * 1024 * 1024);
public sealed record Download(FileRef File, byte[] Bytes);

public interface IPrivateFiles
{
    Task<FileRef> StageAsync(Upload input, long limit, bool pdfOnly, CancellationToken token);
    Task<Download> ReadAsync(FileRef file, CancellationToken token);
}

public sealed class UploadException(string message, Exception? inner = null) : Exception(message, inner);
