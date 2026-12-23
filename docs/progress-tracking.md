# Theo dõi tiến độ và trao đổi tệp

Phạm vi UC03–UC08 theo [phân công](Phân%20công%20công%20việc.md). Áp dụng migration `20261220095617_ProgressTracking` sau RegistrationJournal trước khi chạy API. Cấu hình tài khoản và JWT theo [UC16](authentication.md). Kiểm thử tự tạo tài khoản, đợt và đồ án trong MySQL tạm.

## API

Dùng HTTPS và Bearer JWT. Đường dẫn dưới đây tính từ /api. Swagger tại /swagger trong môi trường Development. Mã giai đoạn n bằng 1 hoặc 2.

| Phương thức | Đường dẫn | Quyền và dữ liệu |
|---|---|---|
| GET | theses | Đồ án mình thực hiện hoặc hướng dẫn |
| GET | theses/{id} | Sinh viên và GVHD xem phiên bản theo thứ tự tăng dần. Bản cuối danh sách là bản chính thức. Chỉ GVHD thấy nháp |
| POST | theses/{id}/stages/{n}/submissions | Sinh viên gửi multipart gồm summary và file |
| PUT | theses/{id}/stages/{n}/draft | GVHD gửi JSON có content |
| POST | theses/{id}/stages/{n}/publish | GVHD gửi content hoặc {} để công bố bản nháp hiện có |
| GET | theses/{id}/published | Sinh viên xem nhận xét đã công bố và kết quả được phép đọc |
| POST | theses/{id}/final | Sinh viên gửi multipart gồm title và file PDF khi đã có hai nhận xét công bố |
| GET | theses/{id}/submissions/{versionId}/file | Sinh viên hoặc GVHD tải bản tương ứng |
| GET | chats | Danh sách phòng của mình và cờ chỉ đọc |
| GET, POST | chats/{id}/messages | Đọc lịch sử hoặc gửi multipart gồm body và file tùy chọn |
| GET | chats/{id}/messages/{messageId}/file | Chỉ thành viên phòng tải tệp |
| GET | notifications | Thông báo của tài khoản hiện tại |

## Tệp và quyền

Báo cáo chỉ quy định cụ thể PDF cuối tối đa 100 MB. Hệ thống dùng giới hạn của đợt, mặc định 104857600 byte. Với tiến độ và chat, lựa chọn triển khai là PDF đọc được, không mã hóa hoặc TXT UTF-8. Hai ngưỡng mặc định lần lượt là 20 MiB và 10 MiB, cấu hình bằng Uploads__ProgressBytes và Uploads__ChatBytes. Giới hạn thân HTTP multipart là 110 MiB kể cả phần bao. Kiểm tra tên, phần mở rộng, MIME, số byte thực và nội dung. PdfPig mở cấu trúc PDF, kiểm tra trang và dấu kết thúc. Chưa có quét mã độc. Tệp được xử lý trong bộ nhớ nên cần kiểm tra tải trước khi vận hành đông người.

PrivateFiles chia dữ liệu thành khối 1 MiB trong PrivateFileParts, lưu cùng giao dịch với bản nộp hoặc tin. Không dùng tên do người dùng cung cấp làm đường dẫn. Tải qua mã phiên bản hoặc tin nhắn, kiểm tra lại đồ án hoặc phòng, trả tệp đính kèm với nosniff. Dữ liệu cũ chỉ có FileRef cần chuyển nội dung thực sang kho tệp trước khi tải.

## SignalR và Observer

Kết nối /hubs/chat bằng accessTokenFactory qua HTTPS. Với WebSocket hoặc SSE, access_token trên query chỉ được đọc tại đường dẫn hub. Không ghi query vào log proxy. Máy chủ đóng kết nối khi hết hạn JWT, kiểm tra trạng thái tài khoản và phiên mỗi lần truy cập nội dung.

