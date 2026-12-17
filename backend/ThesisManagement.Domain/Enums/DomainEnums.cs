namespace ThesisManagement.Domain.Enums;

public enum AccountStatus { Active, Disabled }
public enum RequestStatus { Pending, Approved, Rejected }
public enum ThesisStatus { InProgress, FinalSubmitted, Eligible, UnderReview, Scheduled, Published }
public enum CommentStatus { Draft, Published }
public enum MilestoneType { RegistrationStart, RegistrationEnd, FirstProgress, SecondProgress, FinalReport, RoundEnd }
public enum CommitteeRole { Chair, Secretary, Member }
public enum NotificationType { Registration, Progress, Review, Defense, Result }
public enum ScoreType { Supervisor, Reviewer, Defense }
