using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Progress;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed class PrivateFileTests
{
    [Theory]
    [InlineData("../x.txt", "text/plain", "abc", 8)]
    [InlineData("a.txt", "text/plain", "abc", 2)]
    [InlineData("a.txt", "text/plain", "", 10)]
    [InlineData("a.pdf", "application/pdf", "%PDF-1.7 fake %%EOF", 100)]
    [InlineData("a.pdf", "text/plain", "abc", 8)]
    [InlineData("a.exe", "text/plain", "abc", 8)]
    public async Task InvalidFilesNeverReachStorage(string name, string mime, string body, int limit)
    {
        await using var db = new ThesisDbContext(new DbContextOptionsBuilder<ThesisDbContext>().Options);
        using var content = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(body));
        await Assert.ThrowsAsync<UploadException>(() =>
            new PrivateFiles(db).StageAsync(new Upload(name, mime, content), limit, false, default));
    }
}
