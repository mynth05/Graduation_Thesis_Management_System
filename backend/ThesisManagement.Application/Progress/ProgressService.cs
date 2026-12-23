using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Progress;

public sealed class ProgressService(IProgressRepository repository, ICurrentUser current, TimeProvider clock,
    IPrivateFiles files, FilePolicy policy, IEnumerable<IPublishedOutcomes> outcomes)
{
    private User Actor => RoundAccess.ActiveUser(current);

    public Task<ThesisItem[]> ListAsync(CancellationToken token) => repository.ListAsync(Actor.Id, token);
    public Task<NoticeDto[]> NoticesAsync(CancellationToken token) => repository.NoticesAsync(Actor.Id, token);

    public Task MarkReadAsync(Guid id, CancellationToken token) =>
        repository.MarkReadAsync(Actor, id, clock.GetUtcNow(), token);

    private void RequireAccess(Thesis thesis, bool? student = null)
    {
        if (student != false && Actor.Id == thesis.Student.Id) return;
        if (student != true && Actor.Id == thesis.Supervisor.Id) return;
        throw new UnauthorizedAccessException();
    }

    private static ProgressStage Stage(Thesis thesis, int number) =>
        number is 1 or 2 ? thesis.Progress[number - 1] : throw new ArgumentOutOfRangeException(nameof(number));

    private static VersionDto Describe(Submission version) => new(version.Id, version.Version, version.File.FileName,
        version.File.SizeBytes, version.SubmittedAt, version.Summary, (version as FinalReport)?.Title);

    private CommentDto? Comment(ProgressStage stage) => stage.ReadComment(Actor) is { } c
        ? new(c.Content, stage.IsPublished, c.MissingSubmission) : null;

    public async Task<ThesisDto> GetAsync(Guid id, CancellationToken token)
    {
        var thesis = await repository.ReadAsync(id, false, token);
        RequireAccess(thesis);
        return new(id, thesis.Progress.Select((stage, index) => new StageDto(index + 1, stage.SubmissionDeadline.At,
            stage.CommentDeadline.At, stage.Versions.Select(Describe).ToArray(), Comment(stage))).ToArray(),
            thesis.Reports.Select(Describe).ToArray())
        {
            CanSubmitFinal = thesis.CanSubmitFinal(clock.GetUtcNow()),
            MaxPdfBytes = thesis.Round.MaxPdfBytes
        };
    }

    public async Task<StudentOutcome> PublishedAsync(Guid id, CancellationToken token)
    {
        var thesis = await repository.ReadAsync(id, false, token);
        RequireAccess(thesis, true);
        var external = outcomes.SingleOrDefault();
        return new(Comment(Stage(thesis, 1)), Comment(Stage(thesis, 2)),
            external is null ? null : await external.ReadAsync(id, Actor.Id, token));
    }

    public async Task<Download> DownloadAsync(Guid id, Guid versionId, CancellationToken token)
    {
        var thesis = await repository.ReadAsync(id, false, token);
        RequireAccess(thesis);
        var version = thesis.Progress.SelectMany(s => s.Versions).Concat(thesis.Reports)
            .SingleOrDefault(v => v.Id == versionId) ?? throw new KeyNotFoundException();
        return await files.ReadAsync(version.File, token);
    }

    public async Task<VersionDto> SubmitAsync(Guid id, int? number, string text, Upload upload, CancellationToken token)
    {
        var snapshot = await repository.ReadAsync(id, false, token);
        RequireAccess(snapshot, true);
        var file = await files.StageAsync(upload, number is null ? snapshot.Round.MaxPdfBytes : policy.ProgressBytes,
            number is null, token);
        return await repository.ChangeAsync<VersionDto>(id, false, thesis =>
        {
            RequireAccess(thesis, true);
            var now = clock.GetUtcNow();
            Submission version;
            string body;
            if (number is int index)
            {
                var stage = Stage(thesis, index);
                stage.Submit(file, text, now);
                version = stage.Official!;
                body = $"Đã nộp báo cáo tiến độ lần {index}.";
            }
            else
            {
                thesis.SubmitFinal(text, file, now);
                version = thesis.OfficialReport!;
                body = "Đã nộp báo cáo cuối. Cần xác nhận điều kiện bảo vệ.";
            }
            return (Describe(version), new(new Notification(thesis.Supervisor, NotificationType.Progress,
                $"{body} ({id})", now)));
        }, token);
    }

    public Task<CommentDto> CommentAsync(Guid id, int number, string? content, bool publish, CancellationToken token) =>
        repository.ChangeAsync<CommentDto>(id, false, thesis =>
        {
            RequireAccess(thesis, false);
            var stage = Stage(thesis, number);
            var now = clock.GetUtcNow();
            if (content is not null) stage.CommentOnProgress(content, now);
            else if (!publish) throw new ArgumentNullException(nameof(content));
            if (!publish) return (Comment(stage)!, null);
            stage.PublishComment(now);
            return (Comment(stage)!, new(new Notification(thesis.Student, NotificationType.Progress,
                $"Đã công bố nhận xét lần {number} ({id}).", now)));
        }, token);
}
