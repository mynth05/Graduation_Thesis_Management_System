namespace ThesisManagement.Domain.Entities;

public class Submission : Entity
{
    private protected Submission() { }

    internal Submission(FileRef file, DateTimeOffset submittedAt, MilestoneType stage, int version)
    {
        File = file ?? throw new ArgumentNullException(nameof(file));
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
    public ProgressComment? Comment { get; private set; }
    public bool IsPublished => Comment?.Status == CommentStatus.Published;
    public IReadOnlyList<Submission> Versions => _versions.OrderBy(v => v.Version).ToList().AsReadOnly();
    public Submission? Official => _versions.MaxBy(v => v.Version);

    public void Submit(FileRef file, DateTimeOffset now)
    {
        _thesis.Round.RequireOpen(now);
        _thesis.Student.RequireActive();
        Ensure(now >= CreatedAt && !IsPublished && now <= _thesis.Round.Date(Stage) &&
            (Official is null || now >= Official.SubmittedAt), "Submission closed.");
        _versions.Add(new Submission(file, now, Stage, (Official?.Version ?? 0) + 1));
    }

    public void CommentOnProgress(string content, DateTimeOffset now)
    {
        _thesis.Round.RequireOpen(now);
        _thesis.Supervisor.RequireActive();
        Ensure(now >= (CommentedAt ?? CreatedAt), "Backdated comment.");
        if (Comment is null) Comment = new ProgressComment(content);
        else Comment.Edit(content);
        CommentedAt = now;
    }

    public void PublishComment(DateTimeOffset now)
    {
        _thesis.Round.RequireOpen(now);
        _thesis.Supervisor.RequireActive();
        Ensure(now >= CommentedAt && now >= (Official?.SubmittedAt ?? CreatedAt), "Comment or valid time required.");
        Comment!.Publish();
        PublishedAt = now;
    }
}
