# UC16 — Đăng nhập và hợp đồng tích hợp UC17

## Khởi động

Chạy trong `backend` với .NET 10 và MySQL 8.0. Làm theo [hướng dẫn cấu hình MySQL](persistence.md). Cấp các biến sau cho tiến trình từ môi trường riêng hoặc kho bí mật, không ghi vào Git.

| Biến | Yêu cầu |
| --- | --- |
| `ConnectionStrings__Thesis` | Kết nối TLS đến schema của ứng dụng |
| `Rounds__DefaultCapacity` | Hạn mức mặc định của khoa, số nguyên không âm |
| `Jwt__SigningKey` | Khóa ngẫu nhiên ít nhất 32 byte, mã hóa Base64, dùng riêng cho mỗi môi trường |

Ví dụ tạo khóa tạm trong phiên PowerShell để phát triển, không in khóa ra màn hình. Tạo khóa mới làm mất hiệu lực các token ký bằng khóa cũ.

```powershell
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
$env:Jwt__SigningKey = [Convert]::ToBase64String($bytes)
[Array]::Clear($bytes, 0, $bytes.Length)
```

Sau khi xác minh đúng database đích, chạy bằng tài khoản migration được cấp quyền phù hợp. Chạy API với quyền truy cập dữ liệu thông thường.

```powershell
dotnet tool restore
dotnet restore
dotnet ef database update --project ThesisManagement.Infrastructure
dotnet run --project ThesisManagement.API --launch-profile https
```

Migration SchoolIdentity không tạo tài khoản mẫu. Cơ sở dữ liệu mới cần được quản trị viên cấp tài khoản qua quy trình riêng. Không có chức năng tự đăng ký. API không tự chạy migration khi khởi động.

## Cấu hình mặc định cần nhóm xác nhận

Báo cáo yêu cầu email trường và khóa tạm theo cấu hình, chưa ấn định giá trị cụ thể. `Authentication:AllowedEmailDomains` hiện cho phép chính xác `hust.edu.vn` và `sis.hust.edu.vn`, không tự chấp nhận tên miền con khác. `Authentication:MaxFailedAttempts` là 5, `Authentication:LockoutMinutes` là 15. Đăng nhập thành công đặt lại bộ đếm. `Jwt:LifetimeMinutes` mặc định 15, cho phép 1–60 phút. Issuer và Audience phải đúng với môi trường triển khai.

## API

| Yêu cầu | Quyền và kết quả |
| --- | --- |
| `POST /api/auth/login` | Nhận JSON có `email` và `password`. Thành công trả `accessToken`, `expiresAt` UTC và `user`. Không lưu phản hồi vào cache. |
| `GET /api/auth/me` | Cần `Authorization: Bearer <accessToken>`. Trả `id`, `fullName`, `email`, `role` của tài khoản hiện tại. |

Thông tin đăng nhập không hợp lệ, tài khoản bị vô hiệu hoặc khóa tạm trả cùng thông báo 401. Token thiếu, sai chữ ký, sai nơi phát hành, sai đối tượng nhận hoặc hết hạn trả 401. Tài khoản hợp lệ không đủ quyền trả 403. Khi token hết hạn, người dùng đăng nhập lại.

Trong môi trường Development, mở `/swagger/index.html`, gọi login và dán riêng giá trị accessToken vào Authorize. OpenAPI JSON nằm tại `/openapi/v1.json`. Không đưa mã phiên vào ảnh minh chứng, log hoặc tệp HTTP mẫu.

## Điểm nối với UC17 của Thuý

1. Dùng chung `ThesisDbContext` và `UserManager<IdentityAccount>` theo cùng scope. Tầng Application của UC17 định nghĩa hợp đồng quản trị, adapter Infrastructure gọi Identity. Không tạo DbContext thứ hai hoặc thêm Identity vào Domain.
2. Tạo đối tượng Domain bằng nghiệp vụ quản trị đã có. Lưu Domain và gọi `CreateAsync(new IdentityAccount(user, email), initialPassword)` trong cùng giao dịch. Chỉ commit sau khi IdentityResult.Succeeded. Khi lỗi, rollback và không dùng lại các entity vừa thất bại. Nếu nhập nhiều dòng, cô lập từng dòng theo UC17.
3. `AspNetUsers.Id` đồng thời là khóa ngoại tới `Users.Id`. Email là tên đăng nhập Identity, khác với mã nghiệp vụ AccountName. Dùng email đã cắt khoảng trắng cho Email và UserName trong cùng lần cập nhật qua UserManager. NormalizedEmail phải duy nhất. Không ghi PasswordHash trực tiếp.
4. Phân quyền từ kiểu Domain qua `AccountRoles.For`. Dùng policy `Admin`, `Lecturer`, `Student` với Authorize. Quyền hướng dẫn, phản biện và hội đồng phải kiểm tra theo từng đồ án ở service tương ứng. Không cấp ba loại tài khoản giảng viên riêng.
5. Khóa hành chính dùng `User.Disable()`, mở lại dùng `Activate()`. LockoutEnd dành cho khóa tạm sau khi sai mật khẩu. Khi khóa hành chính, thay email hoặc cấp lại mật khẩu, phải đổi SecurityStamp qua UserManager trong cùng giao dịch để phiên cũ không có hiệu lực sau khi mở khóa. Kiểm tra kết quả của từng lệnh và ghi nhật ký UC17, không ghi thông tin bí mật. Chức năng quản trị và quy trình cấp lại mật khẩu do UC17 triển khai.
6. JWT chứa `sub` là Guid người dùng, `role`, `jti` và `ver` được dẫn xuất từ SecurityStamp. Mỗi yêu cầu kiểm tra lại trạng thái Domain, khóa tạm, vai trò và phiên bản phiên. `ICurrentUser.User` chỉ được cấp sau khi xác thực thành công.

## Kiểm thử

Đặt `THESIS_TEST_MYSQL` theo [hướng dẫn test cô lập](persistence.md), rồi chạy `dotnet test`. Test HTTP dùng WebApplicationFactory với khóa và mật khẩu sinh trong bộ nhớ. Các route `/test/roles/*` chỉ được nạp vào máy chủ kiểm thử. Khi thiếu máy chủ, kiểm tra số ca bị bỏ qua trước khi kết luận về tích hợp.
