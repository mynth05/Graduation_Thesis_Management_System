# Graduation Thesis Management System

Hệ thống quản lý đồ án tốt nghiệp và tiến độ hướng dẫn. Backend dùng .NET 10, MySQL, Identity, JWT và SignalR. Giao diện dùng HTML, CSS, JavaScript và Bootstrap 5.

Bài tập cuối kỳ môn Lập trình hướng đối tượng (MI4090), học kỳ 2026.1, Khoa Toán - Tin, Đại học Bách khoa Hà Nội.

## Nhóm thực hiện

| Thành viên | Phần phụ trách |
|---|---|
| Nguyễn Đăng Hiếu | Nền tảng chung, đăng ký và hướng dẫn, tiến độ, trao đổi, đăng nhập: UC01–UC08, UC16, UC19, UC21. Mẫu State, Observer |
| Phạm Thị Minh Thuý | Phản biện, hội đồng, điểm và kết quả, quản trị: UC09–UC15, UC17, UC18, UC20, UC22. Mẫu Factory Method, Strategy |

## Cấu trúc mã nguồn

| Thư mục | Nội dung |
|---|---|
| backend/ThesisManagement.Domain | Thực thể và quy tắc nghiệp vụ, không phụ thuộc tầng khác |
| backend/ThesisManagement.Application | Dịch vụ xử lý use case và các interface |
| backend/ThesisManagement.Infrastructure | EF Core, MySQL, lưu tệp, dữ liệu mẫu |
| backend/ThesisManagement.API | Controller, xác thực, SignalR, xử lý ngoại lệ, cấu hình |
| backend/ThesisManagement.UnitTests, IntegrationTests | Kiểm thử đơn vị và kiểm thử tích hợp trên MySQL |
| frontend | Giao diện và kịch bản kiểm thử trình duyệt |
| scripts | Chạy demo và đóng gói |
| docs | Tài liệu kỹ thuật |

## Gói chạy sẵn cho Windows

Sau khi cài phần mềm và thư viện ở mục 1 bên dưới, chạy `python -X utf8 scripts/package.py` tại thư mục gốc để tạo `.local-demo/GTMS-win-x64.zip`. Xem [hướng dẫn bản Windows](docs/chay-ban-demo.md).

## Chạy demo cục bộ trên Windows

### 1. Cài đặt một lần

