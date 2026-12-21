namespace ThesisManagement.Domain.Entities;

public enum AccessScope { Review, Committee }

// Quyền xem chỉ đọc hồ sơ đồ án: cấp cho giảng viên phản biện (UC11) hoặc thành viên hội đồng (UC22).
public sealed class AccessGrant : Entity
{
    private AccessGrant() { }

    private AccessGrant(Guid granteeId, Guid thesisId, AccessScope scope, DateTimeOffset grantedAt)
    {
        GranteeId = granteeId;
        ThesisId = thesisId;
        Scope = scope;
        GrantedAt = grantedAt;
    }

    public Guid GranteeId { get; private set; }
    public Guid ThesisId { get; private set; }
    public AccessScope Scope { get; private set; }
    public DateTimeOffset GrantedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public bool IsActive => RevokedAt is null;

    // UC11: chỉ cấp khi đồ án đã có phân công phản biện và đủ hồ sơ (báo cáo cuối, 2 nhận xét đã công bố).
    public static AccessGrant ForReviewer(Thesis thesis, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(thesis);
        var assignment = thesis.Review;
        Ensure(assignment is not null && thesis.Status == ThesisStatus.UnderReview && now >= assignment.AssignedAt,
            "Review assignment required.");
        Ensure(thesis.OfficialReport is not null && thesis.Progress.Count == 2 &&
            thesis.Progress.All(p => p.IsPublished), "Dossier incomplete.");
        return new AccessGrant(assignment!.Reviewer.Id, thesis.Id, AccessScope.Review, now);
    }
    
    // UC22 (include trong UC13): thành viên hội đồng xem hồ sơ và đánh giá phản biện đã công bố của đồ án được xếp.
    public static AccessGrant ForCommittee(Thesis thesis, Lecturer member, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(thesis);
        ArgumentNullException.ThrowIfNull(member);
        Ensure(thesis.Status == ThesisStatus.Scheduled && thesis.Committee is { } committee &&
            committee.Contains(member), "Committee assignment required.");
        Ensure(thesis.Review?.Evaluation?.IsPublished == true, "Published review required.");
        return new AccessGrant(member.Id, thesis.Id, AccessScope.Committee, now);
    }

    public void Revoke(DateTimeOffset now)
    {
        Ensure(IsActive, "Access already revoked.");
        Ensure(now >= GrantedAt, "Backdated revoke.");
        RevokedAt = now;
    }
}