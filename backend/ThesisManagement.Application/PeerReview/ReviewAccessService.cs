using ThesisManagement.Application.Progress;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Application.PeerReview;

public sealed record ReviewThesisItem(Guid ThesisId, string StudentCode, string StudentName, string? Title,
    DateTimeOffset? AssignedAt, Guid RoundId, string Round);

public sealed record ReviewCommentDto(int Stage, string Content, bool MissingSubmission, DateTimeOffset? PublishedAt);

public sealed record ReviewDossierDto(Guid ThesisId, string StudentCode, string StudentName, string SupervisorName,
    VersionDto? FinalReport, IReadOnlyList<ReviewCommentDto> Comments);

public interface IReviewAccessStore
{
    // Thêm quyền vào giao dịch đang mở của bên gọi (UC10); bên gọi lưu.
    void Add(AccessGrant grant);

    // Đồ án mà giảng viên đang có quyền phản biện còn hiệu lực.
    Task<IReadOnlyList<Thesis>> GrantedAsync(Guid lecturerId, CancellationToken token);

    // Hồ sơ đồ án kèm tiến độ, nhận xét và báo cáo cuối; null nếu giảng viên không có quyền còn hiệu lực.
    Task<Thesis?> DossierAsync(Guid thesisId, Guid lecturerId, CancellationToken token);
}

// UC11: cấp quyền xem chỉ đọc cho giảng viên phản biện. UC10 gọi bên trong giao dịch phân công;
// nếu không cấp được (hồ sơ thiếu) thì ném lỗi và UC10 hoàn tác phân công (luồng L1).
public sealed class ReviewAccessService(IReviewAccessStore store)
{
    public AccessGrant Grant(Thesis thesis, DateTimeOffset now)
    {
        var grant = AccessGrant.ForReviewer(thesis, now);
        store.Add(grant);
        return grant;
    }
}

// Giảng viên phản biện xem hồ sơ được chuyển qua UC11, chỉ đọc.
public sealed class ReviewDossierService(IReviewAccessStore store, ICurrentUser current, IPrivateFiles files)
{
    private Lecturer Reviewer() =>
        RoundAccess.ActiveUser(current) as Lecturer ?? throw new UnauthorizedAccessException();

    public async Task<ReviewThesisItem[]> AssignedAsync(CancellationToken token)
    {
        var reviewer = Reviewer();
        var theses = await store.GrantedAsync(reviewer.Id, token);
        return theses.OrderBy(t => t.Student.StudentCode)
            .Select(t => new ReviewThesisItem(t.Id, t.Student.StudentCode, t.Student.FullName,
                t.OfficialReport?.Title, t.Review?.AssignedAt,
                t.Round.Id, t.Round.Name + " · " + t.Round.AcademicYear)).ToArray();
    }

    public async Task<ReviewDossierDto> DossierAsync(Guid thesisId, CancellationToken token) =>
        Describe(await LoadAsync(thesisId, token));

    public async Task<Download> DownloadFinalAsync(Guid thesisId, CancellationToken token)
    {
        var thesis = await LoadAsync(thesisId, token);
        var report = thesis.OfficialReport ?? throw new KeyNotFoundException();
        return await files.ReadAsync(report.File, token);
    }

    private async Task<Thesis> LoadAsync(Guid thesisId, CancellationToken token)
    {
        var reviewer = Reviewer();
        return await store.DossierAsync(thesisId, reviewer.Id, token) ?? throw new KeyNotFoundException();
    }

    // Chỉ trả nhận xét đã công bố; bản nháp của GVHD không bao giờ lộ cho phản biện.
    private static ReviewDossierDto Describe(Thesis thesis) =>
        new(thesis.Id, thesis.Student.StudentCode, thesis.Student.FullName, thesis.Supervisor.FullName,
            thesis.OfficialReport is { } r
                ? new VersionDto(r.Id, r.Version, r.File.FileName, r.File.SizeBytes, r.SubmittedAt, r.Summary, r.Title)
                : null,
            thesis.Progress
                .Select((stage, index) => stage.PublishedComment is { } c
                    ? new ReviewCommentDto(index + 1, c.Content, c.MissingSubmission, stage.PublishedAt)
                    : null)
                .OfType<ReviewCommentDto>().ToArray());
}