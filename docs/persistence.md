# Lưu dữ liệu UC19 và UC21 trên MySQL

> Ghi chép trong quá trình phát triển, giữ lại để tham khảo. Hiện trạng cuối cùng xem ở [README](../README.md) và báo cáo.

Dùng chung `ThesisDbContext` trong Infrastructure. Nhánh này dùng [MySql.EntityFrameworkCore 10.0.12](https://www.nuget.org/packages/MySql.EntityFrameworkCore/10.0.12), EF Core 10.0.16 và dotnet-ef 10.0.16 trên .NET 10. Đã kiểm thử với MySQL Server 8.0.45. Không cần Docker.

## Cấu hình và migration

Tại thư mục backend, dùng PowerShell và .NET SDK 10. Cấp chuỗi kết nối qua biến môi trường theo phiên hoặc kho bí mật của môi trường triển khai. Không đưa chuỗi thật vào mã nguồn, lệnh Git, appsettings hay tài liệu. Dùng tài khoản migration riêng với quyền DDL trên đúng schema. Tài khoản chạy API chỉ cần các quyền dữ liệu cần thiết. Không dùng tài khoản quản trị máy chủ cho API.

- `ConnectionStrings__Thesis` chứa Server, Port, Database, User ID, Password và SslMode. Kết nối từ xa phải có VerifyFull, tên máy khớp chứng chỉ và CA tin cậy. Loopback cho phép Required với máy thử nghiệm. Không bật ghi log dữ liệu nhạy cảm.
- `Rounds__DefaultCapacity` là hạn mức không âm do khoa cấu hình. `Rounds__CreditLimit` mặc định 8, `Rounds__MaxPdfBytes` mặc định 104857600.
- Từ UC16, API cần cả kết nối MySQL, hạn mức mặc định và khóa ký JWT khi khởi động. Xem [cấu hình đăng nhập và hợp đồng UC17](authentication.md). RequestUser lấy người dùng đã kiểm tra từ phiên JWT.
- DesignTimeFactory đọc biến môi trường trực tiếp. Chỉ chạy update khi đã kiểm tra đúng máy chủ và database. API không tự tạo, xóa hay migration khi khởi động.

```powershell
dotnet tool restore
dotnet restore
dotnet build
dotnet ef migrations list --project ThesisManagement.Infrastructure --no-connect
dotnet ef migrations has-pending-model-changes --project ThesisManagement.Infrastructure
dotnet ef database update --project ThesisManagement.Infrastructure
```

## Phạm vi dữ liệu

- SchoolIdentity tạo các bảng ASP.NET Core Identity dùng chung ThesisDbContext. `db.DomainUsers` truy xuất các tài khoản nghiệp vụ trong Users. `db.Users` là tập IdentityAccount trong AspNetUsers.

- InitialRounds tạo bảng tài khoản TPH và bộ môn dùng chung, Roster, Rounds, Milestones, Enrollments, Quotas và RoundChanges. Roster gắn tài khoản được quản trị viên phụ trách với năm học. Cần nạp danh sách theo phạm vi quản trị trước khi tạo đợt. Không có mật khẩu, tài khoản mẫu hoặc seed cố định trong migration.
- SupervisionAndProgress lưu yêu cầu, đồ án, kỳ tiến độ, nhận xét, hai loại báo cáo theo TPH, tệp FileRef theo chủ sở hữu, phòng chat, tin nhắn và thông báo. Một hàng ChatBoxes được định danh duy nhất theo đồ án và giảng viên. Hai thuộc tính Chat và ReviewerChat đọc từ bộ sưu tập riêng. Mỗi phiên bản nộp giữ một bản sao FileRef. Thời gian ghi UTC ở độ chính xác micro giây.
- Thuý bổ sung mapping ReviewAssignment, Committee, Result, Score, ScoreWeights và nhật ký điểm trong cùng DbContext, phối hợp migration trước khi tích hợp. Hiện các quan hệ Review, Committee và Result bị loại khỏi mapping. Không dùng context hiện tại để lưu hoặc khôi phục dữ liệu chấm điểm. Khi ánh xạ Result cần thay cách khởi tạo Result trong constructor riêng của Thesis để không tạo sai đối tượng khi nạp từ DB.
- UC19 và UC21 dùng ThesisRoundRepository tải mốc, hồ sơ, sinh viên, hạn mức, giảng viên và bộ môn trong giao dịch đọc RepeatableRead. Truy vấn này không nạp lịch sử yêu cầu, chat, đồ án và tệp. Các luồng UC01–08 phải nạp đủ quan hệ cần dùng trước khi gọi phương thức Domain, đặc biệt để kiểm tra yêu cầu chờ trên mọi đợt.

## Giao dịch và xung đột

Mỗi yêu cầu dùng một scope, một DbContext. SaveAsync ghi đợt và RoundChange vào cùng transaction. Mỗi lần lưu qua repository tăng Revision kể cả khi chỉ đổi bản ghi con. EF đối chiếu phiên bản trong lệnh cập nhật. Nếu phiên khác đã ghi, transaction bị hủy và ứng dụng nhận RoundConcurrencyException. Tải lại bằng scope mới và yêu cầu kiểm tra lại dữ liệu, không tự động ghi đè. Mọi đường ghi đồng thời lên đợt phải dùng cùng quy ước phiên bản. Hạn chế ghi trực tiếp bằng SaveChanges ngoài repository.

Database chặn trùng hồ sơ hoặc hạn mức theo đợt, trùng tài khoản, mã sinh viên, mốc, phiên bản báo cáo và dữ liệu tín chỉ âm hoặc số đã nhận vượt hạn mức. Quy tắc liên quan nhiều bản ghi như lịch mốc tăng dần vẫn thuộc Domain.

## Kiểm thử

Từ backend chạy `dotnet test`. Nếu chưa có `THESIS_TEST_MYSQL`, xUnit bỏ qua các ca cần MySQL. Các kiểm thử cấu hình và UnitTests vẫn chạy. Để chạy đầy đủ, cấp biến này qua môi trường thử nghiệm riêng với TLS và tài khoản được phép tạo, sửa, xóa schema thử nghiệm. Không chỉ định Database, không trỏ đến máy chủ dùng cho dữ liệu thật. Không dùng chung chuỗi với API.

Mỗi ca tạo một schema ngẫu nhiên có tiền tố gtms_test_, áp dụng migration và chỉ xóa schema do chính ca đó tạo khi kết thúc. Kiểm tra kết quả Passed và Skipped để phân biệt chạy đầy đủ với chạy không có máy chủ. Chạy riêng các ca tích hợp bằng `dotnet test ThesisManagement.IntegrationTests`.
