using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Defense;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ThesisManagement.Application.Accounts;
using ThesisManagement.Application.Authentication;
using ThesisManagement.Application.Progress;
using ThesisManagement.Application.Results;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;
using ThesisManagement.Infrastructure.Authentication;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed partial class AuthenticationApiTests
{
    [MySqlFact]
    public async Task ManagedStudentLosesSessionOnLockAndMustUseResetPassword()
    {
        await LoginAsync("Admin");
        const string email = "created@campus.test";
        var response = await _client.PostAsJsonAsync("/api/accounts?academicYear=2026",
            new AccountInput("Sinh viên mới", "202601", email, AccountKind.Student, "IT"));
        var created = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CreatedAccount>();
        var path = $"/api/accounts/{created!.Account.Id}";
        using var student = _factory!.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        Task<HttpResponseMessage> Login(string password) =>
            student.PostAsJsonAsync("/api/auth/login", new { email, password });
        var login = await (await Login(created.InitialPassword)).Content.ReadFromJsonAsync<LoginResponse>();
        student.DefaultRequestHeaders.Authorization = new("Bearer", login!.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/api/auth/me")).StatusCode);
        (await _client.PostAsync(path + "/lock", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await student.GetAsync("/api/auth/me")).StatusCode);
        (await _client.PostAsync(path + "/unlock", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await student.GetAsync("/api/auth/me")).StatusCode);
        student.DefaultRequestHeaders.Authorization = null;
        var reset = await _client.PostAsync(path + "/password", null);
        var fresh = await reset.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<NewPassword>();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(created.InitialPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(fresh!.Password)).StatusCode);
    }
}

