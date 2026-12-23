using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Committees;

public sealed record CommitteeMemberInput(Guid LecturerId, CommitteeRole Role);
public sealed record CommitteeInput(DateTimeOffset Start, DateTimeOffset End,
    IReadOnlyList<CommitteeMemberInput> Members, IReadOnlyList<Guid> ThesisIds);
public sealed record MembersInput(IReadOnlyList<CommitteeMemberInput> Members);

public sealed record CommitteeMemberDto(Guid LecturerId, string Name, CommitteeRole Role);
public sealed record CommitteeDto(Guid Id, Guid RoundId, DateTimeOffset Start, DateTimeOffset End,
    IReadOnlyList<CommitteeMemberDto> Members, IReadOnlyList<Guid> ThesisIds);
// Hội đồng đã lập trong đợt mà quản trị được sửa (N5).
public sealed record ScheduledCommitteeDto(Guid Id, DateTimeOffset Start, DateTimeOffset End,
    IReadOnlyList<CommitteeMemberDto> Members, IReadOnlyList<string> Students);
public sealed record ReadyThesisDto(Guid ThesisId, string StudentCode, string StudentName,
    string SupervisorName, string ReviewerName, DateTimeOffset ReviewPublishedAt);

// Dữ liệu trong giao dịch đã khóa đợt; mọi truy vấn đã lọc theo đợt và phạm vi của quản trị.
public interface ICommitteeWorkspace
{
    ThesisRound Round { get; }
    Task<IReadOnlyList<Lecturer>> LecturersAsync(Guid[] ids, CancellationToken token);
    Task<IReadOnlyList<Thesis>> ThesesAsync(Guid[] ids, CancellationToken token);
    Task<Committee?> CommitteeAsync(Guid committeeId, CancellationToken token);
    Task<IReadOnlyList<Thesis>> ScheduledAsync(Guid committeeId, CancellationToken token);
    // Mọi hội đồng (mọi đợt) có khung giờ giao với khoảng này, kèm thành viên.
    Task<IReadOnlyList<Committee>> OverlappingAsync(DateTimeOffset start, DateTimeOffset end, CancellationToken token);
    Task<IReadOnlyList<AccessGrant>> CommitteeGrantsAsync(Guid[] thesisIds, CancellationToken token);
    void Add(Committee committee);
    void Add(AccessGrant grant);
}

public interface ICommitteeRepository
{
    // Đồ án UnderReview trong đợt, thuộc phạm vi quản trị, kèm phản biện và đánh giá.
    Task<IReadOnlyList<Thesis>> UnderReviewAsync(Guid roundId, Guid adminId, CancellationToken token);

    // Đồ án đã xếp vào các hội đồng của đợt mà quản trị được sửa, kèm hội đồng và thành viên.
    Task<IReadOnlyList<Thesis>> ScheduledAsync(Guid roundId, Guid adminId, CancellationToken token);

    // Khóa đợt, chạy thay đổi rồi lưu hội đồng, quyền, thông báo và nhật ký trong một giao dịch.
    Task<T> ChangeAsync<T>(Guid roundId, Guid adminId, Func<ICommitteeWorkspace, Task<T>> change,
        CancellationToken token);
}

