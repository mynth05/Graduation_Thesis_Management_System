using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Supervision;

public sealed record LecturerDto(Guid Id, string Name, string Department, int Remaining);
public sealed record RequestDto(Guid Id, Guid StudentId, string StudentCode, string StudentName,
    Guid LecturerId, string LecturerName, string? Message, RequestStatus Status, DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt, string? RejectionReason, Guid? ThesisId);
public sealed record AlertDto(Guid Id, string Body, DateTimeOffset CreatedAt);

public interface ISupervisionRepository
{
    Task<ThesisRound> LoadAsync(Guid roundId, User actor, CancellationToken token);
    Task<RequestDto> ChangeAsync(Guid roundId, User actor, Func<ThesisRound, RequestDto> change,
        CancellationToken token);
    Task<IReadOnlyList<AlertDto>> AlertsAsync(Guid recipientId, CancellationToken token);
}

public sealed class SupervisionService(ISupervisionRepository repository, ICurrentUser current,
    TimeProvider clock, RegistrationPublisher publisher)
{
    private T Actor<T>() where T : User =>
        RoundAccess.ActiveUser(current) as T ?? throw new UnauthorizedAccessException();

    public async Task<LecturerDto[]> AvailableAsync(Guid roundId, CancellationToken token)
    {
        var student = Actor<Student>();
        var round = await repository.LoadAsync(roundId, student, token);
        RoundAccess.Enrollment(round, student.Id).RequireRegistration(clock.GetUtcNow());
        return round.Quotas.Where(q => q.HasRoom && q.Lecturer.Status == AccountStatus.Active)
            .Select(q => new LecturerDto(q.Lecturer.Id, q.Lecturer.FullName, q.Lecturer.Department.Name,
                q.Capacity - q.Accepted)).ToArray();
    }

    public async Task<RequestDto[]> HistoryAsync(Guid roundId, CancellationToken token)
    {
        var student = Actor<Student>();
        var round = await repository.LoadAsync(roundId, student, token);
        return RoundAccess.Enrollment(round, student.Id).Requests.Select(Describe).ToArray();
    }

    public async Task<RequestDto[]> PendingAsync(Guid roundId, CancellationToken token)
    {
        var lecturer = Actor<Lecturer>();
        var round = await repository.LoadAsync(roundId, lecturer, token);
        return round.Enrollments.SelectMany(e => e.Requests)
            .Where(r => r.Status == RequestStatus.Pending && r.Quota.Lecturer.Id == lecturer.Id)
            .OrderBy(r => r.CreatedAt).Select(Describe).ToArray();
    }

    public Task<RequestDto> RegisterAsync(Guid roundId, Guid lecturerId, string? message, CancellationToken token)
    {
        var student = Actor<Student>();
        return repository.ChangeAsync(roundId, student, round =>
        {
            var quota = round.Quotas.SingleOrDefault(q => q.Lecturer.Id == lecturerId)
                ?? throw new KeyNotFoundException();
            var entry = RoundAccess.Enrollment(round, student.Id);
            var request = entry.Register(quota, clock.GetUtcNow(), message);
            return Notify(request, student.Id, lecturerId);
        }, token);
    }

    public Task<RequestDto> ApproveAsync(Guid roundId, Guid requestId, CancellationToken token) =>
        DecideAsync(roundId, requestId, (request, now) => request.Approve(now), token);

    public Task<RequestDto> RejectAsync(Guid roundId, Guid requestId, string reason, CancellationToken token) =>
        DecideAsync(roundId, requestId, (request, now) => request.Reject(reason, now), token);

    private Task<RequestDto> DecideAsync(Guid roundId, Guid requestId,
        Action<SupervisionRequest, DateTimeOffset> decide, CancellationToken token)
    {
        var lecturer = Actor<Lecturer>();
        return repository.ChangeAsync(roundId, lecturer, round =>
        {
            var request = round.Enrollments.SelectMany(e => e.Requests)
                .SingleOrDefault(r => r.Id == requestId && r.Quota.Lecturer.Id == lecturer.Id)
                ?? throw new KeyNotFoundException();
            decide(request, clock.GetUtcNow());
            return Notify(request, lecturer.Id, request.Enrollment.Student.Id);
        }, token);
    }

    public Task<IReadOnlyList<AlertDto>> AlertsAsync(CancellationToken token) =>
        repository.AlertsAsync(RoundAccess.ActiveUser(current).Id, token);

    private RequestDto Notify(SupervisionRequest request, Guid actorId, Guid recipientId)
    {
        publisher.Publish(new(request.Id, actorId, recipientId, request.Status,
            request.DecidedAt ?? request.CreatedAt, request.RejectionReason));
        return Describe(request);
    }

    private static RequestDto Describe(SupervisionRequest request)
    {
        var student = request.Enrollment.Student;
        var lecturer = request.Quota.Lecturer;
        return new(request.Id, student.Id, student.StudentCode, student.FullName, lecturer.Id, lecturer.FullName,
            request.Message, request.Status, request.CreatedAt, request.DecidedAt, request.RejectionReason,
            request.Status == RequestStatus.Approved ? request.Enrollment.Thesis?.Id : null);
    }
}
