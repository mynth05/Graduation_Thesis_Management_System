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
            ThesisManagement.Application.Defense.ReportChangedException ex => (409, ex.Message),
            InvalidOperationException { Message: "Quota exhausted." } => (409, "Giảng viên đã hết hạn mức."),
            InvalidOperationException { Message: "Registration closed." } => (409, "Ngoài thời gian đăng ký."),
            InvalidOperationException { Message: "Missing or excess credits." } => (409, "Chưa đủ điều kiện tín chỉ."),
            InvalidOperationException { Message: "Already registered." } => (409, "Đã gửi đăng ký hoặc có đồ án."),
            InvalidOperationException { Message: "Final report required." } => (409, "Đồ án chưa nộp báo cáo cuối hoặc đã được xác nhận."),
            InvalidOperationException => (409, "Trạng thái hiện tại không cho phép thao tác này."),
            _ => (0, "")
        };
        if (status == 0) return;
        context.Result = new ObjectResult(new ProblemDetails { Status = status, Title = title }) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}
