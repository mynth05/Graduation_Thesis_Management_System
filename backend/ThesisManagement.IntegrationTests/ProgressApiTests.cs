using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Progress;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using UglyToad.PdfPig.Writer;

namespace ThesisManagement.IntegrationTests;

public sealed partial class AuthenticationApiTests
{
    private async Task<(Guid Thesis, Guid Room)> SeedThesisAsync()
    {
        await using var db = _database!.CreateContext();
        var now = DateTimeOffset.UtcNow;
        var lecturer = await db.DomainUsers.OfType<Lecturer>().SingleAsync();
        var student = await db.DomainUsers.OfType<Student>().SingleAsync();
        var round = new ThesisRound("R", "2026", Enum.GetValues<MilestoneType>()
            .Select(t => new Milestone(t, now.AddDays((int)t).AddHours(-1))));
        var entry = round.Enroll(student, 8, now);
        var quota = round.SetQuota(lecturer, 1, now);
        round.Open(now);
        var thesis = entry.Register(quota, now).Approve(now);
        db.Add(round);
        await db.SaveChangesAsync();
        return (thesis.Id, thesis.Chat.Id);
    }

    private async Task<HttpResponseMessage> UploadAsync(string url, string field, string text, byte[] bytes,
        bool pdf = false)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(text), field);
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(pdf ? "application/pdf" : "text/plain");
        form.Add(file, "file", pdf ? "report.pdf" : "notes.txt");
        return await _client.PostAsync(url, form);
    }

    [MySqlFact]
    public async Task VersionsDraftVisibilityPublicationAndFinalPdfSurviveReload()
    {
        var (id, _) = await SeedThesisAsync();
        var url = $"/api/theses/{id}";
        var first = url + "/stages/1";
        var builder = new PdfDocumentBuilder();
        builder.AddPage(200, 200);
        var pdf = builder.Build();
        await LoginAsync("Student");
        Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(url + "/final", "title", "A", pdf, true)).StatusCode);
        var v1 = await UploadAsync(first + "/submissions", "summary", "A", "one"u8.ToArray());
        v1.EnsureSuccessStatusCode();
        var v2 = await UploadAsync(first + "/submissions", "summary", "B", "two"u8.ToArray());
        v2.EnsureSuccessStatusCode();
        var version = (await v2.Content.ReadFromJsonAsync<VersionDto>())!;
        Assert.Equal(2, version.Version);
        var file = $"{url}/submissions/{version.Id}/file";
        await LoginAsync("Admin");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(file)).StatusCode);
        await LoginAsync("Lecturer");
        Assert.Equal("two", await _client.GetStringAsync(file));
        (await _client.PutAsJsonAsync(first + "/draft", new { content = "draft" })).EnsureSuccessStatusCode();
        await LoginAsync("Student");
        var view = (await _client.GetFromJsonAsync<ThesisDto>(url))!;
        Assert.Null(view.Stages[0].Comment);
        Assert.Equal("B", view.Stages[0].Versions.Last().Summary);
        Assert.Null((await _client.GetFromJsonAsync<StudentOutcome>(url + "/published"))!.First);
        await LoginAsync("Lecturer");
        (await _client.PostAsJsonAsync(first + "/publish", new { })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,
            (await _client.PutAsJsonAsync(first + "/draft", new { content = "edit" })).StatusCode);
        // Chưa có bài và còn hạn nộp thì chưa được công bố.
        Assert.Equal(HttpStatusCode.Conflict,
            (await _client.PostAsJsonAsync(url + "/stages/2/publish", new { content = "Chưa nộp" })).StatusCode);
        await LoginAsync("Student");
        (await UploadAsync(url + "/stages/2/submissions", "summary", "C", "three"u8.ToArray())).EnsureSuccessStatusCode();
        await LoginAsync("Lecturer");
        (await _client.PostAsJsonAsync(url + "/stages/2/publish", new { content = "Đạt" })).EnsureSuccessStatusCode();
        await LoginAsync("Student");
        var published = (await _client.GetFromJsonAsync<StudentOutcome>(url + "/published"))!;
        Assert.False(published.Second!.MissingSubmission);
        Assert.Null(published.Outcome);
        Assert.Equal(HttpStatusCode.Conflict,
            (await UploadAsync(first + "/submissions", "summary", "Late", "late"u8.ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await UploadAsync(url + "/final", "title", "A", "fake"u8.ToArray(), true)).StatusCode);
        (await UploadAsync(url + "/final", "title", "A", pdf, true)).EnsureSuccessStatusCode();
        (await UploadAsync(url + "/final", "title", "B", pdf, true)).EnsureSuccessStatusCode();
        var snapshot = (await _client.GetFromJsonAsync<ThesisDto>(url))!;
        var final = snapshot.FinalReports.Last();
        Assert.Equal(final.Id, snapshot.OfficialReportId);
        Assert.True(snapshot.CanSubmitFinal);
        Assert.True(snapshot.MaxPdfBytes > 0);
        Assert.Equal(2, final.Version);
        Assert.Equal("B", final.Title);
        Assert.Equal(pdf, await _client.GetByteArrayAsync($"{url}/submissions/{final.Id}/file"));
    }

    [MySqlFact]
    public async Task ChatFilesAndHistoryExcludeAdmin()
    {
        var (_, room) = await SeedThesisAsync();
        var url = $"/api/chats/{room}/messages";
        await LoginAsync("Student");
        var listed = Assert.Single((await _client.GetFromJsonAsync<RoomDto[]>("/api/chats"))!);
        Assert.Equal(room, listed.Id);
        Assert.False(string.IsNullOrWhiteSpace(listed.Round));
        var response = await UploadAsync(url, "body", "Hello", "file"u8.ToArray());
        response.EnsureSuccessStatusCode();
        var message = (await response.Content.ReadFromJsonAsync<MessageDto>())!;
        var file = $"{url}/{message.Id}/file";
        await LoginAsync("Lecturer");
        Assert.Equal("Hello", Assert.Single((await _client.GetFromJsonAsync<MessageDto[]>(url))!).Body);
        Assert.Equal("file", await _client.GetStringAsync(file));
        var notice = Assert.Single((await _client.GetFromJsonAsync<NoticeDto[]>("/api/notifications"))!,
            n => n.Type == NotificationType.Chat);
        Assert.Null(notice.ReadAt);
        var mark = $"/api/notifications/{notice.Id}/read";
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(mark, null)).StatusCode);
        var refreshed = await _client.GetFromJsonAsync<NoticeDto[]>("/api/notifications");
        Assert.NotNull(refreshed!.Single(n => n.Id == notice.Id).ReadAt);
        await LoginAsync("Admin");
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PutAsync(mark, null)).StatusCode);
        Assert.Empty((await _client.GetFromJsonAsync<RoomDto[]>("/api/chats"))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(file)).StatusCode);
    }
}
