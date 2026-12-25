namespace ThesisManagement.Domain.Entities;

public class Submission : Entity
{
    private protected Submission() { }

    internal Submission(FileRef file, DateTimeOffset submittedAt, MilestoneType stage, int version, string? summary = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        // Mỗi phiên bản giữ bản sao thông tin tệp riêng, kể cả khi cùng tham chiếu tệp lưu trữ.
        File = file with { };
        SubmittedAt = submittedAt;
        Version = version;
        Stage = stage;
        Summary = summary;
    }

    public string? Summary { get; private set; }
    public int Version { get; private set; }
    public FileRef File { get; private set; } = null!;
    public DateTimeOffset SubmittedAt { get; private set; }
    public MilestoneType Stage { get; private set; }
}

public sealed class FinalReport : Submission
{
    private FinalReport() { }

    internal FinalReport(string title, FileRef file, DateTimeOffset now, long limit, int version)
        : base(file, now, MilestoneType.FinalReport, version)
    {
        Title = Required(title);
        Ensure(file.IsPdf && file.SizeBytes <= limit, "Invalid final PDF.");
    }

    public string Title { get; private set; } = null!;
}

public sealed class ProgressComment : Entity
{
    internal ProgressComment(string content) => Content = Required(content);
    public string Content { get; private set; }
    public CommentStatus Status { get; private set; }

    public bool MissingSubmission { get; private set; }
    private CommentState State => Status == CommentStatus.Draft ? Draft.Instance : Published.Instance;

    internal void Edit(string content) => State.Edit(this, content);
    internal void Publish(bool missing) => State.Publish(this, missing);

    private abstract class CommentState
    {
        public abstract void Edit(ProgressComment comment, string content);
        public abstract void Publish(ProgressComment comment, bool missing);
    }

    private sealed class Draft : CommentState
    {
        public static readonly Draft Instance = new();
        public override void Edit(ProgressComment comment, string content) => comment.Content = Required(content);
        public override void Publish(ProgressComment comment, bool missing)
        {
            comment.MissingSubmission = missing;
            comment.Status = CommentStatus.Published;
        }
    }

    private sealed class Published : CommentState
    {
        public static readonly Published Instance = new();
        public override void Edit(ProgressComment comment, string content) =>
            throw new InvalidOperationException("Published comment.");
        public override void Publish(ProgressComment comment, bool missing) =>
            throw new InvalidOperationException("Already published.");
    }
}

public sealed class ProgressStage : Entity
{
    private ProgressStage() { }

    private readonly List<Submission> _versions = [];
    private Thesis _thesis = null!;

    internal ProgressStage(Thesis thesis, MilestoneType stage, DateTimeOffset createdAt)
    {
        _thesis = thesis;
        CreatedAt = createdAt;
        Stage = stage;
    }

    public MilestoneType Stage { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CommentedAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public Milestone SubmissionDeadline => _thesis.Round.GetMilestone(Stage);
    public Milestone CommentDeadline => _thesis.Round.GetMilestone(Stage switch
    {
        MilestoneType.FirstProgress => MilestoneType.FirstComment,
        MilestoneType.SecondProgress => MilestoneType.SecondComment,
        _ => throw new InvalidOperationException("Invalid progress stage.")
    });
    private ProgressComment? _comment;
    public bool IsPublished => _comment?.Status == CommentStatus.Published;
    public ProgressComment? PublishedComment => IsPublished ? _comment : null;

    public ProgressComment? ReadComment(User reader)
    {
        reader.RequireActive();
        if (reader.Id == _thesis.Supervisor.Id) return _comment;
        if (reader.Id == _thesis.Student.Id) return PublishedComment;
        throw new UnauthorizedAccessException();
    }
    public IReadOnlyList<Submission> Versions => _versions.OrderBy(v => v.Version).ToList().AsReadOnly();
    public Submission? Official => _versions.MaxBy(v => v.Version);

    public void Submit(FileRef file, DateTimeOffset now) => AddVersion(file, null, now);

    public void Submit(FileRef file, string summary, DateTimeOffset now) => AddVersion(file, Required(summary), now);

    private void AddVersion(FileRef file, string? summary, DateTimeOffset now)
    {
        _thesis.Round.RequireOpen(now);
        _thesis.Student.RequireActive();
        Ensure(now >= CreatedAt && !IsPublished && !SubmissionDeadline.IsPassed(now) &&
            (Official is null || now >= Official.SubmittedAt), "Submission closed.");
        _versions.Add(new Submission(file, now, Stage, (Official?.Version ?? 0) + 1, summary));
    }

    private void RequireCommentWindow(DateTimeOffset now)
    {
        _thesis.Round.RequireOpen(now);
        _thesis.Supervisor.RequireActive();
        Ensure(!CommentDeadline.IsPassed(now) && now >= (CommentedAt ?? CreatedAt),
            "Outside the comment window.");
    }

    public void CommentOnProgress(string content, DateTimeOffset now)
    {
        RequireCommentWindow(now);
        if (_comment is null) _comment = new ProgressComment(content);
        else _comment.Edit(content);
        CommentedAt = now;
    }

    // UC05 E1: chưa có bài nộp thì chỉ công bố sau hạn nộp, vì sinh viên vẫn còn quyền nộp.
    public void PublishComment(DateTimeOffset now)
    {
        RequireCommentWindow(now);
        Ensure(Official is not null || SubmissionDeadline.IsPassed(now), "Submission still open.");
        Ensure(now >= CommentedAt && now >= (Official?.SubmittedAt ?? CreatedAt), "Comment or valid time required.");
        (_comment ?? throw new InvalidOperationException("Comment required.")).Publish(Official is null);
        PublishedAt = now;
    }
}
