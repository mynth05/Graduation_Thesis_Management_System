using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Rounds;

public sealed class ThesisRoundService(IThesisRoundRepository repository, IRoundRoster roster,
    ICurrentUser current, TimeProvider clock, RoundOptions options) : IRoundSchedule
{
    public async Task<RoundDto> CreateAsync(CreateRoundRequest request, CancellationToken cancellationToken = default)
    {
        var admin = RoundAccess.Admin(current);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Milestones);
        var now = clock.GetUtcNow();
        var round = new ThesisRound(request.Name, request.AcademicYear,
            request.Milestones.Select(m => new Milestone(m.Type, m.At)), options.CreditLimit, options.MaxPdfBytes);
        if (now >= round.Date(MilestoneType.RegistrationEnd))
            throw new InvalidOperationException("Registration already ended.");

        var members = await roster.LoadAsync(round.AcademicYear, cancellationToken);
        if (members.Students.Count == 0 || members.Lecturers.Count == 0)
            throw new InvalidOperationException("Student and lecturer accounts required.");
        if (members.Students.Select(s => s.StudentCode).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            != members.Students.Count)
            throw new InvalidOperationException("Duplicate student code.");

        foreach (var student in members.Students) round.Enroll(student, null, now);
        foreach (var lecturer in members.Lecturers) round.SetQuota(lecturer, options.DefaultCapacity, now);
        await repository.SaveAsync(round, new(round.Id, admin.Id, RoundAction.Created, now, round.Name), cancellationToken);
        return Describe(round, now);
    }

    public async Task<RoundDto> GetAsync(Guid roundId, CancellationToken cancellationToken = default)
    {
        var actor = RoundAccess.ActiveUser(current);
        var round = await repository.RequireAsync(roundId, cancellationToken);
        if (actor is not Admin && !round.Enrollments.Any(e => e.Student.Id == actor.Id)
            && !round.Quotas.Any(q => q.Lecturer.Id == actor.Id))
            throw new UnauthorizedAccessException();
        return Describe(round, clock.GetUtcNow());
    }

    public Task<RoundDto> OpenAsync(Guid roundId, CancellationToken cancellationToken = default) =>
        ChangeAsync(roundId, RoundAction.Opened, (round, now) =>
        {
            round.Open(now);
            return round.Name;
        }, cancellationToken);

    public Task<RoundDto> RescheduleAsync(Guid roundId, MilestoneDto milestone,
        CancellationToken cancellationToken = default) =>
        ChangeAsync(roundId, RoundAction.Rescheduled, (round, now) =>
        {
            var previous = round.Date(milestone.Type);
            round.Reschedule(milestone.Type, milestone.At, now);
            return $"{milestone.Type}: {previous:O} -> {milestone.At:O}";
        }, cancellationToken);

    public Task<RoundDto> SetQuotaAsync(Guid roundId, Guid lecturerId, int capacity,
        CancellationToken cancellationToken = default) =>
        ChangeAsync(roundId, RoundAction.QuotaChanged, (round, now) =>
        {
            var quota = round.Quotas.SingleOrDefault(q => q.Lecturer.Id == lecturerId)
                ?? throw new KeyNotFoundException("Lecturer not assigned to this round.");
            var previous = quota.Capacity;
            round.SetQuota(quota.Lecturer, capacity, now);
            return $"{lecturerId}: {previous} -> {capacity}";
        }, cancellationToken);

    private async Task<RoundDto> ChangeAsync(Guid roundId, RoundAction action,
        Func<ThesisRound, DateTimeOffset, string> change, CancellationToken cancellationToken)
    {
        var admin = RoundAccess.Admin(current);
        var round = await repository.RequireAsync(roundId, cancellationToken);
        var now = clock.GetUtcNow();
        var detail = change(round, now);
        await repository.SaveAsync(round, new(roundId, admin.Id, action, now, detail), cancellationToken);
        return Describe(round, now);
    }

    private static RoundDto Describe(ThesisRound round, DateTimeOffset now) =>
        new(round.Id, round.Name, round.AcademicYear, round.StatusAt(now), round.CreditLimit,
            round.Milestones.Select(m => new MilestoneDto(m.Type, m.At)).ToArray(),
            round.Quotas.Select(q => new QuotaDto(q.Lecturer.Id, q.Capacity, q.Accepted) { LecturerName = q.Lecturer.FullName }).ToArray())
        {
            ScoreEntryReopenedUntil = round.ScoreEntryReopenedUntil,
            ArchivedAt = round.ArchivedAt
        };
}
