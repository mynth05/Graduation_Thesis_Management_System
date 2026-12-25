using ThesisManagement.Application.Progress;
using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Application.Committees;

public sealed record CommitteeThesisItem(Guid ThesisId, string StudentCode, string StudentName, string? Title,
    DateTimeOffset Start, DateTimeOffset End, Guid RoundId, string Round);

public sealed record CommitteeDossierDto(Guid ThesisId, string StudentCode, string StudentName,
    string SupervisorName, string ReviewerName, string? Title, string? FileName,
    string Strengths, string Weaknesses, string Questions, DateTimeOffset ReviewPublishedAt);

public interface ICommitteeDossierStore
{
    // Đồ án mà giảng viên đang có quyền xem với tư cách thành viên hội đồng.
    Task<IReadOnlyList<Thesis>> GrantedAsync(Guid lecturerId, CancellationToken token);

    // Hồ sơ kèm báo cáo cuối và đánh giá phản biện; null nếu không có quyền còn hiệu lực.
    Task<Thesis?> DossierAsync(Guid thesisId, Guid lecturerId, CancellationToken token);
}

// UC22: thành viên hội đồng xem hồ sơ và đánh giá phản biện đã công bố, chỉ đọc.
public sealed class CommitteeDossierService(ICommitteeDossierStore store, ICurrentUser current, IPrivateFiles files)
{
    private Lecturer Member() =>
        RoundAccess.ActiveUser(current) as Lecturer ?? throw new UnauthorizedAccessException();

    public async Task<CommitteeThesisItem[]> AssignedAsync(CancellationToken token)
    {
        var theses = await store.GrantedAsync(Member().Id, token);
        return theses.OrderBy(t => t.Committee!.Start).ThenBy(t => t.Student.StudentCode)
            .Select(t => new CommitteeThesisItem(t.Id, t.Student.StudentCode, t.Student.FullName,
                t.OfficialReport?.Title, t.Committee!.Start, t.Committee.End,
                t.Round.Id, t.Round.Name + " · " + t.Round.AcademicYear)).ToArray();
    }

    public async Task<CommitteeDossierDto> DossierAsync(Guid thesisId, CancellationToken token)
    {
        var thesis = await LoadAsync(thesisId, token);
        // Bản nháp của phản biện không bao giờ lộ cho hội đồng.
        if (thesis.Review?.Evaluation is not { IsPublished: true } review) throw new KeyNotFoundException();
        return new(thesis.Id, thesis.Student.StudentCode, thesis.Student.FullName, thesis.Supervisor.FullName,
            thesis.Review.Reviewer.FullName, thesis.OfficialReport?.Title, thesis.OfficialReport?.File.FileName,
            review.Strengths!, review.Weaknesses!, review.Questions!, review.PublishedAt!.Value);
    }

    public async Task<Download> DownloadFinalAsync(Guid thesisId, CancellationToken token)
    {
        var report = (await LoadAsync(thesisId, token)).OfficialReport ?? throw new KeyNotFoundException();
        return await files.ReadAsync(report.File, token);
    }

    private async Task<Thesis> LoadAsync(Guid thesisId, CancellationToken token) =>
        await store.DossierAsync(thesisId, Member().Id, token) ?? throw new KeyNotFoundException();
}
