# Đối chiếu OOP và luồng của Hiếu

Đối chiếu bản ghép integration/frontend-statistics với báo cáo 2026. Đây là tự đánh giá kỹ thuật, chưa xác nhận kết quả chung của hai thành viên. Tên tệp C# dưới đây thuộc backend/ThesisManagement.*. Các bài kiểm thử thuộc UnitTests hoặc IntegrationTests. Kịch bản Edge nằm tại frontend/smoke.mjs.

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
| 1 | Đạt một phần | Phân công công việc.md và bảng trên xác định tác nhân, 11 UC của Hiếu. Cần chạy chung các UC còn lại. |
| 2 | Đạt | Domain/Entities có User, Student, Lecturer, Admin, Department, ThesisRound, Milestone, StudentRound, SupervisionQuota, SupervisionRequest, Thesis, ChatBox, Message, Submission, FinalReport, ProgressComment. Xem domain-implementation.md và DomainTests.cs. |
| 3 | Đạt | DomainTests.cs kiểm tra tín chỉ, suất, đăng ký, nộp, khóa nhận xét, hội đồng, điểm và công bố. Ví dụ ZeroQuotaBlocksRegistration, TwoSheetsCannotPublish. |
| 4 | Đạt | public/app.js tách menu theo vai trò, service xử lý nghiệp vụ. RoundImportsCreditsAndRestrictsDecisionsToSelectedLecturer kiểm tra quyền phía máy chủ. |
| 5 | Đạt một phần | UML cần đồng bộ Accounts.cs, Reports.cs và trạng thái bảo vệ sau tích hợp. |
| 6 | Đạt | FinalReport kế thừa Submission, ProgressRepository thực thi IProgressRepository, Thesis sở hữu các bản nộp và tham chiếu Lecturer, ReviewerRooms phụ thuộc Thesis. ApprovedRegistrationPreservesChatReportsAndOfficialVersions kiểm tra quan hệ. |
| 7 | Đạt một phần | frontend.md có hai luồng của Hiếu, smoke.mjs kiểm tra thực tế. Cần kiểm chứng hai sơ đồ của Thúy. |
| 8 | Đạt | Các csproj tách API, Application, Domain, Infrastructure. Domain không phụ thuộc EF. Kiểm tra bằng build solution. |
| 9 | Đạt một phần | State thay đổi hành vi theo trạng thái, Observer tách người nhận sự kiện. Cần kiểm chứng thêm mẫu của Thúy. |
| 10 | Đạt một phần | Registration.cs có PendingState và ClosedState. RegistrationEvents.cs có RegistrationPublisher và IRegistrationObserver. Cần đối chiếu vai trò các lớp mẫu còn lại. |
| 11 | Đạt một phần | Approve ủy quyền theo trạng thái. RejectionReachesBothObserversWithCorrectRecipientAndReason kiểm tra hai observer. AverageOfThreeSheets được sử dụng trong kiểm thử công bố và hiệu chỉnh điểm. |
| 12 | Đạt một phần | Có thể thêm observer qua DI, đổi lại cần quản lý lỗi sau commit. Cần hai thành viên trình diễn mở rộng trực tiếp. |
| 13 | Đạt | StudentRound.Requests chỉ đọc, UpdateCredits kiểm tra trạng thái. ClosedRoundLocksCreditsAndQuotas kiểm tra đóng gói. |
| 14 | Đạt | User.GetRole trừu tượng và ba override, PolymorphicRolesMatchJwtPolicies. FinalReport dùng chung hợp đồng đọc Submission trong ProgressService.DownloadAsync. |
| 15 | Đạt | ProgressService điều phối, ProgressRepository quản lý transaction, IProgressObserver chỉ nhận AfterCommitAsync. JournalFailureRollsBackApprovalAndNotifications kiểm tra rollback ở phân hệ đăng ký. |
| 16 | Đạt một phần | Contracts.cs có IReviewerRooms, IPublishedOutcomes, IScoreTasks. Đã kiểm tra dữ liệu thật trên MySQL riêng. Cần kiểm tra phòng phản biện qua trình duyệt. |
| 17 | Đạt một phần | scripts/package.py xuất ứng dụng Windows x64 kèm runtime và giao diện. Xem chay-ban-demo.md. Cần nghiệm thu trên máy thứ hai. |
| 18 | Đạt một phần | Demo ba vai trò và hơn 20 ca trong hai project test. Chưa xác nhận phân bổ và dữ liệu liên thông cả nhóm. |
| 19 | Đạt một phần | BusinessErrorFilter.cs, appsettings.json, nhánh chức năng và lịch sử Git. Chưa xác nhận phân bổ commit của nhóm khi tích hợp. |
| 20 | Đạt một phần | README.md, frontend.md, smoke.mjs có hướng dẫn và kịch bản. Cần đồng bộ báo cáo cuối và diễn tập hai người. |

## Điểm cần sửa trong báo cáo và thống nhất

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
