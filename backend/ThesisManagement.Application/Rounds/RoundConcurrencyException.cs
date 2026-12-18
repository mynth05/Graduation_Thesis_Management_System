namespace ThesisManagement.Application.Rounds;

public sealed class RoundConcurrencyException(Guid roundId, Exception innerException)
    : Exception("Đợt đã được cập nhật ở phiên khác. Hãy tải lại trước khi lưu.", innerException)
{
    public Guid RoundId { get; } = roundId;
}
