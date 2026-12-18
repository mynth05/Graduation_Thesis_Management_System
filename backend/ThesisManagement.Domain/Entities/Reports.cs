namespace ThesisManagement.Domain.Entities;

public class Submission : Entity
{
    private protected Submission() { }

    internal Submission(FileRef file, DateTimeOffset submittedAt, MilestoneType stage, int version)
    {
        ArgumentNullException.ThrowIfNull(file);
        // Mỗi phiên bản giữ bản sao thông tin tệp riêng, kể cả khi cùng tham chiếu tệp lưu trữ.
        File = file with { };
        SubmittedAt = submittedAt;
        Version = version;
        Stage = stage;
    }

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

    internal void Edit(string content)
    {
        Ensure(Status == CommentStatus.Draft, "Published comment.");
        Content = Required(content);
    }

    internal void Publish()
    {
        Ensure(Status == CommentStatus.Draft, "Already published.");
        Status = CommentStatus.Published;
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

    public void Submit(FileRef file, DateTimeOffset now)
    {
        _thesis.Round.RequireOpen(now);
        _thesis.Student.RequireActive();
        Ensure(now >= CreatedAt && !IsPublished && !SubmissionDeadline.IsPassed(now) &&
            (Official is null || now >= Official.SubmittedAt), "Submission closed.");
        _versions.Add(new Submission(file, now, Stage, (Official?.Version ?? 0) + 1));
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

    public void PublishComment(DateTimeOffset now)
    {
        RequireCommentWindow(now);
        Ensure(now >= CommentedAt && now >= (Official?.SubmittedAt ?? CreatedAt), "Comment or valid time required.");
        (_comment ?? throw new InvalidOperationException("Comment required.")).Publish();
        PublishedAt = now;
    }
}
