namespace ThesisManagement.Domain.Entities;

// Factory Method (UC14 bước 1): mỗi vai trò chấm là một creator. Creator kiểm tra giảng viên có giữ vai trò
// trên đồ án rồi tạo đúng loại điểm. Thêm vai trò chấm mới chỉ cần thêm một lớp con.
public abstract class GradingRole
{
    public abstract ScoreType Type { get; }

    // Giảng viên có giữ vai trò này trên đồ án không (thời điểm được Result.Record kiểm tra).
    public bool Holds(Thesis thesis, Lecturer lecturer) => FindExaminer(thesis, lecturer.Id) is not null;

    // Giảng viên giữ vai trò này, lấy từ chính đồ án; null nếu không phải người chấm.
    protected abstract Lecturer? FindExaminer(Thesis thesis, Guid lecturerId);

    // Factory method: lớp con quyết định tạo loại Score nào.
    protected abstract Score CreateScore(Lecturer examiner, decimal value, string? comment);

    public Score Issue(Thesis thesis, Lecturer examiner, decimal value, string? comment)
    {
        ArgumentNullException.ThrowIfNull(thesis);
        ArgumentNullException.ThrowIfNull(examiner);
        var holder = FindExaminer(thesis, examiner.Id) ?? throw new InvalidOperationException("Not a grader.");    
        return CreateScore(holder, value, comment);
    }

    public static IReadOnlyList<GradingRole> All { get; } =
        [new SupervisorGrading(), new ReviewerGrading(), new DefenseGrading()];

    public static GradingRole For(ScoreType type) => All.Single(role => role.Type == type);

    // Một giảng viên có thể giữ nhiều vai trò, ví dụ vừa phản biện vừa trong hội đồng.
    public static IReadOnlyList<GradingRole> HeldBy(Thesis thesis, Lecturer lecturer) =>
        All.Where(role => role.Holds(thesis, lecturer)).ToList();
}

public sealed class SupervisorGrading : GradingRole
{
    public override ScoreType Type => ScoreType.Supervisor;
    protected override Lecturer? FindExaminer(Thesis thesis, Guid lecturerId) =>
        thesis.Supervisor.Id == lecturerId ? thesis.Supervisor : null;
    protected override Score CreateScore(Lecturer examiner, decimal value, string? comment) =>
        new SupervisorScore(examiner, value);
}

public sealed class ReviewerGrading : GradingRole
{
    public override ScoreType Type => ScoreType.Reviewer;
    protected override Lecturer? FindExaminer(Thesis thesis, Guid lecturerId) =>
        thesis.Review?.Reviewer is { } reviewer && reviewer.Id == lecturerId ? reviewer : null;
    protected override Score CreateScore(Lecturer examiner, decimal value, string? comment) =>
        new ReviewerScore(examiner, value);
}

public sealed class DefenseGrading : GradingRole
{
    public override ScoreType Type => ScoreType.Defense;
    protected override Lecturer? FindExaminer(Thesis thesis, Guid lecturerId) =>
        thesis.Committee?.Members.SingleOrDefault(m => m.Lecturer.Id == lecturerId)?.Lecturer;
    protected override Score CreateScore(Lecturer examiner, decimal value, string? comment) =>
        new DefenseScoreSheet(examiner, value, comment ?? "");
}

// Strategy (UC14 hậu điều kiện 2): cách tổng hợp các phiếu điểm bảo vệ thành điểm hội đồng.
public interface IDefenseScoreStrategy
{
    // Trả null khi chưa đủ phiếu.
    decimal? Combine(IReadOnlyList<DefenseScoreSheet> sheets);
}

// Mặc định theo báo cáo: đủ 3 phiếu thì lấy trung bình cộng, làm tròn đến 0,1.
public sealed class AverageOfThreeSheets : IDefenseScoreStrategy
{
    public decimal? Combine(IReadOnlyList<DefenseScoreSheet> sheets) =>
        sheets.Count == 3 ? Score.Round(sheets.Average(s => s.Value)) : null;
}

// Ví dụ mở rộng: lấy trung vị để giảm ảnh hưởng của một phiếu lệch nhiều.
public sealed class MedianOfThreeSheets : IDefenseScoreStrategy
{
    public decimal? Combine(IReadOnlyList<DefenseScoreSheet> sheets) =>
        sheets.Count == 3 ? sheets.Select(s => s.Value).Order().ElementAt(1) : null;
}