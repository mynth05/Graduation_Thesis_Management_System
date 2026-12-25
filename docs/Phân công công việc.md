# Phân công công việc

> Ghi chép trong quá trình phát triển, giữ lại để tham khảo. Hiện trạng cuối cùng xem ở [README](../README.md) và báo cáo.

Hệ thống quản lý đồ án/khóa luận tốt nghiệp và tiến độ hướng dẫn sinh viên

Cập nhật ngày 17/12/2026 — kế hoạch 7 ngày của nhóm

## 1. Hiện trạng mã nguồn và trách nhiệm

Nguyễn Đăng Hiếu phụ trách nền tảng dùng chung, đăng ký và hướng dẫn. Phạm Thị Minh Thuý phụ trách phản biện, bảo vệ, kết quả và quản trị. Mỗi người làm xuyên suốt từ nghiệp vụ C# đến API, giao diện, kiểm thử và báo cáo.

| Hạng mục | Hiện trạng theo ZIP ngày 17/12 | Xử lý |
| --- | --- | --- |
| Solution | 6 project .NET 10; tham chiếu các tầng đã thiết lập. | Hiếu giữ nền tảng hiện có. |
| Domain | Các thực thể, enum, value object và quy tắc của cả hai phân hệ đã có bản đầu. | Giữ nguyên đóng góp hiện có của Hiếu; Thuý sửa và mở rộng phần mình từ nền tảng chung. |
| Kiểm thử | 55 Fact trong DomainTests.cs và 6 Fact trong RoundAndAccountTests.cs; 1 Fact IntegrationTests rỗng. | 61 test nghiệp vụ đã có trong code, chưa chạy lại độc lập. Thuý viết test mới thực chất cho phần mình. |
| Backend | Application và Infrastructure còn Class1.cs; API còn WeatherForecast mẫu. Chưa có EF Core/MySQL, Identity/JWT thực tế. | Hai người lập trình song song sau khi chốt hợp đồng dùng chung. |
| Frontend | Thư mục frontend trống. | Mỗi người xây dựng giao diện cho các UC của mình. |
| Design Pattern | Có kế thừa/đa hình nhưng chưa cài hoàn chỉnh State, Observer, Strategy, Factory Method. | Hiếu: State, Observer. Thuý: Strategy, Factory Method. |

Công nghệ: C#/.NET 10, ASP.NET Core Web API, Clean Architecture, MySQL, EF Core tương thích provider, Identity/JWT, SignalR, HTML/CSS/JS, Bootstrap, Swagger/OpenAPI, xUnit. Không Docker.

Nguồn: ZIP Graduation_Thesis_Management_System_20261217_162543.zip, báo cáo BTL OOP và checklist 20 tiêu chí. Chưa xác nhận công việc Thuý đã làm ngoài bản ZIP.

## 2. Phân chia 22 Use Case

| UC | Hiếu — 11 chức năng | UC | Thuý — 11 chức năng |
| --- | --- | --- | --- |
| 01 | Đăng ký giảng viên hướng dẫn | 09 | Xác nhận điều kiện bảo vệ |
| 02 | Duyệt đăng ký hướng dẫn | 10 | Phân công giảng viên phản biện |
| 03 | Trao đổi qua box chat | 11 | Chuyển nhận xét cho phản biện |
| 04 | Nộp báo cáo từng đợt | 12 | Cập nhật đánh giá phản biện |
| 05 | Nhận xét từng đợt | 13 | Lập hội đồng bảo vệ |
| 06 | Nhắc hạn và khóa nộp | 14 | Nhập điểm |
| 07 | Xem nhận xét và kết quả | 15 | Tổng hợp và công bố kết quả |
| 08 | Nộp báo cáo cuối | 17 | Quản lý tài khoản và phân quyền |
| 16 | Đăng nhập | 18 | Quản lý danh mục |
| 19 | Quản lý đợt đồ án | 20 | Thống kê và lưu trữ |
| 21 | Kiểm tra điều kiện làm đồ án | 22 | Chuyển đánh giá phản biện cho hội đồng |

## 3. Ranh giới hai phân hệ

Hiếu cung cấp hồ sơ đồ án, bản nộp chính thức, hai nhận xét công bố, lịch mốc và dịch vụ chat. Thuý cung cấp hồ sơ phản biện, hội đồng và API đọc điểm đã công bố cho UC07; khi phân công phản biện, gọi hợp đồng tạo box chat do Hiếu cung cấp.

Thống nhất interface truy xuất đồ án/hồ sơ, kết quả được phép xem, danh tính người dùng, thời gian máy chủ, thông báo/audit log và transaction. Các tên interface, DTO và route phải được ghi lại khi cài đặt, không tự nhận là đã có.

Hiếu làm cấu hình EF Core/MySQL và Identity/JWT nền tảng, đăng nhập. Thuý làm quản trị tài khoản trên cùng Identity, cấu hình mapping/repository phân hệ 2. Hiếu tích hợp migration; Thuý không tạo DbContext thứ hai. Hai bên thống nhất thay đổi Thesis, ThesisRound và enum trước khi sửa.

## 4. Git và minh chứng cá nhân

Tích hợp nền tảng hiện tại vào develop qua Pull Request. Nhánh main dành cho bản nộp; tạo feature branch theo chức năng, không theo tên người. Mỗi người dùng tài khoản GitHub riêng và tự commit phần thực sự phát triển, sửa, kiểm thử.

## 5. Các lỗi Domain cần sửa theo người phụ trách

