using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Defense;

public sealed record DefenseCandidateDto(Guid ThesisId, Guid StudentId, string StudentCode, string StudentName,
    string? Title, DateTimeOffset? SubmittedAt, ThesisStatus Status, DateTimeOffset? DecidedAt, string? Reason,
    int? ReportVersion);

// Sinh viên đã nộp phiên bản mới sau khi giảng viên mở hồ sơ: quyết định phải dựa trên bản mới nhất.
public sealed class ReportChangedException(Guid thesisId)
    : Exception("Báo cáo cuối đã có phiên bản mới. Hãy tải lại trước khi quyết định.")
{
    public Guid ThesisId { get; } = thesisId;
}

public interface IDefenseRepository
{
    // Đồ án trong đợt do giảng viên này hướng dẫn, kèm báo cáo cuối và tiến độ.
    Task<IReadOnlyList<Thesis>> SupervisedAsync(Guid roundId, Guid lecturerId, CancellationToken token);

    // Quản trị phụ trách sinh viên của đồ án trong năm học của đợt.
    Task<IReadOnlyList<Guid>> AdminsAsync(Guid thesisId, CancellationToken token);

    // Khóa đồ án, áp dụng thay đổi rồi lưu đồ án, thông báo và nhật ký trong cùng giao dịch.
    // Ném KeyNotFoundException nếu đồ án không tồn tại hoặc không do giảng viên này hướng dẫn.
    Task<DefenseCandidateDto> ChangeAsync(Guid thesisId, Guid lecturerId,
        Func<Thesis, DefenseCandidateDto> change, CancellationToken token);
}

// UC09: giảng viên hướng dẫn xác nhận đồ án đủ hoặc không đủ điều kiện bảo vệ.
public sealed class DefenseEligibilityService(IDefenseRepository repository, ICurrentUser current,
    TimeProvider clock, DefensePublisher publisher)
{
    private Lecturer Lecturer() =>
        RoundAccess.ActiveUser(current) as Lecturer ?? throw new UnauthorizedAccessException();

    // Danh sách đồ án đã nộp báo cáo cuối, đang chờ giảng viên quyết định.
    public async Task<DefenseCandidateDto[]> WaitingAsync(Guid roundId, CancellationToken token)
    {
        var lecturer = Lecturer();
        var theses = await repository.SupervisedAsync(roundId, lecturer.Id, token);
        return theses.Where(t => t.Supervisor.Id == lecturer.Id && t.Status == ThesisStatus.FinalSubmitted)
            .OrderBy(t => t.OfficialReport?.SubmittedAt).Select(Describe).ToArray();
    }

    // reportVersion: phiên bản báo cáo cuối giảng viên đã xem.
    public Task<DefenseCandidateDto> ApproveAsync(Guid thesisId, int reportVersion, CancellationToken token) =>
        DecideAsync(thesisId, reportVersion, (thesis, now) => thesis.ConfirmEligibility(now), token);

    public Task<DefenseCandidateDto> RejectAsync(Guid thesisId, string reason, int reportVersion,
        CancellationToken token) =>
        DecideAsync(thesisId, reportVersion, (thesis, now) => thesis.RejectEligibility(reason, now), token);

    private async Task<DefenseCandidateDto> DecideAsync(Guid thesisId, int reportVersion,
        Action<Thesis, DateTimeOffset> decide, CancellationToken token)
    {
        var lecturer = Lecturer();
        var admins = await repository.AdminsAsync(thesisId, token);
        return await repository.ChangeAsync(thesisId, lecturer.Id, thesis =>
        {
            if (thesis.Supervisor.Id != lecturer.Id) throw new KeyNotFoundException();
            if (thesis.OfficialReport?.Version != reportVersion) throw new ReportChangedException(thesis.Id);
            var now = clock.GetUtcNow();
            decide(thesis, now);
            publisher.Publish(new DefenseEvent(thesis.Id, lecturer.Id, thesis.Student.Id, admins,
                thesis.Status, now, thesis.IneligibilityReason));
            return Describe(thesis);
        }, token);
    }

    private static DefenseCandidateDto Describe(Thesis thesis) =>
        new(thesis.Id, thesis.Student.Id, thesis.Student.StudentCode, thesis.Student.FullName,
            thesis.OfficialReport?.Title, thesis.OfficialReport?.SubmittedAt, thesis.Status,
            thesis.Status == ThesisStatus.NotEligible ? thesis.IneligibleAt : thesis.EligibleAt,
            thesis.IneligibilityReason, thesis.OfficialReport?.Version);
}
