using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Rounds;

public sealed record RoundOptions(int DefaultCapacity, int CreditLimit = 8, long MaxPdfBytes = 100L * 1024 * 1024);
public sealed record MilestoneDto(MilestoneType Type, DateTimeOffset At);
public sealed record CreateRoundRequest(string Name, string AcademicYear, IReadOnlyList<MilestoneDto> Milestones);
public sealed record QuotaDto(Guid LecturerId, int Capacity, int Accepted)
{
    public string? LecturerName { get; init; }
}
public sealed record RoundDto(Guid Id, string Name, string AcademicYear, RoundStatus Status, int CreditLimit,
    IReadOnlyList<MilestoneDto> Milestones, IReadOnlyList<QuotaDto> Quotas)
{
    public DateTimeOffset? ScoreEntryReopenedUntil { get; init; }
    public DateTimeOffset? ArchivedAt { get; init; }
}
public sealed record EligibilityDto(Guid RoundId, Guid StudentId, string StudentCode, int? RemainingCredits,
    int CreditLimit, EligibilityStatus Status)
{
    public bool IsEligible => Status == EligibilityStatus.Eligible;
    public bool NeedsCreditData => Status == EligibilityStatus.MissingCredits;
}

public sealed record RoundRoster(IReadOnlyList<Student> Students, IReadOnlyList<Lecturer> Lecturers);
public enum RoundAction { Created, Opened, Rescheduled, QuotaChanged, CreditsImported, CreditsUpdated, Archived,
    ThesisClosed, ScoreEntryReopened }
public sealed record RoundChange(Guid RoundId, Guid ActorId, RoundAction Action, DateTimeOffset At,
    string Detail);

public interface ICurrentUser
{
    User User { get; }
}

public interface IRoundRoster
{
    Task<RoundRoster> LoadAsync(string academicYear, CancellationToken cancellationToken);
}

public interface IThesisRoundRepository
{
    Task<ThesisRound?> FindAsync(Guid roundId, CancellationToken cancellationToken);

    // Lưu đợt, thay đổi liên quan và nhật ký trong cùng giao dịch.
    Task SaveAsync(ThesisRound round, RoundChange change, CancellationToken cancellationToken);
}

public interface IRoundSchedule
{
    Task<RoundDto> GetAsync(Guid roundId, CancellationToken cancellationToken = default);
}

public interface IEligibilityChecker
{
    Task<EligibilityDto> CheckAsync(Guid roundId, Guid studentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EligibilityDto>> ListAsync(Guid roundId, CancellationToken cancellationToken = default);
}
