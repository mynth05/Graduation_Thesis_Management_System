# Chạy demo trên Windows x64

1. Giải nén toàn bộ GTMS-win-x64.zip vào thư mục có quyền ghi, ưu tiên ổ D.
2. Cần Python 3.11 trở lên với lệnh python, MySQL 8 có mysqld, mysql và mysqladmin trong PATH, OpenSSL trong PATH hoặc đi kèm Git for Windows. Gói có sẵn runtime .NET và giao diện, không cần SDK, Node.js hay Docker để chạy.
3. Mở Chay-demo.cmd hoặc chạy `python -X utf8 scripts/demo.py --portable` từ thư mục đã giải nén. Giữ cửa sổ đó mở. Ứng dụng dùng MySQL tạm trên cổng riêng, không cần mật khẩu MySQL đang sử dụng.
4. Mở https://localhost:7259. Chứng chỉ tự ký chỉ dành cho localhost. Không cài chứng chỉ vào kho tin cậy.
5. Dùng admin@campus.test, lecturer@campus.test và student@campus.test trong các cửa sổ riêng. Mật khẩu tạm được in tại terminal. Đợt demo có sinh viên 20260001. Thử cập nhật tín chỉ, đăng ký, duyệt, chat, nộp báo cáo, công bố hai nhận xét và nộp lại PDF.
6. Dừng bằng Ctrl+C hoặc chạy `python -X utf8 scripts/demo.py --stop` từ cửa sổ thứ hai trong cùng thư mục. Dữ liệu chỉ tồn tại trong phiên. Không dùng gói này làm máy chủ chính thức.