public sealed partial class ThesisLifecycleTests
{
    [MySqlFact]
    public async Task StudentApiShowsOnlyOwnPublishedReviewAndCorrectedGrades()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var thesis = Reviewed("01");
        var other = Begin("02");
        await SaveAsync(database, thesis, other);
        _clock.Now = Day(6.5);
        await ScheduleAsync(database, thesis);
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Rounds:DefaultCapacity", "3");
            builder.UseSetting("ConnectionStrings:Thesis", database.ConnectionString);
            builder.UseSetting("Authentication:AllowedEmailDomains:0", "campus.test");
            builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        });
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        async Task Authenticate(User user)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
            var email = user.AccountName + "@campus.test";
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20)) + "aA1!";
            Assert.True((await manager.CreateAsync(new IdentityAccount(user, email), password)).Succeeded);
            client.DefaultRequestHeaders.Authorization = null;
            var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
            var login = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<LoginResponse>();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
        }

        await Authenticate(thesis.Student);
        var path = $"/api/theses/{thesis.Id}/published";
        Task<StudentOutcome?> Read() => client.GetFromJsonAsync<StudentOutcome>(path);
        Assert.Contains("Ít dữ liệu", (await Read())?.Outcome?.Review);
        await RecordAsync(database, thesis.Id, new SupervisorScore(_supervisor, 8), new ReviewerScore(_reviewer, 8),
            new DefenseScoreSheet(_chair, 8), new DefenseScoreSheet(_secretary, 8), new DefenseScoreSheet(_reviewer, 8));
        Assert.Null((await Read())?.Outcome?.Scores);
        _clock.Now = Day(10);
        await using (var db = database.CreateContext())
        {
            var results = new ResultRepository(db);
            var service = new ResultService(results, new Actor(_admin), _clock, new ScoreWeights(0.2m, 0.3m, 0.5m),
                new AverageOfThreeSheets(), results);
            await service.PublishAsync(thesis.Round.Id, null, default);
            Assert.Equal(8m, (await Read())?.Outcome?.Scores?.Total);
            await service.CorrectAsync(thesis.Round.Id, thesis.Id,
                new CorrectionInput(ScoreType.Supervisor, _supervisor.Id, 9, "Kiểm tra lại điểm"), default);
        }
        Assert.Equal(8.2m, (await Read())?.Outcome?.Scores?.Total);
        await Authenticate(other.Student);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
        var archive = $"/api/rounds/{thesis.Round.Id}/archive";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(archive, null)).StatusCode);
        await Authenticate(_admin);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(archive, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(archive, null)).StatusCode);
        var archived = await client.GetFromJsonAsync<RoundDto>($"/api/rounds/{thesis.Round.Id}");
        Assert.NotNull(archived?.ArchivedAt);
        Assert.Equal(RoundStatus.Ended, archived.Status);
    }

    [MySqlFact]
    public async Task DualRoleRemindersRespectConfiguredDaysAndDeduplicatePerScoreType()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var thesis = Reviewed("01");
        await SaveAsync(database, thesis);
        _clock.Now = Day(6.5);
        await ScheduleAsync(database, thesis);
        _clock.Now = Day(7);
        async Task<int> Run(params int[] days)
        {
            await using var db = database.CreateContext();
            var planner = new ReminderPlanner([new ScoreTasks(db)], new ReminderSchedule(days));
            return await new ReminderJob(db, _clock, planner, new ProgressPublisher([])).RunAsync(default);
        }
        Assert.Equal(0, await Run(3, 1));
        Assert.Equal(5, await Run(2, 2));
        Assert.Equal(0, await Run(2));
        await RecordAsync(database, thesis.Id, new ReviewerScore(_reviewer, 8));
        _clock.Now = Day(8);
        Assert.Equal(4, await Run(1));
        await using var check = database.CreateContext();
        var keys = await check.Set<Notification>().Where(n => n.RecipientId == _reviewer.Id && n.ReminderKey != null)
            .Select(n => n.ReminderKey!).ToListAsync();
        Assert.Equal(3, keys.Count);
        Assert.Contains(keys, key => key.EndsWith(":2:Reviewer", StringComparison.Ordinal));
        Assert.Contains(keys, key => key.EndsWith(":2:Defense", StringComparison.Ordinal));
        Assert.Contains(keys, key => key.EndsWith(":1:Defense", StringComparison.Ordinal));
    }

    private sealed class BrokenJournal : IDefenseObserver
    {
        public void OnDecided(DefenseEvent change) => throw new InvalidOperationException("Journal unavailable");
    }

    [MySqlFact]
    public async Task DecisionChecksVersionRollsBackAndCommitsOnlyOneConcurrentDecision()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var thesis = Begin("01");
        foreach (var stage in thesis.Progress)
        {
            stage.CommentOnProgress("Đạt", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }
        var file = new FileRef("final.pdf", "application/pdf", 1024, "a");
        thesis.SubmitFinal("A", file, Day(5.1));
        await SaveAsync(database, thesis);
        _clock.Now = Day(5.5);
        await using (var db = database.CreateContext())
        {
            var repository = new ProgressRepository(db, new ProgressPublisher([]));
            await repository.ChangeAsync<int>(thesis.Id, false, current =>
            {
                current.SubmitFinal("B", file, Day(5.3));
                return (current.OfficialReport!.Version, null);
            }, default);
        }
        async Task Decide(Lecturer lecturer, int version, bool fail = false)
        {
            await using var db = database.CreateContext();
            var repository = new DefenseRepository(db);
            List<IDefenseObserver> observers = [new DefenseAlerts(repository), new DefenseAudit(repository)];
            if (fail) observers.Add(new BrokenJournal());
            var service = new DefenseEligibilityService(repository, new Actor(lecturer), _clock, new DefensePublisher(observers));
            await service.ApproveAsync(thesis.Id, version, default);
        }
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Decide(_reviewer, 2));
        await Assert.ThrowsAsync<ReportChangedException>(() => Decide(_supervisor, 1));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Decide(_supervisor, 2, true));
        Assert.Equal("Journal unavailable", error.Message);
        await using (var db = database.CreateContext())
        {
            Assert.Empty(await db.Set<Notification>().ToListAsync());
            Assert.Equal(ThesisStatus.FinalSubmitted, (await db.Set<Thesis>().SingleAsync()).Status);
        }
        async Task<bool> TryApprove()
        {
            try { await Decide(_supervisor, 2); return true; }
            catch (InvalidOperationException ex) when (ex.Message == "Final report required.") { return false; }
        }
        Assert.Single(await Task.WhenAll(TryApprove(), TryApprove()), ok => ok);
        await using var check = database.CreateContext();
        Assert.Equal(ThesisStatus.Eligible, (await check.Set<Thesis>().SingleAsync()).Status);
        Assert.Equal(2, await check.Set<Notification>().CountAsync());
        Assert.Single(await check.Database.SqlQueryRaw<Guid>("SELECT Id FROM DefenseJournal").ToListAsync());
    }

    [MySqlFact]
    public async Task ReopenedDeadlineAfterRoundEndRemindsOnlyMissingExaminer()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var thesis = Reviewed("01");
        await SaveAsync(database, thesis);
        _clock.Now = Day(6.5);
        await ScheduleAsync(database, thesis);
        await RecordAsync(database, thesis.Id, new SupervisorScore(_supervisor, 8), new ReviewerScore(_reviewer, 8),
            new DefenseScoreSheet(_chair, 8), new DefenseScoreSheet(_reviewer, 8));

        async Task<int> Run(double day)
        {
            _clock.Now = Day(day);
            await using var db = database.CreateContext();
            return await new ReminderJob(db, _clock, new ReminderPlanner([new ScoreTasks(db)]),
                new ProgressPublisher([])).RunAsync(default);
        }

        Assert.Equal(0, await Run(12));
        await using (var db = database.CreateContext())
        {
            var results = new ResultRepository(db);
            await new ResultService(results, new Actor(_admin), _clock, new ScoreWeights(0.2m, 0.3m, 0.5m),
                new AverageOfThreeSheets(), results).ReopenAsync(thesis.Round.Id,
                    new ReopenInput(Day(16), "Thiếu phiếu thư ký"), default);
        }
        Assert.Equal(0, await Run(12));
        Assert.Equal(1, await Run(13));
        Assert.Equal(0, await Run(13));
        Assert.Equal(0, await Run(14));
        Assert.Equal(1, await Run(15));
        Assert.Equal(0, await Run(16));
        await using var check = database.CreateContext();
        var notices = await check.Set<Notification>().Where(n => n.ReminderKey != null).ToListAsync();
        Assert.Equal(2, notices.Count);
        Assert.All(notices, n =>
        {
            Assert.Equal(_secretary.Id, n.RecipientId);
            Assert.Contains($":ScoreEntry:{Day(16).UtcTicks}:", n.ReminderKey);
            Assert.EndsWith(":Defense", n.ReminderKey);
        });
    }
}
