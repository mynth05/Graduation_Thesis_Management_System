namespace ThesisManagement.Domain.Entities;

// Factory Method (UC14 bước 1): mỗi vai trò chấm là một creator. Creator kiểm tra giảng viên có giữ vai trò
// trên đồ án rồi tạo đúng loại điểm. Thêm vai trò chấm mới chỉ cần thêm một lớp con.
public abstract class GradingRole
{
    public abstract ScoreType Type { get; }

    // Giảng viên có giữ vai trò này trên đồ án không (thời điểm được Result.Record kiểm tra).
    public abstract bool Holds(Thesis thesis, Lecturer lecturer);

    // Factory method: lớp con quyết định tạo loại Score nào.
    protected abstract Score CreateScore(Lecturer examiner, decimal value, string? comment);

    public Score Issue(Thesis thesis, Lecturer examiner, decimal value, string? comment)
    {
        ArgumentNullException.ThrowIfNull(thesis);
        ArgumentNullException.ThrowIfNull(examiner);
        if (!Holds(thesis, examiner)) throw new InvalidOperationException("Not a grader.");
        return CreateScore(examiner, value, comment);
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
    public override bool Holds(Thesis thesis, Lecturer lecturer) => thesis.Supervisor.Id == lecturer.Id;
    protected override Score CreateScore(Lecturer examiner, decimal value, string? comment) =>
        new SupervisorScore(examiner, value);
}

public sealed class ReviewerGrading : GradingRole
{
    public override ScoreType Type => ScoreType.Reviewer;
    public override bool Holds(Thesis thesis, Lecturer lecturer) => thesis.Review?.Reviewer.Id == lecturer.Id;
    protected override Score CreateScore(Lecturer examiner, decimal value, string? comment) =>
        new ReviewerScore(examiner, value);
}

public sealed class DefenseGrading : GradingRole
{
    public override ScoreType Type => ScoreType.Defense;
    public override bool Holds(Thesis thesis, Lecturer lecturer) => thesis.Committee?.Contains(lecturer) == true;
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