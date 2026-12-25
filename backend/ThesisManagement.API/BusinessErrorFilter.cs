using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ThesisManagement.Application.Rounds;

namespace ThesisManagement.API;

internal sealed class BusinessErrorFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is InvalidOperationException or ArgumentException &&
            context.Exception.Source is not ("ThesisManagement.Domain" or "ThesisManagement.Application"
                or "System.Private.CoreLib"))
            return;
        var (status, title) = context.Exception switch
        {
            ThesisManagement.Application.Progress.UploadException => (400, "Tệp không hợp lệ hoặc vượt dung lượng."),
            UnauthorizedAccessException => (403, "Không có quyền truy cập."),
            KeyNotFoundException => (404, "Không tìm thấy dữ liệu trong phạm vi truy cập."),
            ArgumentException => (400, "Dữ liệu không hợp lệ."),
            ThesisManagement.Application.Statistics.ArchiveException ex => (409, ex.Message),
            ThesisManagement.Application.Catalog.CatalogException ex => (409, ex.Message),
            ThesisManagement.Application.Accounts.AccountException ex => (409, ex.Message),
            RoundConcurrencyException ex => (409, ex.Message),
            ThesisManagement.Application.Defense.ReportChangedException ex => (409, ex.Message),
            InvalidOperationException { Message: "Quota exhausted." } => (409, "Giảng viên đã hết hạn mức."),
            InvalidOperationException { Message: "Registration closed." } => (409, "Ngoài thời gian đăng ký."),
            InvalidOperationException { Message: "Missing or excess credits." } => (409, "Chưa đủ điều kiện tín chỉ."),
            InvalidOperationException { Message: "Already registered." } => (409, "Đã gửi đăng ký hoặc có đồ án."),
            InvalidOperationException { Message: "Reviewer is supervisor." } => (409, "Giảng viên phản biện không được là giảng viên hướng dẫn."),
            InvalidOperationException { Message: "Thesis not eligible." } => (409, "Đồ án chưa đủ điều kiện bảo vệ hoặc đã có giảng viên phản biện."),
            InvalidOperationException { Message: "Review period closed." } => (409, "Đã hết hạn phân công phản biện."),
            InvalidOperationException { Message: "Dossier incomplete." } => (409, "Hồ sơ chưa đủ báo cáo cuối và nhận xét đã công bố của hai đợt."),
            InvalidOperationException { Message: "Review assignment required." } => (409, "Đồ án chưa được phân công phản biện."),
            InvalidOperationException { Message: "Review deadline passed." } => (409, "Đã hết hạn phản biện."),
            InvalidOperationException { Message: "Evaluation incomplete." } => (409, "Cần nhập đủ ưu điểm, hạn chế và câu hỏi trước khi công bố."),
            InvalidOperationException { Message: "Published review." } => (409, "Đánh giá phản biện đã công bố và bị khóa."),
            InvalidOperationException { Message: "Invalid committee roster." } => (409, "Hội đồng cần đủ 3 giảng viên khác nhau: chủ tịch, thư ký, ủy viên."),
            InvalidOperationException { Message: "Supervisor in committee." } => (409, "Giảng viên hướng dẫn của đồ án không được nằm trong hội đồng."),
            InvalidOperationException { Message: "Committee schedule conflict." } => (409, "Giảng viên đã thuộc hội đồng khác cùng khung giờ."),
            InvalidOperationException { Message: "Outside defense period." } => (409, "Khung giờ phải sau hạn phản biện, trước hạn nhập điểm và chưa diễn ra."),
            InvalidOperationException { Message: "Defense started." } => (409, "Buổi bảo vệ đã bắt đầu, không sửa được thành viên."),
            InvalidOperationException { Message: "Published review required." } => (409, "Đồ án chưa có đánh giá phản biện được công bố hoặc đã được xếp hội đồng."),
            InvalidOperationException { Message: "Score entry still open." } => (409, "Hạn nhập điểm chưa qua, không cần mở lại."),
            InvalidOperationException { Message: "No missing scores." } => (409, "Không còn điểm nào thiếu."),
            InvalidOperationException { Message: "Score entry closed." } => (409, "Đã hết hạn nhập điểm hoặc kết quả đã công bố; chỉ quản trị được chỉnh sửa."),
            InvalidOperationException { Message: "Score locked or unauthorized." } => (409, "Chưa đến thời điểm nhập loại điểm này hoặc điểm đã bị khóa."),
            InvalidOperationException { Message: "Publication too early." } => (409, "Chưa hết hạn nhập điểm hoặc buổi bảo vệ chưa kết thúc."),
            InvalidOperationException { Message: "Unpublished result." } => (409, "Kết quả chưa được công bố."),
            InvalidOperationException { Message: "Unknown score." } => (404, "Không tìm thấy điểm cần hiệu chỉnh."),
            InvalidOperationException { Message: "Submission still open." } => (409, "Sinh viên chưa nộp bài và vẫn còn hạn nộp, chỉ công bố được sau hạn nộp."),
            InvalidOperationException { Message: "Final report required." } => (409, "Đồ án chưa nộp báo cáo cuối hoặc đã được xác nhận."),
            InvalidOperationException { Message: "Thesis already defended." } => (409, "Đồ án đã xếp hội đồng, đã công bố hoặc đã kết thúc."),
            InvalidOperationException { Message: "Round archived." } => (409, "Đợt đã được lưu trữ."),
            InvalidOperationException { Message: "Round not finished." } => (409, "Chỉ lưu trữ được đợt đã mở và đã đến mốc công bố kết quả."),
            InvalidOperationException { Message: "Round not open." or "Round is read-only." } => (409, "Đợt chưa mở, đã kết thúc hoặc đã lưu trữ."),
            InvalidOperationException => (409, "Trạng thái hiện tại không cho phép thao tác này."),
            _ => (0, "")
        };
        if (status == 0) return;
        context.Result = new ObjectResult(new ProblemDetails { Status = status, Title = title }) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}
