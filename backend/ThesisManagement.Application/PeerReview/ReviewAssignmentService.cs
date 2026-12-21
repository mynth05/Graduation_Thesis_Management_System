using ThesisManagement.Application.Progress;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.PeerReview;

public sealed record ReviewCandidateDto(Guid ThesisId, string StudentCode, string StudentName,
    Guid SupervisorId, string SupervisorName, string? Title, DateTimeOffset? EligibleAt);

public sealed record ReviewerOptionDto(Guid LecturerId, string FullName, string Department);

public sealed record ReviewAssignmentDto(Guid ThesisId, Guid AssignmentId, Guid ReviewerId, string ReviewerName,
    Guid ChatId, ThesisStatus Status, DateTimeOffset AssignedAt);

public interface IReviewAssignmentRepository
{
    // Đồ án đủ điều kiện bảo vệ trong đợt, sinh viên thuộc phạm vi quản trị này.
    Task<IReadOnlyList<Thesis>> WaitingAsync(Guid roundId, Guid adminId, CancellationToken token);

    // Giảng viên đang hoạt động thuộc phạm vi quản trị trong năm học của đợt.
    Task<IReadOnlyList<Lecturer>> LecturersAsync(Guid roundId, Guid adminId, CancellationToken token);

    // Khóa đồ án, áp dụng phân công rồi lưu đồ án, phân công, box chat, thông báo và nhật ký trong một giao dịch.
    // Ném KeyNotFoundException nếu đồ án hoặc giảng viên không tồn tại hoặc ngoài phạm vi quản trị.
    Task<ReviewAssignmentDto> AssignAsync(Guid thesisId, Guid reviewerId, Guid adminId,
        Func<Thesis, Lecturer, ReviewAssignmentDto> assign, CancellationToken token);
}

// UC10: quản trị phân công giảng viên phản biện cho đồ án đủ điều kiện bảo vệ.
public sealed class ReviewAssignmentService(IReviewAssignmentRepository repository, ICurrentUser current,
    TimeProvider clock, IReviewerRooms rooms, ReviewAccessService access, ReviewAssignmentPublisher publisher)
{
    public async Task<ReviewCandidateDto[]> WaitingAsync(Guid roundId, CancellationToken token)
    {
        var admin = RoundAccess.Admin(current);
        var theses = await repository.WaitingAsync(roundId, admin.Id, token);
        return theses.Where(t => t.Status == ThesisStatus.Eligible && t.Review is null)
            .OrderBy(t => t.EligibleAt).Select(Describe).ToArray();
    }

    public async Task<ReviewerOptionDto[]> ReviewersAsync(Guid roundId, CancellationToken token)
    {
        var admin = RoundAccess.Admin(current);
        var lecturers = await repository.LecturersAsync(roundId, admin.Id, token);
        return lecturers.Where(l => l.Status == AccountStatus.Active).OrderBy(l => l.FullName)
            .Select(l => new ReviewerOptionDto(l.Id, l.FullName, l.Department.Name)).ToArray();
    }

    public Task<ReviewAssignmentDto> AssignAsync(Guid thesisId, Guid reviewerId, CancellationToken token)
    {
        var admin = RoundAccess.Admin(current);
        return repository.AssignAsync(thesisId, reviewerId, admin.Id, (thesis, reviewer) =>
        {
            var now = clock.GetUtcNow();
            // Domain kiểm tra: đủ điều kiện bảo vệ, chưa có phản biện, khác GVHD, còn hạn phản biện.
            var assignment = thesis.AssignReviewer(reviewer, now);
            // UC11 «include»: cấp quyền xem chỉ đọc báo cáo cuối và nhận xét 2 đợt; lỗi thì cả phân công bị hoàn tác.
            access.Grant(thesis, now);
            // Tạo box chat SV–GVPB qua hợp đồng của phân hệ tiến độ, trong cùng giao dịch.
            var chatId = rooms.Open(thesis);
            publisher.Publish(new ReviewAssignedEvent(thesis.Id, admin.Id, reviewer.Id, thesis.Student.Id,
                thesis.Student.FullName, reviewer.FullName, now));
            return new ReviewAssignmentDto(thesis.Id, assignment.Id, reviewer.Id, reviewer.FullName,
                chatId, thesis.Status, assignment.AssignedAt);
        }, token);
    }

    private static ReviewCandidateDto Describe(Thesis thesis) =>
        new(thesis.Id, thesis.Student.StudentCode, thesis.Student.FullName, thesis.Supervisor.Id,
            thesis.Supervisor.FullName, thesis.OfficialReport?.Title, thesis.EligibleAt);
}