using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Application.PeerReview;

public sealed record EvaluationInput(string? Strengths, string? Weaknesses, string? Questions);

public sealed record EvaluationDto(Guid ThesisId, string? Strengths, string? Weaknesses, string? Questions,
    DateTimeOffset? SavedAt, DateTimeOffset? PublishedAt, DateTimeOffset Deadline);

public interface IReviewEvaluationRepository
{
    // Đồ án giảng viên đang có quyền phản biện còn hiệu lực (UC11); null nếu không có quyền.
    Task<Thesis?> ReadAsync(Guid thesisId, Guid reviewerId, CancellationToken token);

    // Quản trị phụ trách sinh viên của đồ án trong năm học của đợt.
    Task<IReadOnlyList<Guid>> AdminsAsync(Guid thesisId, CancellationToken token);

    // Khóa đợt như UC08, UC09; nạp lại đồ án, áp dụng thay đổi rồi lưu đánh giá, thông báo và nhật ký
    // trong cùng giao dịch. Ném KeyNotFoundException nếu không có quyền phản biện còn hiệu lực.
    Task<EvaluationDto> ChangeAsync(Guid thesisId, Guid reviewerId, Func<Thesis, EvaluationDto> change,
        CancellationToken token);
}

// UC12: giảng viên phản biện cập nhật và công bố đánh giá.
public sealed class ReviewEvaluationService(IReviewEvaluationRepository repository, ICurrentUser current,
    TimeProvider clock, ReviewEvaluationPublisher publisher)
{
    private Lecturer Reviewer() =>
        RoundAccess.ActiveUser(current) as Lecturer ?? throw new UnauthorizedAccessException();

    // Giảng viên phản biện xem lại đánh giá của mình (cả bản nháp).
    public async Task<EvaluationDto> GetAsync(Guid thesisId, CancellationToken token)
    {
        var reviewer = Reviewer();
        var thesis = await repository.ReadAsync(thesisId, reviewer.Id, token) ?? throw new KeyNotFoundException();
        Assigned(thesis, reviewer);
        return Describe(thesis);
    }

    // M2: lưu nháp, chưa hiển thị cho sinh viên.
    public Task<EvaluationDto> SaveDraftAsync(Guid thesisId, EvaluationInput input, CancellationToken token) =>
        ChangeAsync(thesisId, false,
            (review, now) => review.Evaluate(input.Strengths, input.Weaknesses, input.Questions, now), token);

    // Bước 4–6: lưu nội dung, công bố, khóa và thông báo. M1: thiếu phần nào thì không công bố, không lưu.
    public Task<EvaluationDto> PublishAsync(Guid thesisId, EvaluationInput input, CancellationToken token) =>
        ChangeAsync(thesisId, true, (review, now) =>
        {
            review.Evaluate(input.Strengths, input.Weaknesses, input.Questions, now);
            review.Publish(now);
        }, token);

    private async Task<EvaluationDto> ChangeAsync(Guid thesisId, bool publish,
        Action<ReviewAssignment, DateTimeOffset> apply, CancellationToken token)
    {
        var reviewer = Reviewer();
        IReadOnlyList<Guid> admins = publish ? await repository.AdminsAsync(thesisId, token) : [];
        return await repository.ChangeAsync(thesisId, reviewer.Id, thesis =>
        {
            var review = Assigned(thesis, reviewer);
            var now = clock.GetUtcNow();
            apply(review, now);
            publisher.Publish(new ReviewEvaluationEvent(thesis.Id, reviewer.Id, thesis.Student.Id, admins,
                publish, now));
            return Describe(thesis);
        }, token);
    }

    // Tiền điều kiện (1): chỉ đúng giảng viên đang được phân công.
    private static ReviewAssignment Assigned(Thesis thesis, Lecturer reviewer) =>
        thesis.Review is { } review && review.Reviewer.Id == reviewer.Id ? review : throw new KeyNotFoundException();

    private static EvaluationDto Describe(Thesis thesis)
    {
        var review = thesis.Review!;
        var evaluation = review.Evaluation;
        return new(thesis.Id, evaluation?.Strengths, evaluation?.Weaknesses, evaluation?.Questions,
            review.EvaluatedAt, evaluation?.PublishedAt, review.Deadline);
    }
}