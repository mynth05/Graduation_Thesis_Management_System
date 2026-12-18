using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.UnitTests;

internal sealed class RoundFixture : TimeProvider, ICurrentUser, IThesisRoundRepository, IRoundRoster
{
    public Admin Admin { get; } = new("admin", "Administrator");
    public User User { get; set; }
    public Student First { get; }
    public Student Second { get; }
    public Lecturer Lecturer { get; }
    public ThesisRound Round { get; private set; } = null!;
    public DateTimeOffset Now { get; set; } = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
    public List<RoundChange> Changes { get; } = [];
    public ThesisRoundService Service => new(this, this, this, this, new RoundOptions(4, 6));
    public EligibilityChecker Checker => new(this, this);
    public CreateRoundRequest Request => new("Autumn", "2026-2027",
        Enum.GetValues<MilestoneType>().Select(t => new MilestoneDto(t, Now.AddDays((int)t))).ToArray());

    public RoundFixture()
    {
        User = Admin;
        First = Admin.CreateStudent("first", "First", "001");
        Second = Admin.CreateStudent("second", "Second", "002");
        Lecturer = Admin.CreateLecturer("lecturer", "Lecturer", new Department("IT"));
    }

    public Task<RoundRoster> LoadAsync(string academicYear, CancellationToken cancellationToken) =>
        Task.FromResult(new RoundRoster([First, Second], [Lecturer]));

    public Task<ThesisRound?> FindAsync(Guid roundId, CancellationToken cancellationToken) =>
        Task.FromResult(Round?.Id == roundId ? Round : null);

    public Task SaveAsync(ThesisRound round, RoundChange change, CancellationToken cancellationToken)
    {
        Round = round;
        Changes.Add(change);
        return Task.CompletedTask;
    }
}

public sealed class RoundServiceTests
{
    private readonly RoundFixture _data = new();

    [Fact]
    public async Task CreateUsesConfigurationAndMarksMissingCredits()
    {
        var result = await _data.Service.CreateAsync(_data.Request);
        Assert.Equal("2026-2027", result.AcademicYear);
        Assert.Equal(RoundStatus.Draft, result.Status);
        Assert.Equal(6, result.CreditLimit);
        Assert.Equal(4, Assert.Single(result.Quotas).Capacity);
        var list = await _data.Checker.ListAsync(result.Id);
        Assert.Equal(2, list.Count);
        Assert.All(list, e => Assert.True(e.NeedsCreditData && !e.IsEligible));
        Assert.Equal(_data.Admin.Id, Assert.Single(_data.Changes).ActorId);
    }

    [Fact]
    public async Task InvalidScheduleCannotCreateOrAuditRound()
    {
        var request = _data.Request with { Milestones = _data.Request.Milestones.Skip(1).ToArray() };
        await Assert.ThrowsAsync<ArgumentException>(() => _data.Service.CreateAsync(request));
        Assert.Empty(_data.Changes);
    }

    [Fact]
    public async Task OnlyActiveAdministratorCanManageRound()
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        _data.User = _data.Lecturer;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _data.Service.SetQuotaAsync(dto.Id, _data.Lecturer.Id, 10));
        _data.User = _data.Admin;
        _data.Admin.Disable();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _data.Service.OpenAsync(dto.Id));
        Assert.Single(_data.Changes);
        Assert.Equal(4, Assert.Single(_data.Round.Quotas).Capacity);
    }

    [Fact]
    public async Task StudentSeesOwnEligibilityOnly()
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        _data.User = _data.First;
        var status = await _data.Checker.CheckAsync(dto.Id, _data.First.Id);
        Assert.True(status.NeedsCreditData);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _data.Checker.CheckAsync(dto.Id, _data.Second.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _data.Checker.ListAsync(dto.Id));
    }

    [Fact]
    public async Task OnlySuccessfulChangesAreAudited()
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _data.Service.OpenAsync(dto.Id));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _data.Service.SetQuotaAsync(dto.Id, Guid.Empty, 2));
        var result = await _data.Service.SetQuotaAsync(dto.Id, _data.Lecturer.Id, 2);
        Assert.Equal(2, Assert.Single(result.Quotas).Capacity);
        var change = new MilestoneDto(MilestoneType.FirstProgress, _data.Now.AddHours(40));
        await _data.Service.RescheduleAsync(dto.Id, change);
        Assert.Contains(change, (await _data.Service.GetAsync(dto.Id)).Milestones);
        Assert.Equal(new[] { RoundAction.Created, RoundAction.QuotaChanged, RoundAction.Rescheduled },
            _data.Changes.Select(log => log.Action));
    }
}
