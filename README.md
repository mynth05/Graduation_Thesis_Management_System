# Graduation Thesis Management System

Hệ thống quản lý đồ án tốt nghiệp và tiến độ hướng dẫn. Backend dùng .NET 10, MySQL, Identity, JWT và SignalR. Giao diện dùng HTML, CSS, JavaScript và Bootstrap 5.

## Bản trình diễn và vấn đáp

Sau khi cài thư viện frontend, chạy `python -X utf8 scripts/package.py` tại thư mục gốc để tạo `.local-demo/GTMS-win-x64.zip`. Xem [hướng dẫn bản Windows](docs/chay-ban-demo.md) và [kịch bản vấn đáp](docs/van-dap-hieu.md).

## Chạy demo cục bộ trên Windows

Cần .NET SDK theo global.json, Node.js hiện đại có npm, Python 3.11 trở lên, Git for Windows có OpenSSL và các lệnh mysqld, mysql, mysqladmin của MySQL 8 trong PATH. Dùng Edge cho kiểm thử trình duyệt.

Trong PowerShell tại thư mục gốc, script tự tìm SDK theo global.json, ưu tiên D:\DevTools\dotnet. Có thể bỏ ba dòng cấu hình môi trường khi dùng đường dẫn mặc định. Xem [đối chiếu OOP](docs/doi-chieu-oop.md).

```powershell
$env:DOTNET_ROOT = 'D:\DevTools\dotnet'
$env:Path = "$env:DOTNET_ROOT;$env:Path"
$env:NUGET_PACKAGES = 'D:\DevTools\NuGet\packages'
npm.cmd ci --prefix frontend --ignore-scripts
python -X utf8 scripts/demo.py
```

Mở [website demo](https://localhost:7259). Bản demo sinh chứng chỉ tự ký tạm cho localhost nên trình duyệt có thể cảnh báo. Chỉ tiếp tục khi đúng địa chỉ demo trên máy cá nhân. Không cài chứng chỉ này vào kho tin cậy. Cổng 7259 phải trống.

| Vai trò | Email thử nghiệm |
|---|---|
| Quản trị | admin@campus.test |
| Giảng viên | lecturer@campus.test |
| Sinh viên | student@campus.test |

Mật khẩu ngẫu nhiên của phiên demo được in tại terminal. Không đưa vào Git, log chia sẻ hoặc ảnh chụp. Dùng các cửa sổ riêng để thử nhiều vai trò. Chạy `python -X utf8 scripts/demo.py --stop` từ terminal khác tại thư mục gốc hoặc nhấn Ctrl+C trong terminal để tắt API và MySQL tạm. Dữ liệu demo không giữ lại giữa hai lần chạy.

Script dùng một thư mục MySQL mới trong vùng tạm, cổng loopback ngẫu nhiên, TLS, tài khoản riêng có quyền trên gtms_demo. Tự chạy migration và tạo một đợt đăng ký đang mở, với danh sách cho năm học 2026-2027. Sinh viên có mã 20260001. Không dùng chuỗi kết nối của hệ thống thật. Không bật chế độ demo trong triển khai chính thức.

## Kiểm thử

Dừng demo trước khi chạy kiểm thử trình duyệt bằng lệnh sau.

```powershell
python -X utf8 scripts/demo.py --test
```

Dùng `python -X utf8 scripts/demo.py --verify` để kiểm tra cả build, thay đổi mô hình EF chưa có migration, unit test và integration test trên MySQL riêng trước khi chạy Edge. Cần khôi phục công cụ EF bằng `dotnet tool restore` trong backend. Vùng tạm nằm trong `.local-demo` và được Git bỏ qua.

Script tạo dữ liệu mới, chạy website thật, mở Edge không giao diện rồi dọn môi trường. Kiểm thử backend riêng dùng THESIS_TEST_MYSQL theo [tài liệu persistence](docs/persistence.md). Chạy dotnet build backend và dotnet test backend. Nếu thiếu cấu hình MySQL, các ca phụ thuộc máy chủ sẽ bị bỏ qua.

## Tài liệu

- [Phân công](docs/Phân%20công%20công%20việc.md)
- [Mô hình Domain](docs/domain-implementation.md)
- [Quản lý đợt và tín chỉ](docs/thesis-rounds.md)
- [Đăng nhập và hợp đồng quản lý tài khoản](docs/authentication.md)
- [Đăng ký hướng dẫn](docs/supervision.md)
- [Theo dõi tiến độ](docs/progress-tracking.md)
- [Giao diện và đối chiếu checklist OOP](docs/frontend.md)