// UC13: quản trị lập hội đồng bảo vệ và sửa thành viên trước buổi bảo vệ.
public sealed class CommitteeService(ICommitteeRepository repository, ICurrentUser current,
    TimeProvider clock, CommitteePublisher publisher)
{
    private Admin Admin() => RoundAccess.ActiveUser(current) as Admin ?? throw new UnauthorizedAccessException();

    // N4: chỉ hiển thị đồ án đã có đánh giá phản biện công bố và chưa được xếp.
    public async Task<ReadyThesisDto[]> ReadyAsync(Guid roundId, CancellationToken token)
    {
        var admin = Admin();
        var theses = await repository.UnderReviewAsync(roundId, admin.Id, token);
        return theses.Where(Ready).OrderBy(t => t.Student.StudentCode)
            .Select(t => new ReadyThesisDto(t.Id, t.Student.StudentCode, t.Student.FullName,
                t.Supervisor.FullName, t.Review!.Reviewer.FullName, t.Review.Evaluation!.PublishedAt!.Value))
            .ToArray();
    }

    // N5: các hội đồng đã lập để quản trị xem và chọn sửa thành viên.
    public async Task<ScheduledCommitteeDto[]> ListAsync(Guid roundId, CancellationToken token)
    {
        var theses = await repository.ScheduledAsync(roundId, Admin().Id, token);
        return theses.GroupBy(t => t.Committee!.Id).Select(group =>
        {
            var committee = group.First().Committee!;
            return new ScheduledCommitteeDto(committee.Id, committee.Start, committee.End, Members(committee),
                group.OrderBy(t => t.Student.StudentCode)
                    .Select(t => $"{t.Student.FullName} · {t.Student.StudentCode}").ToArray());
        }).OrderBy(c => c.Start).ToArray();
    }

    public Task<CommitteeDto> CreateAsync(Guid roundId, CommitteeInput input, CancellationToken token)
    {
        var admin = Admin();
        return repository.ChangeAsync(roundId, admin.Id, async work =>
        {
            var now = clock.GetUtcNow();
            var ids = (input.ThesisIds ?? []).Distinct().ToArray();
            if (ids.Length == 0) throw new ArgumentException("Theses required.");
            var committee = Committee.Plan(work.Round, input.Start, input.End,
                await MembersAsync(work, input.Members, token), now);                  // bước 1–3, N1
            await RequireFreeAsync(work, committee, token);                            // N3
            var theses = await work.ThesesAsync(ids, token);
            if (theses.Count != ids.Length) throw new KeyNotFoundException();
            foreach (var thesis in theses)
            {
                if (!Ready(thesis)) throw new InvalidOperationException("Published review required."); // N4
                if (committee.Contains(thesis.Supervisor))
                    throw new InvalidOperationException("Supervisor in committee.");                  // N2
            }
            foreach (var thesis in theses) thesis.Schedule(committee, now);
            work.Add(committee);                                                       // bước 4
            foreach (var thesis in theses)                                             // bước 5: UC22
            foreach (var member in committee.Members)
                work.Add(AccessGrant.ForCommittee(thesis, member.Lecturer, now));
            publisher.Publish(new CommitteeEvent(committee.Id, admin.Id, CommitteeAction.Created,
                MemberIds(committee), theses.Select(t => t.Student.Id).ToArray(), [], committee.Start, now));
            return Describe(committee, theses);
        }, token);
    }

    // N5: sửa thành viên trước buổi bảo vệ.
    public Task<CommitteeDto> ChangeMembersAsync(Guid roundId, Guid committeeId, MembersInput input,
        CancellationToken token)
    {
        var admin = Admin();
        return repository.ChangeAsync(roundId, admin.Id, async work =>
        {
            var now = clock.GetUtcNow();
            var committee = await work.CommitteeAsync(committeeId, token) ?? throw new KeyNotFoundException();
            var theses = await work.ScheduledAsync(committeeId, token);
            var removed = committee.ReplaceMembers(await MembersAsync(work, input.Members, token), theses, now);
            await RequireFreeAsync(work, committee, token);                            // N3

            // Thực hiện lại UC22: thu hồi quyền người cũ, cấp cho người mới.
            var grants = await work.CommitteeGrantsAsync(theses.Select(t => t.Id).ToArray(), token);
            foreach (var grant in grants.Where(g => g.IsActive &&
                         committee.Members.All(m => m.Lecturer.Id != g.GranteeId)))
                grant.Revoke(now);
            foreach (var thesis in theses)
            foreach (var member in committee.Members.Where(m => !grants.Any(g =>
                         g.IsActive && g.ThesisId == thesis.Id && g.GranteeId == m.Lecturer.Id)))
                work.Add(AccessGrant.ForCommittee(thesis, member.Lecturer, now));

            publisher.Publish(new CommitteeEvent(committee.Id, admin.Id, CommitteeAction.MembersChanged,
                MemberIds(committee), theses.Select(t => t.Student.Id).ToArray(),
                removed.Select(l => l.Id).ToArray(), committee.Start, now));
            return Describe(committee, theses);
        }, token);
    }

    private static bool Ready(Thesis thesis) => thesis.Status == ThesisStatus.UnderReview &&
        thesis.Committee is null && thesis.Review?.Evaluation?.IsPublished == true;

    private static async Task<CommitteeMember[]> MembersAsync(ICommitteeWorkspace work,
        IReadOnlyList<CommitteeMemberInput>? input, CancellationToken token)
    {
        if (input is null) throw new ArgumentException("Members required.");
        var lecturers = await work.LecturersAsync(input.Select(m => m.LecturerId).Distinct().ToArray(), token);
        return input.Select(m => new CommitteeMember(
            lecturers.SingleOrDefault(l => l.Id == m.LecturerId) ?? throw new KeyNotFoundException(), m.Role))
            .ToArray();
    }

    // N3: giảng viên đã thuộc hội đồng khác cùng khung giờ.
    private static async Task RequireFreeAsync(ICommitteeWorkspace work, Committee committee, CancellationToken token)
    {
        var others = await work.OverlappingAsync(committee.Start, committee.End, token);
        if (others.Any(committee.ConflictsWith)) throw new InvalidOperationException("Committee schedule conflict.");
    }

    private static Guid[] MemberIds(Committee committee) => committee.Members.Select(m => m.Lecturer.Id).ToArray();

    private static CommitteeDto Describe(Committee committee, IEnumerable<Thesis> theses) =>
        new(committee.Id, committee.Round.Id, committee.Start, committee.End, Members(committee),
            theses.Select(t => t.Id).ToArray());
    private static CommitteeMemberDto[] Members(Committee committee) => committee.Members.OrderBy(m => m.Role)
        .Select(m => new CommitteeMemberDto(m.Lecturer.Id, m.Lecturer.FullName, m.Role)).ToArray();
}