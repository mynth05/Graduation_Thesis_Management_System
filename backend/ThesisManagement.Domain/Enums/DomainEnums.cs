namespace ThesisManagement.Domain.Enums;

public enum AccountRole { Student, Lecturer, Admin }
public enum AccountStatus { Active, Disabled }
public enum RoundStatus { Draft, Open, Ended }
public enum EligibilityStatus { MissingCredits, Eligible, ExcessCredits }
public enum RequestStatus { Pending, Approved, Rejected }
public enum ThesisStatus { InProgress, FinalSubmitted, Eligible, UnderReview, Scheduled, Published, NotEligible }
public enum CommentStatus { Draft, Published }
public enum MilestoneType
{
    RegistrationStart, RegistrationEnd,
    FirstProgress, FirstComment,
    SecondProgress, SecondComment,
    FinalReport, PeerReview, Defense, ScoreEntry, Publication, RoundEnd
}
public enum CommitteeRole { Chair, Secretary, Member }
public enum NotificationType { Registration, Progress, Review, Defense, Result, Chat, Reminder }
public enum ScoreType { Supervisor, Reviewer, Defense }
