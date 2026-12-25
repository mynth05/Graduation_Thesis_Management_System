# Đối chiếu tiêu chí OOP

Đối chiếu mã nguồn với báo cáo 2026, cập nhật ngày 25/12/2026. Đây là nhóm tự đánh giá. Tên tệp C# dưới đây thuộc backend/ThesisManagement.*. Các bài kiểm thử thuộc UnitTests hoặc IntegrationTests. Kịch bản Edge nằm tại frontend/smoke.mjs.

## Luồng và hợp đồng tích hợp

| UC | Minh chứng và giới hạn |
|---|---|
| 01 | Registration.cs, StudentRound.Register kiểm tra tín chỉ, thời gian, yêu cầu chờ và hạn mức. FullQuotaRejectsRegistrationWithoutBlockingOtherLecturers kiểm tra từ chối sớm. |
| 02 | SupervisionRequest.Approve và Reject ủy quyền cho RequestState. Kiểm tra lại suất khi duyệt, tạo đồ án và chat. TwoApprovalsForLastPlaceCommitOnlyOneThesisAndOneDecision kiểm tra tranh suất cuối. |
| 03 | ChatService và ProgressRepository kiểm tra thành viên. HubRejectsAdminAndStreamsFileOnlyToRoomMembersAfterCommit kiểm tra SignalR. IReviewerRooms dành cho UC10. |
| 04 | ProgressService lưu phiên bản theo lần nộp, một tệp mỗi bản. VersionsDraftVisibilityPublicationAndFinalPdfSurviveReload kiểm tra tải lại. |
| 05 | Reports.cs, ProgressComment dùng Draft và Published. PublishedCommentLocksSubmissionAndText kiểm tra khóa sau công bố. |
| 06 | Reminders.cs và ReminderJob.cs đọc ReminderDays trong appsettings.json khi khởi động, mặc định [3, 1]. Ngày N tương ứng thời gian còn lại trên N−1 và không quá N ngày. Đổi mảng rồi khởi động lại. Không dùng số không, số âm hay mảng rỗng. CustomHorizonFindsFiveDayDeadlineAndDeduplicatesAcrossRestarts và ConcurrentJobsNotifyOncePerWindowAfterCommitAndFollowRescheduling kiểm tra chống trùng. Domain kiểm tra hạn lúc ghi, độc lập với chu kỳ chạy nhắc. ScoreTasks cung cấp nhiệm vụ theo từng cặp giảng viên và loại điểm. |
| 07 | ProgressService.PublishedAsync và progress.js chỉ hiện nội dung công bố. PublishedOutcomes đọc đánh giá và điểm đã công bố từ MySQL. Edge kiểm tra nhận xét và trạng thái chưa có kết quả. |
| 08 | Thesis.CanSubmitFinal và SubmitFinal kiểm tra hai nhận xét, trạng thái và hạn. ThesisDto trả MaxPdfBytes và OfficialReportId. FinalCannotPredatePublishedComments và Edge kiểm tra thời điểm và nộp lại. |
| 16 | Accounts.cs, AccountPolicy.cs, Identity và JWT. EachAccountCanOnlyUseItsOwnRoleAndCurrentUser và DisabledDomainUserCannotLogInOrKeepUsingToken kiểm tra vai trò và khóa tài khoản. |
| 19 | ThesisRound.Open kiểm tra dữ liệu và lịch. OpeningRequiresCreditDataAndQuotaAndRespectsRegistrationWindow kiểm tra điều kiện mở. |
| 21 | StudentRound.UpdateCredits và EligibilityChecker. ImportOpenRescheduleAndReadEligibilityAcrossContexts kiểm tra liên thông. Cần thống nhất có phải gửi riêng cảnh báo quản trị khi thiếu dữ liệu tín chỉ. |

## Checklist giảng viên

