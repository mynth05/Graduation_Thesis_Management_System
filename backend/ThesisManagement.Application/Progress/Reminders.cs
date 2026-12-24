using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Progress;

public sealed class ReminderSchedule
{
    public static ReminderSchedule Default { get; } = new([3, 1]);
    private readonly HashSet<int> _days;

    public ReminderSchedule(IEnumerable<int> days)
    {
        _days = days.ToHashSet();
        if (_days.Count == 0 || _days.Min() <= 0 || _days.Max() > TimeSpan.MaxValue.Days)
            throw new ArgumentException("ReminderDays must contain positive days.", nameof(days));
    }

    public int Horizon => _days.Max();

    public int? DaysBefore(DateTimeOffset deadline, DateTimeOffset now)
    {
        var remaining = deadline - now;
        if (remaining <= TimeSpan.Zero) return null;
        var days = (int)Math.Ceiling(remaining.TotalDays);
        return _days.Contains(days) ? days : null;
    }
}

public sealed class ReminderPlanner(IEnumerable<IScoreTasks> scoreTasks, ReminderSchedule? schedule = null)
{
    private readonly ReminderSchedule _schedule = schedule ?? ReminderSchedule.Default;
    public int Horizon => _schedule.Horizon;

    public static int? DaysBefore(DateTimeOffset deadline, DateTimeOffset now) => ReminderSchedule.Default.DaysBefore(deadline, now);

    public async Task<IReadOnlyList<Notification>> PlanAsync(Thesis thesis, DateTimeOffset now,
        CancellationToken token)
    {
        var pending = new List<Notification>();
        var round = thesis.Round;
        if (round.ArchivedAt is not null || round.OpenedAt is null || now < round.OpenedAt) return pending;

        void Add(Guid recipient, Milestone milestone, string task, string suffix = "")
        {
            if (_schedule.DaysBefore(milestone.At, now) is not int days) return;
            var key = $"{thesis.Id:N}:{recipient:N}:{milestone.Type}:{milestone.At.UtcTicks}:{days}{suffix}";
            pending.Add(new Notification(recipient, NotificationType.Reminder,
                $"Nhắc trước {days} ngày – {task}, hạn {milestone.At:O} ({thesis.Id}).", now, key));
        }

        if (round.StatusAt(now) == RoundStatus.Open)
        {
            foreach (var stage in thesis.Progress)
            {
                if (stage.IsPublished) continue;
                var number = stage.Stage == MilestoneType.FirstProgress ? 1 : 2;
                if (stage.Official is null && thesis.Student.Status == AccountStatus.Active)
                    Add(thesis.Student.Id, stage.SubmissionDeadline, $"nộp tiến độ lần {number}");
                if (thesis.Supervisor.Status == AccountStatus.Active)
                    Add(thesis.Supervisor.Id, stage.CommentDeadline, $"công bố nhận xét lần {number}");
            }

            if (thesis.OfficialReport is null && thesis.Student.Status == AccountStatus.Active)
                Add(thesis.Student.Id, thesis.Round.GetMilestone(MilestoneType.FinalReport), "nộp báo cáo cuối");
        }

        // Sau ngày kết thúc, chỉ hạn nhập điểm được mở lại còn hiệu lực.
        var scores = new Milestone(MilestoneType.ScoreEntry, round.ScoreDeadline);
        if (_schedule.DaysBefore(scores.At, now) is not null && scoreTasks.SingleOrDefault() is { } source)
            foreach (var (lecturerId, type) in (await source.OutstandingAsync(thesis.Id, token)).Distinct())
                Add(lecturerId, scores, type switch
                {
                    ScoreType.Supervisor => "nhập điểm hướng dẫn",
                    ScoreType.Reviewer => "nhập điểm phản biện",
                    _ => "nhập điểm bảo vệ"
                }, $":{type}");
        return pending;
    }
}

public interface IReminderJob
{
    Task<int> RunAsync(CancellationToken token);
}