- Join(roomId) và Leave(roomId) quản lý đăng ký nhận tín hiệu. History(roomId), Send(roomId, body) kiểm tra quyền độc lập.
- SendFile(roomId, body, name, mime, parts) nhận luồng các khối byte. Nên dùng 16 KiB mỗi khối trước mã hóa Base64. Tải lại tệp qua HTTP có JWT.
- ProgressRepository lưu thông báo cùng thao tác, commit rồi gọi ProgressPublisher. Các IProgressObserver nhận sự kiện sau commit. LiveNotices phát NotificationsChanged tới người nhận và ChatChanged(roomId) cho nhóm. Client đọc lại API để lấy nội dung. Tín hiệu không chứa nội dung tin nhắn. Nếu mất kết nối, tải lại lịch sử và thông báo. Chưa có hàng đợi gửi lại tín hiệu.

## State và nhắc hạn

ProgressComment chọn đối tượng Draft hoặc Published theo trạng thái lưu trong MySQL. Draft cho sửa và công bố, ghi nhận thiếu bài khi công bố. Published chặn cả hai thao tác. ProgressStage kiểm tra thời hạn riêng cho nộp và nhận xét. Khi công bố hoặc tới đúng hạn nộp, không nhận thêm phiên bản. Thesis kiểm tra hai nhận xét, trạng thái và hạn cuối trước khi chốt tên theo phiên bản mới nhất.

ReminderWorker quét khi khởi động và mỗi 15 phút. ReminderPlanner xét khoảng còn trên 48 tới 72 giờ và trên 0 tới 24 giờ. Nhắc sinh viên chưa nộp, GVHD chưa công bố kể cả đã lưu nháp. ReminderJob khóa dòng đợt, đọc lịch mới và lưu khóa duy nhất theo đồ án, người nhận, loại mốc, hạn UTC và số ngày. Đổi hạn tạo lịch nhắc mới. Kiểm tra hạn ngay tại thao tác ghi nên khóa nộp độc lập với chu kỳ quét. Nếu máy chủ dừng suốt một khoảng nhắc, hệ thống không gửi bù khi khoảng đó đã qua.

## Tích hợp phân hệ của Thuý

- IReviewerRooms.Open nhận Thesis đã tải các phòng và vừa được gán phản biện hợp lệ. Bên phân công gọi trong cùng giao dịch rồi lưu. Chưa có ánh xạ ReviewAssignment của phân hệ phản biện. Mỗi phòng chỉ có sinh viên và một giảng viên.
- IPublishedOutcomes.ReadAsync nhận mã đồ án và sinh viên đã kiểm tra quyền. Thuý cung cấp đánh giá đã công bố và chỉ trả PublishedScores khi quản trị đã công bố. Khi chưa đăng ký dịch vụ, Outcome là null.
- IScoreTasks.OutstandingAsync trả các cặp giảng viên và loại điểm còn thiếu. Khóa chống trùng có mã đồ án, người nhận, loại mốc, thời hạn UTC, số ngày và loại điểm.
- Khi mở lại, ReminderJob tìm cả ScoreEntryReopenedUntil ngoài danh sách mốc gốc. ReminderPlanner dùng ScoreDeadline. Sau RoundEnd chỉ xét điểm, bỏ qua đợt đã lưu trữ. Cấu hình ReminderDays mặc định [3, 1]. Đây là khoảng thời gian tính theo 24 giờ, không theo ngày trên lịch.
- API đợt trả thêm scoreEntryReopenedUntil và archivedAt. Dashboard của giảng viên và quản trị hiển thị thời hạn mới. Lịch gốc giữ nguyên.

## Kiểm thử

Chạy dotnet build backend và dotnet test backend theo [cấu hình MySQL](persistence.md). ProgressApiTests kiểm tra HTTP, SignalRTests dùng client Long Polling, PrivateFileTests kiểm tra đầu vào. ReminderTests và ReminderJobTests kiểm tra cửa sổ nhắc, dời mốc, hai lượt chạy đồng thời và đọc thông báo từ phiên MySQL khác sau commit.
