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
            RoundConcurrencyException ex => (409, ex.Message),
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
            InvalidOperationException => (409, "Trạng thái hiện tại không cho phép thao tác này."),
            _ => (0, "")
        };
        if (status == 0) return;
        context.Result = new ObjectResult(new ProblemDetails { Status = status, Title = title }) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}
