using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Statistics;

public sealed record StageStatistics(MilestoneType Stage, int Submitted, int NotSubmitted, int LateComments);
public sealed record LecturerStatistics(string Name, int Students, int Capacity);
public sealed record ScoreBand(string Label, int Count);
// Đồ án còn chặn lưu trữ (U2). CanClose: dừng trước khi xếp hội đồng, quản trị kết thúc được.
public sealed record UnsettledThesisDto(Guid ThesisId, string StudentCode, string StudentName, bool CanClose);
public sealed record RoundStatisticsDto(Guid RoundId, string Name, string AcademicYear, DateTimeOffset? ArchivedAt,
    int Students, int Eligible, int Supervised, IReadOnlyList<StageStatistics> Stages, int FinalSubmitted,
    int DefenseEligible, int Refused, int Published, IReadOnlyList<LecturerStatistics> Lecturers, IReadOnlyList<ScoreBand> Scores,
    decimal AverageScore, IReadOnlyList<UnsettledThesisDto> Unsettled);

// Đợt kèm hồ sơ và kết quả theo mã đồ án.
public sealed record RoundData(ThesisRound Round, IReadOnlyDictionary<Guid, Result> Results);

// Bước 2: tổng hợp số liệu của một đợt. U1: đợt chưa có dữ liệu thì mọi chỉ số bằng 0.
public static class RoundStatistics
{
    // Cận dưới của mỗi khoảng điểm, từ thấp đến cao.
    private static readonly (string Label, decimal From)[] Bands =
    [
        ("Dưới 4,0", 0m), ("4,0 - 5,4", 4m), ("5,5 - 6,9", 5.5m), ("7,0 - 8,4", 7m), ("8,5 - 10", 8.5m)
    ];

    public static RoundStatisticsDto Build(RoundData data, IDefenseScoreStrategy strategy, DateTimeOffset now)
    {
        var round = data.Round;
        var theses = round.Theses;
        var scores = theses.Select(t => FinalScore(t, data.Results, strategy)).OfType<decimal>().ToArray();
        return new(round.Id, round.Name, round.AcademicYear, round.ArchivedAt,
            round.Enrollments.Count,
            round.Enrollments.Count(e => e.IsEligible),
            theses.Count,
            new[] { MilestoneType.FirstProgress, MilestoneType.SecondProgress }
                .Select(stage => Stage(stage, theses, now)).ToArray(),
            theses.Count(t => t.OfficialReport is not null),
            theses.Count(t => t.EligibleAt is not null),
            theses.Count(t => t.Status == ThesisStatus.NotEligible),
            theses.Count(t => t.Status == ThesisStatus.Published),
            round.Quotas.OrderBy(q => q.Lecturer.FullName).Select(q => new LecturerStatistics(q.Lecturer.FullName,
                theses.Count(t => t.Supervisor.Id == q.Lecturer.Id), q.Capacity)).ToArray(),
            Bands.Select((band, i) => new ScoreBand(band.Label, scores.Count(s => s >= band.From &&
                (i == Bands.Length - 1 || s < Bands[i + 1].From)))).ToArray(),
            scores.Length == 0 ? 0 : Math.Round(scores.Average(), 2, MidpointRounding.AwayFromZero),
            round.UnsettledTheses.OrderBy(t => t.Student.StudentCode).Select(t => new UnsettledThesisDto(t.Id,
                t.Student.StudentCode, t.Student.FullName, t.Status != ThesisStatus.Scheduled)).ToArray());
    }

    // Đồ án bị từ chối bảo vệ tính 0 điểm; đồ án chưa công bố thì chưa có điểm.
    private static decimal? FinalScore(Thesis thesis, IReadOnlyDictionary<Guid, Result> results,
        IDefenseScoreStrategy strategy) => thesis.Status switch
    {
        ThesisStatus.NotEligible => 0m,
        ThesisStatus.Published => results[thesis.Id].ReadPublished(strategy).Total,
        _ => null
    };

    private static StageStatistics Stage(MilestoneType type, IReadOnlyList<Thesis> theses, DateTimeOffset now)
    {
        var stages = theses.SelectMany(t => t.Progress).Where(p => p.Stage == type).ToArray();
        var submitted = stages.Count(p => p.Official is not null);
        // Nhận xét chưa cập nhật đúng hạn: đã qua hạn nhận xét mà chưa công bố.
        return new(type, submitted, stages.Length - submitted,
            stages.Count(p => p.CommentDeadline.IsPassed(now) && !p.IsPublished));
    }
}