| # | Tự đánh giá | Bằng chứng hoặc việc cần bổ sung |
|---|---|---|
| 1 | Đạt | 22 use case, mỗi người 11. Luồng của Hiếu ở bảng trên, luồng của Thuý kiểm tra trong UnitTests, IntegrationTests và frontend/smoke.mjs. |
| 2 | Đạt | Domain/Entities có User, Student, Lecturer, Admin, Department, ThesisRound, Milestone, StudentRound, SupervisionQuota, SupervisionRequest, Thesis, ChatBox, Message, Submission, FinalReport, ProgressComment. Xem domain-implementation.md và DomainTests.cs. |
| 3 | Đạt | DomainTests.cs kiểm tra tín chỉ, suất, đăng ký, nộp, khóa nhận xét, hội đồng, điểm và công bố. Ví dụ ZeroQuotaBlocksRegistration, TwoSheetsCannotPublish. |
| 4 | Đạt | public/app.js tách menu theo vai trò, service xử lý nghiệp vụ. RoundImportsCreditsAndRestrictsDecisionsToSelectedLecturer kiểm tra quyền phía máy chủ. |
| 5 | Đạt | Báo cáo có sơ đồ lớp phân tích (trang 30) và sơ đồ lớp thiết kế theo năm nhóm (trang 71–73). |
| 6 | Đạt | FinalReport kế thừa Submission, ProgressRepository thực thi IProgressRepository, Thesis sở hữu các bản nộp và tham chiếu Lecturer, ReviewerRooms phụ thuộc Thesis. ApprovedRegistrationPreservesChatReportsAndOfficialVersions kiểm tra quan hệ. |
| 7 | Đạt | Tám sơ đồ tuần tự trong báo cáo (trang 34–52), mỗi người bốn sơ đồ. |
| 8 | Đạt | Các csproj tách API, Application, Domain, Infrastructure. Domain không phụ thuộc EF. Kiểm tra bằng build solution. |
| 9 | Đạt | State và Observer (Hiếu), Factory Method và Strategy (Thuý). Lý do chọn ở trang 74–78 của báo cáo. |
| 10 | Đạt | Registration.cs có PendingState, ClosedState. RegistrationEvents.cs có RegistrationPublisher, IRegistrationObserver. Grading.cs có GradingRole với ba lớp con và IDefenseScoreStrategy. |
| 11 | Đạt | Approve ủy quyền theo trạng thái. RejectionReachesBothObserversWithCorrectRecipientAndReason kiểm tra hai observer. GradingRole.Issue gọi CreateScore của lớp con. DefenseStrategyCanBeSwapped kiểm tra đổi cách tính. |
| 12 | Đạt | MedianOfThreeSheets mở rộng Strategy mà không sửa Result. Cơ chế publisher và observer được dùng tiếp cho tiến độ, phản biện, hội đồng. State dùng tiếp cho ProgressComment. Đánh giá ở trang 78 của báo cáo. |
| 13 | Đạt | StudentRound.Requests chỉ đọc, UpdateCredits kiểm tra trạng thái. ClosedRoundLocksCreditsAndQuotas kiểm tra đóng gói. |
| 14 | Đạt | User.GetRole trừu tượng và ba override, PolymorphicRolesMatchJwtPolicies. FinalReport dùng chung hợp đồng đọc Submission trong ProgressService.DownloadAsync. |
| 15 | Đạt | ProgressService điều phối, ProgressRepository quản lý transaction, IProgressObserver chỉ nhận AfterCommitAsync. JournalFailureRollsBackApprovalAndNotifications kiểm tra rollback ở phân hệ đăng ký. |
| 16 | Đạt | Contracts.cs có IReviewerRooms, IPublishedOutcomes, IScoreTasks. IntegrationFlowTests.cs kiểm tra hai phân hệ trên MySQL riêng. |
| 17 | Đạt một phần | scripts/package.py xuất ứng dụng Windows x64 kèm runtime và giao diện, đã chạy thử từ gói giải nén. Máy chạy vẫn cần MySQL, Python và OpenSSL. Chưa nghiệm thu trên máy thứ hai. |
| 18 | Đạt | DemoData.cs có năm đợt mẫu liên thông. 249 ca kiểm thử đơn vị và 51 ca tích hợp, cả hai thành viên cùng viết. |
| 19 | Đạt | BusinessErrorFilter.cs, appsettings.json, nhánh chức năng, Pull Request và lịch sử commit của cả hai thành viên. |
| 20 | Đạt | Báo cáo, README.md, chay-ban-demo.md và kịch bản kiểm thử trình duyệt smoke.mjs. |