| Phần mềm | Ghi chú |
|---|---|
| [.NET SDK 10.0.405](https://dotnet.microsoft.com/download/dotnet/10.0) | Hoặc bản 10.0 mới hơn, theo global.json |
| [Node.js](https://nodejs.org) | Bản hiện đại, có npm |
| [Python](https://www.python.org/downloads/) | 3.11 trở lên |
| [MySQL 8](https://dev.mysql.com/downloads/mysql/) | Cần mysqld, mysql và mysqladmin |
| [Git for Windows](https://git-scm.com/download/win) | Có sẵn OpenSSL |
| Microsoft Edge | Chỉ cần khi chạy kiểm thử trình duyệt |

Tải mã nguồn và thư viện giao diện trong PowerShell:

```powershell
git clone https://github.com/mynth05/Graduation_Thesis_Management_System.git
cd Graduation_Thesis_Management_System
npm.cmd ci --prefix frontend --ignore-scripts
```

### 2. Chạy ứng dụng

Tại thư mục gốc của dự án:

```powershell
$env:Path = "C:\Program Files\MySQL\MySQL Server 8.0\bin;$env:Path"
python -X utf8 scripts/demo.py
```

Sửa đường dẫn ở dòng đầu nếu MySQL cài ở nơi khác. Không cần mật khẩu MySQL trên máy vì demo dùng máy chủ MySQL tạm riêng. Script tự tìm SDK trong PATH, DOTNET_ROOT hoặc D:\DevTools\dotnet.

Chờ terminal in địa chỉ và mật khẩu tạm, giữ cửa sổ đó mở rồi vào [website demo](https://localhost:7259). Bản demo sinh chứng chỉ tự ký tạm nên trình duyệt sẽ cảnh báo. Chỉ chọn tiếp tục khi đúng địa chỉ localhost:7259 trên máy cá nhân. Không cài chứng chỉ này vào kho tin cậy.

### 3. Đăng nhập

Các tài khoản có sẵn dưới đây dùng chung mật khẩu vừa in tại terminal. Tài khoản tự tạo hoặc nhập từ tệp có mật khẩu riêng, hiện một lần khi tạo. Dùng các cửa sổ riêng để thử nhiều vai trò.

| Vai trò | Email thử nghiệm |
|---|---|
| Quản trị | admin@campus.test |
| Sinh viên | student@campus.test |
| Giảng viên | lecturer@campus.test |
| Giảng viên hướng dẫn, có đồ án để nhập điểm | mentor@campus.test |
| Giảng viên phản biện, ủy viên hội đồng | reviewer@campus.test |
| Chủ tịch hội đồng | chair@campus.test |
| Thư ký hội đồng | secretary@campus.test |
| Sinh viên của bốn đợt còn lại | student2@campus.test đến student5@campus.test |

Dữ liệu mẫu có năm đợt. Chọn đợt ở đầu trang quản trị để thử từng tình huống.

| Đợt | Sinh viên | Dùng để thử |
|---|---|---|
| Đồ án tốt nghiệp · Học kỳ I | student | Đăng ký, duyệt, chat, nộp báo cáo và nhận xét |
| Đợt đang nhập điểm | student2 | Nhập điểm hướng dẫn, phản biện và hội đồng |
| Đợt chờ công bố | student3 | Tổng hợp và công bố kết quả |
| Đợt thiếu điểm | student4 | Xem người còn thiếu phiếu và mở lại hạn nhập điểm |
| Đợt có đồ án dở dang | student5 | Kết thúc đồ án dừng giữa chừng rồi lưu trữ đợt |

Mật khẩu đổi sau mỗi lần chạy. Không đưa vào Git, log chia sẻ hoặc ảnh chụp.

### 4. Đưa danh sách sinh viên và giảng viên lên

Đăng nhập quản trị và làm theo thứ tự dưới đây. Đợt chỉ lấy danh sách tại lúc tạo, nên người được nhập sau sẽ không có trong đợt đã tạo.

1. Vào **Tài khoản**, khung **Nhập từ tệp**, chọn tệp CSV mã hóa UTF-8 và nhập năm học. Mật khẩu của tài khoản mới chỉ hiện một lần.

   ```csv
   FullName,Code,Email,Type,Department
   Nguyễn Hà My,20260011,sv20260011@campus.test,Student,Khoa học máy tính
   Đặng Thu Phương,GV011,gv011@campus.test,Lecturer,Khoa học máy tính
   ```

2. Vào **Quản lý đợt**, chọn **Tạo đợt mới** với cùng năm học.
3. Chọn đợt mới ở đầu trang, vào **Điều kiện tín chỉ** và nhập tệp tín chỉ còn lại.

   ```csv
   StudentCode,RemainingCredits
   20260011,6
   ```

4. Quay lại **Quản lý đợt** và chọn **Mở đợt**.

### 5. Dừng ứng dụng

Nhấn Ctrl+C trong terminal, hoặc chạy `python -X utf8 scripts/demo.py --stop` từ terminal khác tại thư mục gốc. Dữ liệu demo không giữ lại giữa hai lần chạy. Nếu script báo cổng 7259 đang bận, hãy dừng phiên demo cũ trước.

### Cách hoạt động

Script dùng một thư mục MySQL mới trong vùng tạm, cổng loopback ngẫu nhiên, TLS, tài khoản riêng có quyền trên gtms_demo. Tự chạy migration và tạo năm đợt mẫu cho năm học 2026-2027, trong đó một đợt đang mở đăng ký. Sinh viên có mã từ 20260001 đến 20260005. Không dùng chuỗi kết nối của hệ thống thật. Không bật chế độ demo trong triển khai chính thức.

## Kiểm thử

Dừng demo trước khi chạy kiểm thử trình duyệt bằng lệnh sau.

```powershell
python -X utf8 scripts/demo.py --test
```

Dùng `python -X utf8 scripts/demo.py --verify` để kiểm tra cả build, thay đổi mô hình EF chưa có migration, unit test và integration test trên MySQL riêng trước khi chạy Edge. Cần khôi phục công cụ EF bằng `dotnet tool restore` trong backend. Vùng tạm nằm trong `.local-demo` và được Git bỏ qua.

Script tạo dữ liệu mới, chạy website thật, mở Edge không giao diện rồi dọn môi trường. Kiểm thử backend riêng dùng THESIS_TEST_MYSQL theo [tài liệu persistence](docs/persistence.md). Chạy dotnet build backend và dotnet test backend. Nếu thiếu cấu hình MySQL, các ca phụ thuộc máy chủ sẽ bị bỏ qua.

## Tài liệu

- [Hướng dẫn gói Windows](docs/chay-ban-demo.md)
- [Kế hoạch phân công ban đầu](docs/Phân%20công%20công%20việc.md)
- [Mô hình Domain](docs/domain-implementation.md)
- [Quản lý đợt và tín chỉ](docs/thesis-rounds.md)
- [Đăng nhập và hợp đồng quản lý tài khoản](docs/authentication.md)
- [Đăng ký hướng dẫn](docs/supervision.md)
- [Theo dõi tiến độ](docs/progress-tracking.md)
- [Cấu hình MySQL và persistence](docs/persistence.md)
- [Giao diện](docs/frontend.md)
- [Đối chiếu tiêu chí OOP](docs/doi-chieu-oop.md)
