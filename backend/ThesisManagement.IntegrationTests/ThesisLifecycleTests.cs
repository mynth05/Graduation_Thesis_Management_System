using Microsoft.EntityFrameworkCore;
using ThesisManagement.Application.Committees;
using ThesisManagement.Application.Grading;
using ThesisManagement.Application.Progress;
using ThesisManagement.Application.Results;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Application.Statistics;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;
using ThesisManagement.Domain.ValueObjects;
using ThesisManagement.Infrastructure.Persistence;

namespace ThesisManagement.IntegrationTests;

// Luồng phản biện, hội đồng, điểm và lưu trữ trên MySQL; mỗi bước dùng DbContext riêng.
public sealed partial class ThesisLifecycleTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Day(double day) => Start.AddDays(day);

    private readonly Admin _admin = new("admin", "Admin");
    private readonly Lecturer _supervisor, _reviewer, _chair, _secretary;
    private readonly Clock _clock = new();

    public ThesisLifecycleTests()
    {
        var department = new Department("IT");
        Lecturer Create(string name) => _admin.CreateLecturer(name, name, department);
        (_supervisor, _reviewer, _chair, _secretary) =
            (Create("supervisor"), Create("reviewer"), Create("chair"), Create("secretary"));
    }

    private sealed record Actor(User User) : ICurrentUser;

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    // Mốc thứ i của đợt rơi vào ngày i; đồ án mới được duyệt, chưa nộp báo cáo cuối.
    private Thesis Begin(string code, ThesisRound? shared = null)
    {
        var round = shared ?? new ThesisRound("Đợt " + code, "2026", Enum.GetValues<MilestoneType>()
            .Select((type, i) => new Milestone(type, Day(i))));
        var quota = round.Quotas.SingleOrDefault() ?? round.SetQuota(_supervisor, 5, Start);
        var entry = round.Enroll(_admin.CreateStudent("s" + code, "Student " + code, code), 8, Start);
        if (round.OpenedAt is null) round.Open(Start);
        return entry.Register(quota, Start).Approve(Start);
    }

    private Thesis Reviewed(string code, ThesisRound? shared = null)
    {
        var thesis = Begin(code, shared);
        foreach (var stage in thesis.Progress)
        {
            stage.CommentOnProgress("Đạt", stage.SubmissionDeadline.At);
            stage.PublishComment(stage.SubmissionDeadline.At);
        }
        thesis.SubmitFinal("Đồ án", new FileRef("a.pdf", "application/pdf", 1024, "key"), Day(5.5));
        thesis.ConfirmEligibility(Day(6.1));
        var review = thesis.AssignReviewer(_reviewer, Day(6.2));
        review.Evaluate("Tốt", "Ít dữ liệu", "Vì sao?", Day(6.3));
        review.Publish(Day(6.3));
        return thesis;
    }

    private async Task SaveAsync(MySqlDatabase database, params Thesis[] theses)
    {
        await using var db = database.CreateContext();
        db.AddRange(_admin, _supervisor, _reviewer, _chair, _secretary);
        db.AddRange(theses.Select(t => t.Round).Distinct());
        foreach (var id in theses.Select(t => t.Student.Id).Concat([_reviewer.Id, _chair.Id, _secretary.Id]))
            db.Roster.Add(new RosterEntry(_admin.Id, "2026", id));
        await db.SaveChangesAsync();
    }

    // Phản biện đồng thời là ủy viên hội đồng.
    private async Task ScheduleAsync(MySqlDatabase database, params Thesis[] theses)
    {
        await using var db = database.CreateContext();
        var repository = new CommitteeRepository(db);
        var service = new CommitteeService(repository, new Actor(_admin), _clock,
            new CommitteePublisher([new CommitteeAudit(repository), new CommitteeAlerts(repository)]));
        await service.CreateAsync(theses[0].Round.Id, new CommitteeInput(Day(7.5), Day(7.6),
        [
            new(_chair.Id, CommitteeRole.Chair), new(_secretary.Id, CommitteeRole.Secretary),
            new(_reviewer.Id, CommitteeRole.Member)
        ], theses.Select(t => t.Id).ToArray()), default);
    }

    private static async Task RecordAsync(MySqlDatabase database, Guid thesisId, params Score[] scores) =>
        await RecordAtAsync(database, thesisId, Day(8), scores);

    private static async Task RecordAtAsync(MySqlDatabase database, Guid thesisId, DateTimeOffset at,
        params Score[] scores)
    {
        await using var db = database.CreateContext();
        var repository = new GradingRepository(db);
        await repository.ChangeAsync(thesisId, (thesis, result) =>
        {
            // Dùng giảng viên đã nạp trong DbContext này.
            Lecturer[] known = [thesis.Supervisor, thesis.Review!.Reviewer, .. thesis.Committee!.Members.Select(m => m.Lecturer)];
            foreach (var score in scores)
            {
                var examiner = known.First(l => l.Id == score.Examiner.Id);
                result.Record(score switch
                {
                    SupervisorScore => new SupervisorScore(examiner, score.Value),
                    ReviewerScore => new ReviewerScore(examiner, score.Value),
                    _ => new DefenseScoreSheet(examiner, score.Value, "Tốt")
                }, at);
            }
            return true;
        }, default);
    }

    private StatisticsService Statistics(ThesisDbContext db) =>
        new(new StatisticsStore(db), new Actor(_admin), _clock, new AverageOfThreeSheets());

    // UC13 N3: hai đợt xếp cùng giảng viên trong giờ trùng nhau, chỉ một giao dịch thành công.
    [MySqlFact]
    public async Task TwoRoundsCannotBookSameLecturersAtSameTime()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var theses = new[] { Reviewed("01"), Reviewed("02") };
        await SaveAsync(database, theses);
        _clock.Now = Day(6.5);

        async Task<string> Try(Thesis thesis)
        {
            try { await ScheduleAsync(database, thesis); return "ok"; }
            catch (InvalidOperationException ex) { return ex.Message; }
        }

        var results = await Task.WhenAll(theses.Select(Try));
        Assert.Equal(["Committee schedule conflict.", "ok"], results.Order());
        await using var check = database.CreateContext();
        Assert.Equal(1, await check.Set<Committee>().CountAsync());
    }

    // UC06, UC07, UC14, UC15, UC20 nối tiếp nhau trên một đồ án.
    [MySqlFact]
    public async Task ScoresOutcomesLatePublicationAndArchive()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var thesis = Reviewed("01");
        await SaveAsync(database, thesis);
        _clock.Now = Day(6.5);
        await ScheduleAsync(database, thesis);

        async Task<PublishedOutcome?> Outcome(Guid studentId)
        {
            await using var db = database.CreateContext();
            return await new PublishedOutcomes(db, new AverageOfThreeSheets()).ReadAsync(thesis.Id, studentId, default);
        }
        async Task<ScoreTask[]> Tasks()
        {
            await using var db = database.CreateContext();
            return (await new ScoreTasks(db).OutstandingAsync(thesis.Id, default)).ToArray();
        }

        // Đánh giá đã công bố thì đọc được dù chưa có điểm; sinh viên khác không đọc được gì.
        var before = await Outcome(thesis.Student.Id);
        Assert.Contains("Ít dữ liệu", before?.Review);
        Assert.Null(before?.Scores);
        Assert.Null(await Outcome(Guid.NewGuid()));

        // Đã nhập điểm phản biện thì người này chỉ còn thiếu điểm bảo vệ.
        Assert.Equal(5, (await Tasks()).Length);
        await RecordAsync(database, thesis.Id, new ReviewerScore(_reviewer, 8));
        Assert.Equal(ScoreType.Defense, Assert.Single(await Tasks(), t => t.LecturerId == _reviewer.Id).Type);
        await RecordAsync(database, thesis.Id, new SupervisorScore(_supervisor, 8),
            new DefenseScoreSheet(_chair, 8), new DefenseScoreSheet(_secretary, 8), new DefenseScoreSheet(_reviewer, 8));
        Assert.Empty(await Tasks());
        Assert.Null((await Outcome(thesis.Student.Id))?.Scores);

        // Quên công bố trước RoundEnd: vẫn công bố được khi đợt chưa lưu trữ.
        _clock.Now = Day(11);
        await using (var db = database.CreateContext())
        {
            var results = new ResultRepository(db);
            await new ResultService(results, new Actor(_admin), _clock, new ScoreWeights(0.2m, 0.3m, 0.5m),
                new AverageOfThreeSheets(), results).PublishAsync(thesis.Round.Id, null, default);
        }
        Assert.Equal(8m, (await Outcome(thesis.Student.Id))?.Scores?.Total);
        Assert.Null(await Outcome(Guid.NewGuid()));

        // Hai yêu cầu lưu trữ cùng lúc: chỉ một yêu cầu được ghi.
        async Task<bool> Archive()
        {
            await using var db = database.CreateContext();
            try { await Statistics(db).ArchiveAsync(thesis.Round.Id, default); return true; }
            catch (InvalidOperationException) { return false; }
        }
        Assert.Single(await Task.WhenAll(Archive(), Archive()), saved => saved);
        Assert.False(await Archive());
        await using var check = database.CreateContext();
        var round = await check.Rounds.SingleAsync();
        Assert.Equal(Day(11), round.ArchivedAt);
        Assert.Equal(1, await check.RoundChanges.CountAsync(c => c.Action == RoundAction.Archived));

        // Sau lưu trữ không sửa điểm được nữa.
        await using var late = database.CreateContext();
        var repository = new ResultRepository(late);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ResultService(repository, new Actor(_admin),
            _clock, new ScoreWeights(0.2m, 0.3m, 0.5m), new AverageOfThreeSheets(), repository).CorrectAsync(
            thesis.Round.Id, thesis.Id, new CorrectionInput(ScoreType.Supervisor, _supervisor.Id, 9, "Sửa"), default));
    }

    private sealed class Files : IPrivateFiles
    {
        public Task<FileRef> StageAsync(Upload input, long limit, bool pdfOnly, CancellationToken token) =>
            throw new NotSupportedException();
        public Task<Download> ReadAsync(FileRef file, CancellationToken token) =>
            Task.FromResult(new Download(file, []));
    }

    // UC22: thành viên đọc được hồ sơ và đánh giá; người ngoài và người đã bị thay thì không.
    [MySqlFact]
    public async Task OnlyCurrentCommitteeMembersReadDossier()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var thesis = Reviewed("01");
        var spare = _admin.CreateLecturer("spare", "Spare", _chair.Department);
        await SaveAsync(database, thesis);
        await using (var db = database.CreateContext())
        {
            db.Attach(_chair.Department);
            db.Add(spare);
            db.Roster.Add(new RosterEntry(_admin.Id, "2026", spare.Id));
            await db.SaveChangesAsync();
        }
        _clock.Now = Day(6.5);
        await ScheduleAsync(database, thesis);

        async Task<T> Read<T>(Lecturer lecturer, Func<CommitteeDossierService, Task<T>> read)
        {
            await using var db = database.CreateContext();
            return await read(new CommitteeDossierService(new CommitteeDossierRepository(db),
                new Actor(lecturer), new Files()));
        }

        var item = Assert.Single(await Read(_chair, s => s.AssignedAsync(default)));
        Assert.Equal((thesis.Id, Day(7.5)), (item.ThesisId, item.Start));
        var dossier = await Read(_chair, s => s.DossierAsync(thesis.Id, default));
        Assert.Equal(("reviewer", "Tốt", "Ít dữ liệu", "Vì sao?"),
            (dossier.ReviewerName, dossier.Strengths, dossier.Weaknesses, dossier.Questions));
        Assert.Equal("key", (await Read(_chair, s => s.DownloadFinalAsync(thesis.Id, default))).File.StorageKey);
        Assert.Empty(await Read(spare, s => s.AssignedAsync(default)));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Read(spare, s => s.DossierAsync(thesis.Id, default)));

        // Thay chủ tịch: người cũ mất quyền, người mới xem được.
        await using (var db = database.CreateContext())
        {
            var repository = new CommitteeRepository(db);
            var committeeId = await db.Set<Committee>().Select(c => c.Id).SingleAsync();
            await new CommitteeService(repository, new Actor(_admin), _clock, new CommitteePublisher([]))
                .ChangeMembersAsync(thesis.Round.Id, committeeId, new MembersInput(
                [
                    new(spare.Id, CommitteeRole.Chair), new(_secretary.Id, CommitteeRole.Secretary),
                    new(_reviewer.Id, CommitteeRole.Member)
                ]), default);
        }
        Assert.Equal(thesis.Id, (await Read(spare, s => s.DossierAsync(thesis.Id, default))).ThesisId);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Read(_chair, s => s.DossierAsync(thesis.Id, default)));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Read(_chair, s => s.DownloadFinalAsync(thesis.Id, default)));
    }

    // UC13: người lập hoặc quản trị quản lý toàn bộ sinh viên được sửa; quản lý một phần thì không.
    [MySqlFact]
    public async Task OnlyCreatorOrFullManagerChangesCommittee()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var first = Reviewed("01");
        var second = Reviewed("02", first.Round);
        await SaveAsync(database, first, second);
        var (full, partial) = (new Admin("full", "Full"), new Admin("partial", "Partial"));
        await using (var db = database.CreateContext())
        {
            db.AddRange(full, partial);
            Guid[] shared = [first.Student.Id, _reviewer.Id, _chair.Id, _secretary.Id];
            db.Roster.AddRange(shared.Append(second.Student.Id).Select(id => new RosterEntry(full.Id, "2026", id)));
            db.Roster.AddRange(shared.Select(id => new RosterEntry(partial.Id, "2026", id)));
            await db.SaveChangesAsync();
        }
        _clock.Now = Day(6.5);
        await ScheduleAsync(database, first, second);

        // Đổi chỗ chủ tịch và thư ký.
        async Task Change(Admin admin)
        {
            await using var db = database.CreateContext();
            var repository = new CommitteeRepository(db);
            var id = await db.Set<Committee>().Select(c => c.Id).SingleAsync();
            await new CommitteeService(repository, new Actor(admin), _clock,
                new CommitteePublisher([new CommitteeAudit(repository)])).ChangeMembersAsync(first.Round.Id, id,
                new MembersInput(
                [
                    new(_secretary.Id, CommitteeRole.Chair), new(_chair.Id, CommitteeRole.Secretary),
                    new(_reviewer.Id, CommitteeRole.Member)
                ]), default);
        }

        // Danh sách chỉ gồm hội đồng mà quản trị được sửa.
        async Task<ScheduledCommitteeDto[]> List(Admin admin)
        {
            await using var db = database.CreateContext();
            var repository = new CommitteeRepository(db);
            return await new CommitteeService(repository, new Actor(admin), _clock,
                new CommitteePublisher([new CommitteeAudit(repository)])).ListAsync(first.Round.Id, default);
        }

        Assert.Empty(await List(partial));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Change(partial));
        await Change(full);
        var listed = Assert.Single(await List(full));
        Assert.Equal(2, listed.Students.Count);
        Assert.Equal(_secretary.Id, listed.Members[0].LecturerId);
        
        // Sửa không làm quản trị khác thành người lập; người lập vẫn sửa được khi không còn quản lý hết sinh viên.
        await using (var db = database.CreateContext())
            await db.Roster.Where(r => r.AdminId == _admin.Id && r.UserId == second.Student.Id).ExecuteDeleteAsync();
        await Change(_admin);
    }

    // UC14, UC15: thiếu điểm khi đợt đã kết thúc thì mở lại hạn, nhập bù rồi công bố và lưu trữ.
    [MySqlFact]
    public async Task ReopenedScoreEntryUnblocksArchive()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var thesis = Reviewed("01");
        await SaveAsync(database, thesis);
        _clock.Now = Day(6.5);
        await ScheduleAsync(database, thesis);
        await RecordAsync(database, thesis.Id, new SupervisorScore(_supervisor, 8), new ReviewerScore(_reviewer, 8),
            new DefenseScoreSheet(_chair, 8), new DefenseScoreSheet(_reviewer, 8));

        async Task<ResultRowDto[]> Results(Func<ResultService, Task<ResultRowDto[]>> run)
        {
            await using var db = database.CreateContext();
            var repository = new ResultRepository(db);
            return await run(new ResultService(repository, new Actor(_admin), _clock,
                new ScoreWeights(0.2m, 0.3m, 0.5m), new AverageOfThreeSheets(), repository));
        }
        var late = new DefenseScoreSheet(_secretary, 8);
        _clock.Now = Day(12);
        await Assert.ThrowsAsync<InvalidOperationException>(() => RecordAtAsync(database, thesis.Id, Day(12), late));
        await Results(s => s.ReopenAsync(thesis.Round.Id, new ReopenInput(Day(13), "Thư ký ốm"), default));
        await RecordAtAsync(database, thesis.Id, Day(12), late);

        _clock.Now = Day(13);
        Assert.True(Assert.Single(await Results(s => s.PublishAsync(thesis.Round.Id, null, default))).Published);
        await using (var db = database.CreateContext())
            Assert.Equal(8m, (await Statistics(db).ArchiveAsync(thesis.Round.Id, default)).AverageScore);
        await using var check = database.CreateContext();
        Assert.Equal(Day(13), (await check.Rounds.SingleAsync()).ScoreEntryReopenedUntil);
        Assert.Contains("Thư ký ốm", (await check.RoundChanges
            .SingleAsync(c => c.Action == RoundAction.ScoreEntryReopened)).Detail);
    }

    // UC15: hạn nhập điểm dùng chung cả đợt, quản trị chỉ quản lý một phần sinh viên không được mở lại.
    [MySqlFact]
    public async Task OnlyFullRoundManagerReopensScoreEntry()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var first = Reviewed("01");
        var second = Reviewed("02", first.Round);
        await SaveAsync(database, first, second);
        var partial = new Admin("partial", "Partial");
        await using (var db = database.CreateContext())
        {
            db.Add(partial);
            db.Roster.Add(new RosterEntry(partial.Id, "2026", first.Student.Id));
            await db.SaveChangesAsync();
        }
        _clock.Now = Day(6.5);
        await ScheduleAsync(database, first, second);
        _clock.Now = Day(12);

        async Task Reopen(Admin admin)
        {
            await using var db = database.CreateContext();
            var repository = new ResultRepository(db);
            await new ResultService(repository, new Actor(admin), _clock, new ScoreWeights(0.2m, 0.3m, 0.5m),
                    new AverageOfThreeSheets(), repository)
                .ReopenAsync(first.Round.Id, new ReopenInput(Day(13), "Thiếu điểm"), default);
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Reopen(partial));
        await using (var db = database.CreateContext())
            Assert.Null((await db.Rounds.SingleAsync()).ScoreEntryReopenedUntil);

        await Reopen(_admin);
        await using var check = database.CreateContext();
        Assert.Equal(Day(13), (await check.Rounds.SingleAsync()).ScoreEntryReopenedUntil);
    }

    // UC14: người đăng nhập là đối tượng khác với giảng viên EF nạp cùng đồ án, vẫn nhập và sửa được điểm.
    [MySqlFact]
    public async Task SignedInExaminerRecordsAndRevisesScore()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var thesis = Reviewed("01");
        await SaveAsync(database, thesis);
        _clock.Now = Day(6.5);
        await ScheduleAsync(database, thesis);
        _clock.Now = Day(8);

        async Task<ScoreDto> Save(Lecturer lecturer, ScoreType type, decimal value)
        {
            await using var db = database.CreateContext();
            var repository = new GradingRepository(db);
            return await new GradingService(repository, new Actor(lecturer), _clock, new AverageOfThreeSheets(),
                repository).SaveAsync(thesis.Id, type, new ScoreInput(value, "Tốt"), default);
        }

        await Save(_supervisor, ScoreType.Supervisor, 8);
        await Save(_reviewer, ScoreType.Reviewer, 7);
        await Save(_chair, ScoreType.Defense, 8.5m);
        Assert.Equal(9m, (await Save(_chair, ScoreType.Defense, 9)).Value);
        await using var check = database.CreateContext();
        Assert.Equal(3, await check.Set<Score>().CountAsync());
    }
    // UC20: sinh viên không nộp báo cáo cuối không làm kẹt đợt.
    [MySqlFact]
    public async Task UnfinishedThesisIsClosedThenRoundIsArchived()
    {
        await using var database = await MySqlDatabase.CreateAsync();
        var thesis = Begin("01");
        await SaveAsync(database, thesis);
        _clock.Now = Day(11);
        await using (var db = database.CreateContext())
            await Assert.ThrowsAsync<ArchiveException>(() => Statistics(db).ArchiveAsync(thesis.Round.Id, default));
        await using (var db = database.CreateContext())
            await Statistics(db).CloseThesisAsync(thesis.Round.Id, thesis.Id, "Không nộp báo cáo cuối", default);
        await using (var db = database.CreateContext())
            Assert.Equal(0m, (await Statistics(db).ArchiveAsync(thesis.Round.Id, default)).AverageScore);

        await using var check = database.CreateContext();
        var saved = await check.Set<Thesis>().SingleAsync();
        Assert.Equal((ThesisStatus.NotEligible, "Không nộp báo cáo cuối"), (saved.Status, saved.IneligibilityReason));
        Assert.Equal(1, await check.RoundChanges.CountAsync(c => c.Action == RoundAction.ThesisClosed));
        Assert.Equal(1, await check.Set<Notification>().CountAsync(n => n.RecipientId == thesis.Student.Id &&
            n.Type == NotificationType.Result));
    }
}
