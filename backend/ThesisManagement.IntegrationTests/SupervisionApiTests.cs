using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Application.Supervision;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Infrastructure.Authentication;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed partial class AuthenticationApiTests
{
    private async Task SeedRosterAsync()
    {
        await using var scope = _factory!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ThesisDbContext>();
        var admin = await db.DomainUsers.OfType<Admin>().SingleAsync();
        var other = admin.CreateLecturer("other", "Giảng viên khác", new Department("Math"));
        db.Add(other);
        foreach (var id in new[] { other.Id, _ids["Student"], _ids["Lecturer"] })
            db.Roster.Add(new RosterEntry(admin.Id, "2026", id));
        await db.SaveChangesAsync();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        Assert.True((await manager.CreateAsync(new IdentityAccount(other, "other@campus.test"), _input)).Succeeded);
    }

    [MySqlFact]
    public async Task RoundImportsCreditsAndRestrictsDecisionsToSelectedLecturer()
    {
        await SeedRosterAsync();
        await LoginAsync("Admin");
        var now = DateTimeOffset.UtcNow;
        var milestones = Enum.GetValues<MilestoneType>()
            .Select(t => new MilestoneDto(t, now.AddDays((int)t).AddHours(-1))).ToArray();
        var create = await _client.PostAsJsonAsync("/api/rounds", new CreateRoundRequest("R", "2026", milestones));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var round = (await create.Content.ReadFromJsonAsync<RoundDto>())!;
        var url = $"/api/rounds/{round.Id}";
        var path = url + "/supervision";
        var lecturerId = _ids["Lecturer"];
        var studentId = _ids["Student"];
        Assert.True(Assert.Single((await _client.GetFromJsonAsync<EligibilityDto[]>(url + "/eligibility"))!).NeedsCreditData);
        using var csv = new MultipartFormDataContent();
        csv.Add(new StringContent("StudentCode,RemainingCredits\n001,9"), "file", "credits.csv");
        (await _client.PostAsync(url + "/credits", csv)).EnsureSuccessStatusCode();
        (await _client.PutAsJsonAsync($"{url}/quotas/{lecturerId}", new { capacity = 1 })).EnsureSuccessStatusCode();
        (await _client.PostAsync(url + "/open", null)).EnsureSuccessStatusCode();
        (await _client.PutAsJsonAsync(url + "/milestones",
            new MilestoneDto(MilestoneType.RegistrationEnd, now.AddHours(6)))).EnsureSuccessStatusCode();

        await LoginAsync("Student");
        Assert.Equal(round.Id, Assert.Single((await _client.GetFromJsonAsync<RoundSummary[]>("/api/rounds"))!).Id);
        Assert.False((await _client.GetFromJsonAsync<EligibilityDto>(url + "/eligibility/me"))!.IsEligible);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(url + "/eligibility")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.GetAsync(path + "/lecturers")).StatusCode);
        var input = new { lecturerId, message = "Xin hướng dẫn" };
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(path + "/requests", input)).StatusCode);
        await LoginAsync("Admin");
        (await _client.PutAsJsonAsync($"{url}/credits/{studentId}", new { remainingCredits = 8 })).EnsureSuccessStatusCode();
        await LoginAsync("Student");
        Assert.Contains((await _client.GetFromJsonAsync<LecturerDto[]>(path + "/lecturers"))!,
            l => l.Id == lecturerId && l.Remaining == 1);
        var submit = await _client.PostAsJsonAsync(path + "/requests", input);
        submit.EnsureSuccessStatusCode();
        var request = (await submit.Content.ReadFromJsonAsync<RequestDto>())!;
        var decision = $"{path}/requests/{request.Id}";
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(path + "/requests", input)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsync(decision + "/approve", null)).StatusCode);

        var other = await _client.PostAsJsonAsync("/api/auth/login", new { email = "other@campus.test", password = _input });
        var login = (await other.Content.ReadFromJsonAsync<LoginResponse>())!;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        Assert.Empty((await _client.GetFromJsonAsync<RequestDto[]>(path + "/pending"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PostAsync(decision + "/approve", null)).StatusCode);
        Assert.Empty((await _client.GetFromJsonAsync<AlertDto[]>("/api/supervision/notifications"))!);

        await LoginAsync("Lecturer");
        Assert.Equal(input.message, Assert.Single((await _client.GetFromJsonAsync<RequestDto[]>(path + "/pending"))!).Message);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _client.PostAsJsonAsync(decision + "/reject", new { reason = " " })).StatusCode);
        (await _client.PostAsJsonAsync(decision + "/reject", new { reason = "Đổi đề tài" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync(decision + "/approve", null)).StatusCode);
        await LoginAsync("Student");
        var retry = await _client.PostAsJsonAsync(path + "/requests", input);
        retry.EnsureSuccessStatusCode();
        var next = (await retry.Content.ReadFromJsonAsync<RequestDto>())!;
        await LoginAsync("Lecturer");
        var approved = await _client.PostAsync($"{path}/requests/{next.Id}/approve", null);
        approved.EnsureSuccessStatusCode();
        var thesisId = (await approved.Content.ReadFromJsonAsync<RequestDto>())!.ThesisId;
        Assert.NotNull(thesisId);
        await LoginAsync("Student");
        var history = (await _client.GetFromJsonAsync<RequestDto[]>(path + "/mine"))!;
        Assert.Equal("Đổi đề tài", history[0].RejectionReason);
        Assert.Null(history[0].ThesisId);
        Assert.Equal(thesisId, history[1].ThesisId);
        Assert.Equal(2, (await _client.GetFromJsonAsync<AlertDto[]>("/api/supervision/notifications"))!.Length);
        await using var check = _database!.CreateContext();
        Assert.Equal(4, await check.Set<RegistrationEvent>().CountAsync());
    }

    [MySqlFact]
    public async Task OpenApiProtectsRoundAndSupervisionRoutes()
    {
        using var schema = await _client.GetFromJsonAsync<JsonDocument>("/openapi/v1.json");
        var paths = schema!.RootElement.GetProperty("paths");
        foreach (var route in new[] { "/api/rounds", "/api/rounds/{roundId}/credits",
            "/api/rounds/{roundId}/supervision/requests", "/api/rounds/{roundId}/supervision/requests/{requestId}/approve" })
            Assert.True(paths.GetProperty(route).GetProperty("post").GetProperty("security")[0].TryGetProperty("Bearer", out _));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/supervision/notifications")).StatusCode);
    }
}