| Người / nhóm | File hiện tại và việc cần làm | Nghiệm thu |
| --- | --- | --- |
| Hiếu — lịch và đăng ký | Domain/Entities/ThesisRound.cs, Registration.cs và Enums/DomainEnums.cs: bổ sung các mốc riêng còn thiếu, cập nhật mốc chưa qua; kiểm tra hạn mức ngay lúc gửi, lưu lời nhắn; phối hợp lại dữ liệu test theo lịch mới. | UC01, UC06, UC19, UC21: từ chối quá hạn/hết quota; lịch hợp lệ; nhắc đúng mốc. |
| Hiếu — tiến độ và chat | Reports.cs, ChatBox.cs, Thesis.cs: hạn nộp khác hạn nhận xét, tóm tắt/tệp đính kèm, chat riêng SV–GVHD hoặc SV–GVPB; chặn người ngoài và ghi sau khi đóng. | UC03–05, UC08: có bản nộp, nhận xét, hai box chat đúng quyền; không lộ bản nháp. |
| Thuý — bảo vệ và phản biện | Thesis.cs, ReviewAssignment.cs: thêm từ chối bảo vệ kèm lý do; kiểm tra hạn phản biện; cấp quyền đọc hồ sơ và tạo chat qua hợp đồng Hiếu cung cấp. | UC09–12: từ chối có lý do; không phân công nếu sai điều kiện; phân công tạo quyền và chat. |
| Thuý — hội đồng, điểm | Committee.cs, Score.cs, Result.cs: sửa thành viên trước bảo vệ, phát hiện trùng lịch trên DB, phiếu bảo vệ có nhận xét; chỉ nhập sau buổi bảo vệ, cho sửa trước hạn và ghi audit; áp dụng Strategy + Factory Method. | UC13–15, UC22: đủ 3 phiếu, đúng vai trò, thời gian và công thức; công bố/hiệu chỉnh có nhật ký. |
| Thuý — quản trị | Accounts.cs, Communication.cs: email trường, mã, khoa/bộ môn, ngừng sử dụng, chỉnh sửa tài khoản; audit mọi thao tác quan trọng; đọc kết quả thống kê, khóa lưu trữ đúng điều kiện. | UC17–18, UC20: import, kiểm tra trùng, khóa tài khoản/danh mục, truy vấn và xuất thống kê. |

Nguồn đối chiếu: báo cáo BTL OOP, mục 1.5, 2.3 và 3.3 (đặc biệt UC01, UC03–06, UC09–15, UC17–20); các file nêu trên thuộc backend/ThesisManagement.Domain.

Các quy tắc nhiều đối tượng (duy nhất sinh viên/đợt, hạn mức đồng thời, quyền truy cập, kiểm tra trùng hội đồng, dung lượng và định dạng tệp thật) cần service, transaction, ràng buộc DB và test tích hợp; chỉ Domain không đủ.

## 6. Kế hoạch 7 ngày và nhánh chức năng

| Ngày | Hiếu | Thuý |
| --- | --- | --- |
| 17/12 | Kiểm tra build/test và tích hợp Domain hiện tại; chốt lịch mốc và hợp đồng chung. | Đọc code nền tảng, chốt interface và nghiệp vụ UC09–15, 17–18, 20, 22. |
| 18/12 | feature/persistence: EF Core/MySQL, schema cơ sở; feature/authentication: Identity/JWT đăng nhập. | feature/account-management: quản trị tài khoản/danh mục, mapping phần mình; sửa UC09. |
| 19/12 | feature/thesis-rounds, feature/supervision: điều kiện, quota, đăng ký/duyệt. Bổ sung test ngay. | feature/peer-review, feature/defense-committee: cấp quyền, phản biện, hội đồng; test ngay. |
| 20/12 | feature/progress-tracking: nộp báo cáo, nhận xét, State; chat và Observer/nhắc hạn. | feature/grading: Strategy, Factory Method, sửa điểm, công bố, thống kê. |
| 21/12 | Giao diện đăng nhập, sinh viên, giảng viên hướng dẫn, UC07. | Giao diện quản trị, phản biện, hội đồng và kết quả. |
| 22/12 | Kiểm thử toàn luồng, chốt migration, sửa lỗi, đóng gói .NET và README. | Test tích hợp, phân quyền, dữ liệu demo và chạy thử trên máy thứ hai. |
| 23/12 | Đồng bộ UML, bảng minh chứng, tập demo và mở rộng code. | Đồng bộ UML, bảng minh chứng, tập demo và mở rộng code. |

## 7. Điều kiện nghiệm thu theo checklist

Mỗi người: 11 UC có phương thức điều khiển tương ứng; tối thiểu 10 test và 10 commit thực chất; ít nhất 2 sơ đồ tuần tự/hoạt động; 2 Design Pattern có cơ chế phối hợp và ví dụ mở rộng. Test đã có do Hiếu thực hiện không được ghi thành đóng góp của Thuý.

Cả nhóm: ≥15 lớp thực thể, UML ≥16 lớp, ≥8 quy tắc, ≥3 tầng; đủ quan hệ lớp; giao diện tách nghiệp vụ và kiểm tra quyền; interface ghép hai phân hệ; xử lý ngoại lệ, cấu hình, README, dữ liệu mẫu, tệp thực thi kiểm chứng trên máy khác.

Mỗi ngày build/test rồi review và tích hợp; ưu tiên luồng chạy xuyên suốt và đủ minh chứng, không dành thời gian cho Docker hoặc công nghệ không thuộc tiêu chí. Điền 20 dòng minh chứng bằng trang báo cáo, class/hàm, test và commit thật.