## Ghi chú trước khi chốt báo cáo

Các điểm dưới đây được ghi ngày 23/12/2026, số trang theo bản báo cáo khi đó.

- Trang 28 và 50 ghi User.GetRole trả AccountRole. Tên PascalCase khác getRole theo quy ước C#. Identity quản lý thông tin đăng nhập. Phản biện và hướng dẫn là vai trò theo đồ án. Score.Type là thuộc tính thay cho hàm đọc loại điểm.
- Trang 29 cần đối chiếu trạng thái từ chối bảo vệ và đã bảo vệ với nhánh của Thúy trước khi chốt sơ đồ. Trang 62 ghi rõ cửa sổ nhắc, đơn vị dung lượng và tách cấu hình điểm. Xác nhận một hay nhiều tệp mỗi lần nộp UC04.
- UC08–09 dùng bản có Version cao nhất. ProgressRepository khóa đợt rồi khóa đồ án. SubmissionWaitsForThesisLockAndRechecksDecisionBeforeAddingVersion dùng hai kết nối MySQL mô phỏng giao dịch quyết định. DefenseEligibilityService kiểm tra ReportVersion sau khi lấy khóa đợt. Quyết định trước hạn khóa phiên bản đang xét.
- UC10–11 cấp quyền đọc hồ sơ cho phản biện khi phân công. Nếu có dữ liệu phân công cũ cần giữ, phải kiểm tra quyền còn thiếu trước khi nâng cấp.
- UC15 và UC20 cho công bố muộn khi chưa lưu trữ. NotEligible tính 0 trong phân bố và trung bình, đồng thời thống kê riêng. Cần bổ sung vào báo cáo. Người lập hoặc quản trị toàn bộ sinh viên được đổi thành viên hội đồng. Cần thống nhất phạm vi mở lại hạn điểm khi một đợt có nhiều quản trị viên.

## Kiểm tra liên thông trên nhánh riêng

Hai đầu vào là develop tại c241b1c và PR #18 tại 0ec7158. Chạy `python -X utf8 scripts/demo.py --verify` tại thư mục gốc. Bản ghép dùng MySQL thử nghiệm riêng. Kiểm tra migration từ cơ sở dữ liệu trống chưa thay thế diễn tập nâng cấp dữ liệu có sẵn.

Các ca mới trong IntegrationFlowTests.cs dùng các dịch vụ và kho dữ liệu thật.

| Ca kiểm thử | Điều được kiểm tra |
|---|---|
| ManagedStudentLosesSessionOnLockAndMustUseResetPassword | UC17 tạo sinh viên qua API, UC16 đăng nhập. Khóa rồi mở lại không khôi phục JWT cũ. Sau cấp lại chỉ mật khẩu mới dùng được. |
| StudentApiShowsOnlyOwnPublishedReviewAndCorrectedGrades | UC07 đọc phản biện trước khi có điểm. Điểm ẩn trước công bố, tổng đổi từ 8 thành 8,2 sau hiệu chỉnh. Sinh viên khác nhận 403. API lưu trữ từ chối sinh viên, cho phép quản trị thực hiện một lần. |
| DualRoleRemindersRespectConfiguredDaysAndDeduplicatePerScoreType | UC06 nhắc riêng điểm phản biện và bảo vệ cho cùng giảng viên. Chạy lại không tạo trùng. Sau khi nhập một loại chỉ nhắc loại còn lại. |
| DecisionChecksVersionRollsBackAndCommitsOnlyOneConcurrentDecision | UC08 nộp lại rồi UC09 từ chối bản cũ và người ngoài. Khi observer ném lỗi trước lúc lưu, không phát sinh thay đổi hoặc thông báo. Hai quyết định cạnh tranh chỉ ghi một nhật ký. |
| ReopenedDeadlineAfterRoundEndRemindsOnlyMissingExaminer | Mở lại sau khi đợt kết thúc, chỉ nhắc người thiếu phiếu trước 3 và 1 ngày. Không nhắc trùng hoặc nhắc tại hạn. |
