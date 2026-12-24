# Đăng ký và duyệt hướng dẫn

Áp dụng migration `20261220085504_RegistrationJournal` sau `SchoolIdentity`. Cấu hình theo [UC16](authentication.md) và [quản lý đợt](thesis-rounds.md). Chỉ dùng dữ liệu mẫu trong cơ sở dữ liệu kiểm thử. Khi triển khai cần tài khoản và danh sách `RosterEntry` theo quản trị, năm học và người dùng. API không tự cấp tài khoản.

## Hợp đồng HTTP

Đăng nhập qua `POST /api/auth/login`, nhập JWT vào Authorize trong Swagger ở môi trường Development. Lấy mã đợt qua `GET /api/rounds`. Quản trị xem các đợt, sinh viên và giảng viên chỉ thấy đợt có hồ sơ hoặc hạn mức tương ứng. Tạo đợt bằng `POST /api/rounds` với name, academicYear và milestones theo thứ tự trong [lịch đợt](thesis-rounds.md). Mỗi mốc có type dạng số theo MilestoneType và at dạng ISO 8601 có múi giờ.

Các đường dẫn dưới đây nối vào `/api/rounds/{roundId}`.

| Quyền | Phương thức và đường dẫn | Dữ liệu |
|---|---|---|
| Thành viên hoặc quản trị | GET | Lịch và hạn mức |
| Quản trị | PUT /milestones | type, at |
| Quản trị | PUT /quotas/{lecturerId} | capacity |
| Quản trị | POST /credits | multipart/form-data, trường file CSV có tiêu đề StudentCode,RemainingCredits |
| Quản trị | PUT /credits/{studentId} | remainingCredits |
| Quản trị | GET /eligibility | Danh sách gồm cả hồ sơ thiếu tín chỉ |
| Quản trị | POST /open | Mở đợt |
| Sinh viên | GET /eligibility/me | Điều kiện của chính mình |
| Sinh viên | GET /supervision/lecturers | Giảng viên hoạt động còn chỗ khi được phép đăng ký |
| Sinh viên | POST /supervision/requests | lecturerId, message |
| Sinh viên | GET /supervision/mine | Lịch sử cá nhân, mã đồ án khi được duyệt |
| Giảng viên | GET /supervision/pending | Yêu cầu gửi tới mình |
| Giảng viên | POST /supervision/requests/{requestId}/approve | Duyệt |
| Giảng viên | POST /supervision/requests/{requestId}/reject | reason bắt buộc |

`GET /api/supervision/notifications` trả thông báo đăng ký của người đang đăng nhập. API trả 400 cho dữ liệu sai, 401 khi chưa xác thực, 403 khi thiếu quyền, 404 khi yêu cầu ngoài phạm vi giảng viên và 409 khi trạng thái không cho phép. Khi gặp xung đột cần tải lại dữ liệu.

## Trạng thái, sự kiện và giao dịch

- State dùng SupervisionRequest làm ngữ cảnh. PendingState kiểm tra điều kiện, duyệt hoặc từ chối. ClosedState chặn mọi quyết định tiếp theo. Status lưu trong MySQL xác định lại đối tượng trạng thái sau khi tải.
- Observer dùng RegistrationPublisher gọi từng IRegistrationObserver đồng bộ. RegistrationAlerts tạo thông báo, RegistrationAudit ghi sự kiện. Cả hai dùng cùng SupervisionRepository theo phạm vi HTTP. Chưa phát thông báo qua SignalR.
- ChangeAsync khóa dòng Rounds trước khi đọc lại hồ sơ, hạn mức và đăng ký. Mỗi lệnh dùng một phiên DbContext của yêu cầu HTTP. Revision bảo vệ trước thay đổi quản trị đồng thời. Khóa ở cấp đợt có thể gây chờ khi nhiều người đăng ký. Đồ án, hai mốc tiến độ, phòng chat, thông báo và nhật ký được lưu trong một giao dịch.
- Theo UC01, thời gian gửi nằm từ mốc bắt đầu đến trước mốc kết thúc đăng ký. UC02 xử lý yêu cầu còn chờ khi đợt còn mở. Quyền dựa vào JWT và quan hệ trong đợt. Không nhận mã người thao tác từ nội dung gửi lên.

## Kiểm tra

Chạy `dotnet test backend` với máy chủ MySQL kiểm thử riêng theo [hướng dẫn lưu trữ](persistence.md). RegistrationWorkflowTests kiểm tra chuyển trạng thái và hai observer. SupervisionConcurrencyTests kiểm tra tranh suất và rollback. SupervisionApiTests dùng máy chủ API kiểm thử của AuthenticationApiTests, tự tạo tài khoản, danh sách khoa và CSV, kiểm tra quyền, đăng ký lại và hợp đồng OpenAPI.
