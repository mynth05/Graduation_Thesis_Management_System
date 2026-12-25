# Giao diện và kiểm tra phần Hiếu

## Tổ chức mã nguồn

Chạy npm ci --prefix frontend --ignore-scripts và node frontend/assets.mjs trước khi build hoặc publish API. Script chép Bootstrap 5, Bootstrap Icons, SignalR và Be Vietnam Pro từ thư viện cài theo package-lock vào frontend/public/vendor. Thư mục sinh tự động được Git bỏ qua. API chép frontend/public vào wwwroot trong thư mục chạy. Sau khi sửa giao diện, build lại để cập nhật bản sao. Trang HTML và API cùng origin.

- app.js quản lý phiên, header, sidebar, dashboard, thông báo và định tuyến theo hash. Mỗi mục routes có nhãn tiếng Việt, tên icon Bootstrap, hàm dựng trang bất đồng bộ và tùy chọn danh sách vai trò.
- ui.js cung cấp api, bind, notify, field, select, box, line, pill, empty, downloads và esc. Trang mới trả về html cùng hàm mount tùy chọn. Dùng esc với văn bản do API hoặc người dùng cung cấp. Kiểm tra quyền tại API kể cả khi đã ẩn menu.
- style.css định nghĩa màu, font chữ, khoảng cách và bố cục. Sidebar thu gọn ở 900 px. Kiểm thử dùng chiều rộng 1360 và 390 px.
- JWT nằm trong sessionStorage của tab. Đăng xuất xóa phiên trình duyệt và đóng hub. Token đã sao chép vẫn có hiệu lực đến lúc hết hạn hoặc phiên Identity bị thu hồi. Không đưa khóa ký JWT hoặc mật khẩu demo vào mã giao diện.

## Đối chiếu chức năng

| UC | Thành phần và cách kiểm tra |
|---|---|
| UC01, UC02 | registration.js hiển thị điều kiện, giảng viên còn chỗ, lịch sử, duyệt hoặc từ chối có lý do. Duyệt xong mở trang tiến độ và chat |
| UC03 | chat.js dùng WebSocket với SignalR, xác thực JWT và Join theo mã phòng, truyền tệp theo khối 16 KiB. Đọc lại tin sau sự kiện ChatChanged. Nếu không mở được WebSocket, giao diện báo chế độ HTTP và cần tải lại để xem tin mới |
| UC04, UC05 | progress.js hiển thị hai lần đánh giá, phiên bản, tóm tắt, tải tệp, nháp và công bố. Khi không nộp vẫn có thể công bố nhận xét, nhưng chỉ sau hạn nộp |
| UC06 | Dashboard hiển thị mốc sắp tới và thông báo chưa đọc, menu thông báo có PUT /api/notifications/{id}/read. ReminderWorker xử lý lịch. API kiểm tra hạn ngay lúc lưu |
| UC07 | Trang nhận xét và kết quả chỉ hiển thị dữ liệu công bố được trả về. PublishedOutcomes cung cấp đánh giá phản biện và điểm qua IPublishedOutcomes |
| UC08 | Tên đề tài và PDF cuối khi đã có hai nhận xét công bố. Bản mới nhất là chính thức |
| UC16 | Đăng nhập, kiểm tra /auth/me, đăng xuất, dashboard và điều hướng theo vai trò |
| UC19, UC21 | rounds.js tạo đợt, đổi mốc, mở đợt, hạn mức, nhập CSV StudentCode,RemainingCredits và sửa từng hồ sơ. Sinh viên xem điều kiện trong trang đăng ký |

Phần quản trị của Hiếu giới hạn ở đợt và tín chỉ. Thuý có thể thêm module qua routes và dùng lại ui.js. Việc đọc điểm, xác định danh sách thiếu điểm và tạo phòng khi phân công phản biện vẫn cần các hợp đồng trong [tài liệu tiến độ](progress-tracking.md). Dữ liệu thử nghiệm chỉ do API và MySQL cung cấp.

## Đối chiếu checklist OOP

- Tiêu chí 1–4 và 8 có đường đi từ giao diện, controller, dịch vụ Application, đối tượng Domain đến repository Infrastructure. Domain kiểm tra hạn, hạn mức và khóa nhận xét. API kiểm tra JWT. Dịch vụ xác minh chủ đồ án và thành viên.
- Tiêu chí 5–7 cần đối chiếu UML chung sau tích hợp. Hai sơ đồ bên dưới mô tả thứ tự gọi thật của phần Hiếu.
- Tiêu chí 9–12 có State của SupervisionRequest và ProgressComment. Đối tượng Draft xử lý sửa và công bố, Published từ chối cả hai thao tác. ProgressPublisher gọi IProgressObserver sau commit. LiveNotices gửi tín hiệu, Probe trong ReminderJobTests đọc lại từ phiên độc lập. Minh chứng mở rộng tại buổi bảo vệ và các mẫu của Thuý vẫn cần bổ sung.
- Tiêu chí 13–16 có lớp trừu tượng User, Score, kế thừa FinalReport, collection chỉ đọc, các interface giữa hai phân hệ. Đăng ký observer mới qua DI để mở rộng nhận sự kiện.
- Tiêu chí 17–20 cần đánh giá ở cấp nhóm. Đã có dữ liệu demo, kiểm thử và lịch sử Git. Chưa xác nhận bản đóng gói một tệp chạy được trên máy khác, điểm cá nhân hay mức hoàn thành của thành viên còn lại.

### Duyệt hướng dẫn

```mermaid
sequenceDiagram
    actor GV as Giảng viên
    GV->>SupervisionController: Approve
    SupervisionController->>SupervisionService: ApproveAsync
    SupervisionService->>SupervisionRepository: ChangeAsync
    SupervisionRepository->>MySQL: Khóa dòng đợt và đọc lại đăng ký
    SupervisionRepository->>SupervisionService: Gọi hàm quyết định
    SupervisionService->>SupervisionRequest: Approve
    SupervisionRequest->>PendingState: Approve
    PendingState->>StudentRound: Assign, giữ suất và tạo đồ án cùng phòng
    SupervisionService->>RegistrationPublisher: Publish
    RegistrationPublisher->>SupervisionRepository: Observer thêm nhật ký và thông báo
    SupervisionRepository->>MySQL: SaveChangesAsync và CommitAsync
```

### Trao đổi tệp

```mermaid
sequenceDiagram
    actor SV as Sinh viên
    SV->>ChatHub: Join và SendFile
    ChatHub->>ChatService: CheckAsync và SendAsync
    ChatService->>PrivateFiles: StageAsync
    ChatService->>ProgressRepository: ChangeAsync
    ProgressRepository->>ChatService: Gọi hàm cập nhật
    ChatService->>ChatBox: Kiểm tra thành viên và Send
    ProgressRepository->>MySQL: Lưu tệp, tin, thông báo và commit
    ProgressRepository->>ProgressPublisher: PublishAsync
    ProgressPublisher->>LiveNotices: AfterCommitAsync
    LiveNotices-->>SV: ChatChanged
    SV->>ChatController: History
```
