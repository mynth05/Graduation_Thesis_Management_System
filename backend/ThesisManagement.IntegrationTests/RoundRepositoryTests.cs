using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

public sealed class RoundRepositoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly Admin _admin = new("admin", "Quản trị");
    private readonly Student _student;
    private readonly Lecturer _lecturer;
    private const string Year = "2026-2027";

    private sealed record Actor(User User) : ICurrentUser;

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public RoundRepositoryTests()
    {
        _student = _admin.CreateStudent("student", "Sinh viên", "001");
        _lecturer = _admin.CreateLecturer("lecturer", "Giảng viên", new Department("CNTT"));
    }

    private ThesisRoundService Service(ThesisDbContext db) => new(new ThesisRoundRepository(db),
        new RoundRosterRepository(db, new Actor(_admin)), new Actor(_admin), new Clock(), new RoundOptions(3));

    private async Task<Guid> CreateRoundAsync(MySqlDatabase database)
    {
        await using (var seed = database.CreateContext())
        {
            var other = new Admin("other", "Other");
            var excluded = other.CreateStudent("excluded", "Excluded", "002");
            seed.AddRange(_admin, _student, _lecturer, other, excluded);
            seed.Roster.AddRange(new RosterEntry(_admin.Id, Year, _student.Id),
                new RosterEntry(_admin.Id, Year, _lecturer.Id),
                new RosterEntry(other.Id, Year, excluded.Id),
                new RosterEntry(_admin.Id, "2025-2026", excluded.Id));
            await seed.SaveChangesAsync();
        }
        await using var db = database.CreateContext();
        var result = await Service(db).CreateAsync(new CreateRoundRequest("Đợt 1", Year,
            Enum.GetValues<MilestoneType>().Select(t => new MilestoneDto(t, Now.AddDays((int)t))).ToArray()));
        return result.Id;
    }

    [MySqlFact]
    public async Task ImportOpenRescheduleAndReadEligibilityAcrossContexts()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var id = await CreateRoundAsync(database);
        await using (var db = database.CreateContext())
        {
            var credits = new CreditService(new ThesisRoundRepository(db), new Actor(_admin),
                new Clock(), new CsvCreditFileReader());
            using var file = new StringReader("StudentCode,RemainingCredits\n001,8");
            var imported = await credits.ImportAsync(id, file);
            Assert.Equal(1, imported.Updated);
            Assert.Empty(imported.MissingCredits);
        }
        await using (var db = database.CreateContext())
        {
            await Service(db).OpenAsync(id);
            await Service(db).SetQuotaAsync(id, _lecturer.Id, 5);
            await Service(db).RescheduleAsync(id, new MilestoneDto(MilestoneType.FirstProgress, Now.AddHours(44)));
        }
        await using var read = database.CreateContext();
        var repository = new ThesisRoundRepository(read);
        var check = await new EligibilityChecker(repository, new Actor(_student)).CheckAsync(id, _student.Id);
        Assert.True(check.IsEligible);
        var round = await repository.FindAsync(id, default);
        Assert.NotNull(round);
        Assert.Single(round.Enrollments);
        Assert.Equal(5, Assert.Single(round.Quotas).Capacity);
        Assert.Equal(Now.AddHours(44), round.Date(MilestoneType.FirstProgress));
        Assert.True(round.IsRegistrationOpen(Now));
        Assert.Equal(5, await read.RoundChanges.CountAsync());
    }

    [MySqlFact]
    public async Task ApprovedRegistrationPreservesChatReportsAndOfficialVersions()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var id = await CreateRoundAsync(database);
        var file = new FileRef("tiến-độ.pdf", "application/pdf", 4096, "reports/version-1");
        await using (var db = database.CreateContext())
        {
            var repository = new ThesisRoundRepository(db);
            var round = (await repository.FindAsync(id, default))!;
            var enrollment = round.Enrollments.Single();
            enrollment.UpdateCredits(0, Now);
            round.Open(Now);
            var thesis = enrollment.Register(round.Quotas.Single(), Now, "Đăng ký").Approve(Now);
            thesis.Chat.Send(enrollment.Student, "Chào thầy", Now);
            foreach (var stage in thesis.Progress)
            {
                stage.Submit(file, Now);
                stage.Submit(new FileRef("v2.pdf", "application/pdf", 30, "reports/version-2"), Now);
                stage.CommentOnProgress("Đã nhận", Now);
                stage.PublishComment(Now);
            }
            thesis.SubmitFinal("Đồ án", file, Now);
            await repository.SaveAsync(round, new RoundChange(id, _admin.Id, RoundAction.Opened, Now, "Opened"), default);
        }

        await using var read = database.CreateContext();
        var saved = await read.Set<Thesis>().AsSplitQuery().Include(x => x.Student).Include(x => x.Supervisor)
            .Include(x => x.Round).Include(x => x.Reports).Include("_chats._messages")
            .Include("Progress._comment").Include(x => x.Progress).ThenInclude(s => s.Versions).SingleAsync();
        Assert.Equal("Chào thầy", Assert.Single(saved.Chat.Read(saved.Supervisor)).Body);
        Assert.Equal(ThesisStatus.FinalSubmitted, saved.Status);
        Assert.Equal("Đồ án", saved.OfficialReport!.Title);
        Assert.Equal(file, saved.OfficialReport.File);
        Assert.Equal(2, saved.Progress.Count);
        Assert.All(saved.Progress, stage =>
        {
            Assert.Equal(2, stage.Official!.Version);
            Assert.Equal("reports/version-2", stage.Official.File.StorageKey);
            Assert.Equal("Đã nhận", stage.ReadComment(saved.Student)!.Content);
        });
        Assert.Equal(RequestStatus.Approved, (await read.Set<SupervisionRequest>().SingleAsync()).Status);
        Assert.Equal(1, (await read.Quotas.SingleAsync()).Accepted);
    }

    [MySqlFact]
    public async Task ScopedRepositoriesShareOneContextAndUseTheConfiguredDatabase()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var id = await CreateRoundAsync(database);
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentUser>(new Actor(_admin));
        services.AddThesisPersistence(database.ConnectionString);
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var roster = scope.ServiceProvider.GetRequiredService<IRoundRoster>();
        var members = await roster.LoadAsync(Year, default);
        var repo = scope.ServiceProvider.GetRequiredService<IThesisRoundRepository>();
        var round = (await repo.FindAsync(id, default))!;
        Assert.Same(Assert.Single(members.Students), Assert.Single(round.Enrollments).Student);
        Assert.Same(Assert.Single(members.Lecturers), Assert.Single(round.Quotas).Lecturer);
    }

    [MySqlFact]
    public async Task StaleWriterCannotOverwriteQuotaOrInsertAudit()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var id = await CreateRoundAsync(database);
        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var writer = new ThesisRoundRepository(first);
        var stale = new ThesisRoundRepository(second);
        var a = (await writer.FindAsync(id, default))!;
        var b = (await stale.FindAsync(id, default))!;
        a.SetQuota(a.Quotas.Single().Lecturer, 6, Now);
        b.SetQuota(b.Quotas.Single().Lecturer, 9, Now);
        var change = new RoundChange(id, _admin.Id, RoundAction.QuotaChanged, Now, "First");
        await writer.SaveAsync(a, change, default);
        var error = await Assert.ThrowsAsync<RoundConcurrencyException>(() =>
            stale.SaveAsync(b, change with { Detail = "Stale" }, default));
        Assert.Equal(id, error.RoundId);
        await using var read = database.CreateContext();
        Assert.Equal(6, (await read.Quotas.SingleAsync()).Capacity);
        Assert.Equal(2, await read.RoundChanges.CountAsync());
        Assert.False(await read.RoundChanges.AnyAsync(x => x.Detail == "Stale"));
    }

    [MySqlFact]
    public async Task InvalidAuditActorRollsBackCreditUpdate()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var id = await CreateRoundAsync(database);
        await using var db = database.CreateContext();
        var repo = new ThesisRoundRepository(db);
        var round = (await repo.FindAsync(id, default))!;
        round.Enrollments.Single().UpdateCredits(5, Now);
        await Assert.ThrowsAsync<DbUpdateException>(() => repo.SaveAsync(round,
            new RoundChange(id, Guid.Empty, RoundAction.CreditsUpdated, Now, "Invalid actor"), default));
        Assert.Empty(db.ChangeTracker.Entries());
        await using var read = database.CreateContext();
        Assert.Null((await read.Enrollments.SingleAsync()).RemainingCredits);
        Assert.Single(await read.RoundChanges.ToListAsync());
    }
}
