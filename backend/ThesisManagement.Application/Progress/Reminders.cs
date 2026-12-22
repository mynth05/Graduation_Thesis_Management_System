using ThesisManagement.Domain.Entities;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.Application.Progress;

public sealed class ReminderPlanner(IEnumerable<IScoreTasks> scoreTasks)
{
    public static int? DaysBefore(DateTimeOffset deadline, DateTimeOffset now)
    {
        var remaining = deadline - now;
        if (remaining <= TimeSpan.Zero) return null;
        return (int)Math.Ceiling(remaining.TotalDays) switch { 3 => 3, 1 => 1, _ => null };
    }

    public async Task<IReadOnlyList<Notification>> PlanAsync(Thesis thesis, DateTimeOffset now,
        CancellationToken token)
    {
        var pending = new List<Notification>();
        if (thesis.Round.StatusAt(now) != RoundStatus.Open) return pending;

        void Add(Guid recipient, Milestone milestone, string task, string suffix = "")
        {
            if (DaysBefore(milestone.At, now) is not int days) return;
            var key = $"{thesis.Id:N}:{recipient:N}:{milestone.Type}:{milestone.At.UtcTicks}:{days}{suffix}";
            pending.Add(new Notification(recipient, NotificationType.Reminder,
                $"Nhắc trước {days} ngày – {task}, hạn {milestone.At:O} ({thesis.Id}).", now, key));
        }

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

        var scores = thesis.Round.GetMilestone(MilestoneType.ScoreEntry);
        if (DaysBefore(scores.At, now) is not null && scoreTasks.SingleOrDefault() is { } source)
            foreach (var (lecturerId, type) in await source.OutstandingAsync(thesis.Id, token))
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
