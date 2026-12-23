# Kịch bản demo và vấn đáp phần Hiếu

## Trình diễn trong 5 phút

1. Mở ba cửa sổ với ba vai trò. Quản trị kiểm tra lịch đợt, hạn mức và tín chỉ. Đặt 9 tín chỉ rồi kiểm tra trạng thái sinh viên trước khi đưa về 8 với ngưỡng mặc định.
2. Sinh viên đăng ký. Giảng viên duyệt. Mở phòng chat ở cả hai cửa sổ, gửi tin và tệp. Nêu lý do quản trị không được xem nội dung.
3. Nộp hai bản tiến độ. Giảng viên lưu nháp, sinh viên tải lại để kiểm tra quyền. Công bố nhận xét, quan sát trạng thái khóa. Hoàn thành nhận xét thứ hai kể cả khi không có bài nộp.
4. Nộp PDF cuối rồi nộp lại trước hạn. Chỉ ra phiên bản chính thức và điều kiện xét bảo vệ. Dùng IntegrationFlowTests.cs minh họa điểm công bố và hiệu chỉnh vì dữ liệu demo mới không có sẵn điểm.
5. Mở test ReopenedDeadlineAfterRoundEndRemindsOnlyMissingExaminer để giải thích lịch nhắc sau khi kết thúc đợt. Kịch bản này dùng đồng hồ kiểm thử, không đổi giờ máy.

## Câu hỏi tự luyện

**Vì sao dùng State cho đăng ký?** SupervisionRequest chuyển Approve và Reject cho RequestState. PendingState kiểm tra điều kiện, tạo đồ án hoặc lưu lý do. ClosedState từ chối quyết định lần hai. EF lưu RequestStatus để khôi phục trạng thái. Thử đặt breakpoint tại PendingState.Approve rồi quyết định lại.

**Khi nào dùng Observer?** RegistrationPublisher nhận danh sách IRegistrationObserver qua DI. RegistrationAudit và RegistrationAlerts thêm nhật ký, thông báo vào cùng giao dịch. Với tiến độ, ProgressPublisher gọi LiveNotices sau commit để gửi SignalR. Nếu kết nối bị gián đoạn, thông báo đã lưu vẫn đọc được qua API. Cơ chế này chưa có hàng đợi gửi lại tự động.

**Thêm người nhận sự kiện thế nào?** Cài IRegistrationObserver.OnChanged rồi đăng ký trong Program.cs. Tránh gọi dịch vụ bên ngoài từ observer chạy trước commit. Kiểm tra RejectionReachesBothObserversWithCorrectRecipientAndReason và JournalFailureRollsBackApprovalAndNotifications.

**Bốn tính chất OOP nằm ở đâu?** StudentRound bảo vệ danh sách đăng ký và kiểm tra điều kiện qua Register. User trừu tượng hóa tài khoản. Student, Lecturer và Admin kế thừa User. AccountPolicy dùng GetRole qua tham chiếu User để gọi override tương ứng. FinalReport dùng lại hợp đồng đọc của Submission.

**Vì sao kiểm tra hạn mức hai lần?** Giữa đăng ký và duyệt, người khác có thể nhận suất cuối. Xem TwoApprovalsForLastPlaceCommitOnlyOneThesisAndOneDecision. Với báo cáo cuối, khóa giao dịch tuần tự hóa ghi còn ReportVersion phát hiện quyết định trên bản cũ.

**JWT hợp lệ đã đủ quyền chưa?** API kiểm tra trạng thái tài khoản, vai trò và quan hệ với tài nguyên. Một giảng viên đăng nhập hợp lệ vẫn không thể vào phòng của giảng viên khác. Xem HubRejectsAdminAndStreamsFileOnlyToRoomMembersAfterCommit.

**Giảng viên vừa phản biện vừa là ủy viên thì nhắc thế nào?** Một nhiệm vụ cho mỗi loại điểm còn thiếu, kèm thời hạn và cửa sổ nhắc. DualRoleRemindersRespectConfiguredDaysAndDeduplicatePerScoreType kiểm tra nhập một loại sẽ ngừng nhắc đúng loại đó.

**Điểm cần nêu thật khi bảo vệ?** Quyền mở lại hạn điểm trên đợt có nhiều quản trị viên còn cần thống nhất. Gói Windows vẫn cần MySQL, Python và OpenSSL. Chỉ kết luận chạy trên máy khác sau khi đã thử.
