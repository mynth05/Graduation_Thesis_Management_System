namespace ThesisManagement.Domain.ValueObjects;

public sealed record FileRef
{
    public FileRef(string fileName, string contentType, long sizeBytes, string storageKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        StorageKey = storageKey;
    }

    public string FileName { get; }
    public string ContentType { get; }
    public long SizeBytes { get; }
    public string StorageKey { get; }
    public bool IsPdf => FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
        && ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase);
}
