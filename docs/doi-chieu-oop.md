# Đối chiếu OOP và luồng của Hiếu

Đối chiếu nhánh feature/frontend với báo cáo 2026. Đây là tự đánh giá kỹ thuật, chưa xác nhận kết quả chung của hai thành viên. Tên tệp C# dưới đây thuộc backend/ThesisManagement.*. Các bài kiểm thử thuộc UnitTests hoặc IntegrationTests. Kịch bản Edge nằm tại frontend/smoke.mjs.

## Luồng và hợp đồng tích hợp

| UC | Minh chứng và giới hạn |
|---|---|
| 01 | Registration.cs, StudentRound.Register kiểm tra tín chỉ, thời gian, yêu cầu chờ và hạn mức. FullQuotaRejectsRegistrationWithoutBlockingOtherLecturers kiểm tra từ chối sớm. |
| 02 | SupervisionRequest.Approve và Reject ủy quyền cho RequestState. Kiểm tra lại suất khi duyệt, tạo đồ án và chat. TwoApprovalsForLastPlaceCommitOnlyOneThesisAndOneDecision kiểm tra tranh suất cuối. |
| 03 | ChatService và ProgressRepository kiểm tra thành viên. HubRejectsAdminAndStreamsFileOnlyToRoomMembersAfterCommit kiểm tra SignalR. IReviewerRooms dành cho UC10. |
| 04 | ProgressService lưu phiên bản theo lần nộp, một tệp mỗi bản. VersionsDraftVisibilityPublicationAndFinalPdfSurviveReload kiểm tra tải lại. |
| 05 | Reports.cs, ProgressComment dùng Draft và Published. PublishedCommentLocksSubmissionAndText kiểm tra khóa sau công bố. |
| 06 | Reminders.cs và ReminderJob.cs đọc ReminderDays trong appsettings.json khi khởi động, mặc định [3, 1]. Ngày N tương ứng thời gian còn lại trên N−1 và không quá N ngày. Đổi mảng rồi khởi động lại. Không dùng số không, số âm hay mảng rỗng. CustomHorizonFindsFiveDayDeadlineAndDeduplicatesAcrossRestarts và ConcurrentJobsNotifyOncePerWindowAfterCommitAndFollowRescheduling kiểm tra chống trùng. Domain kiểm tra hạn lúc ghi, độc lập với chu kỳ chạy nhắc. IScoreTasks chờ nguồn nhiệm vụ điểm. |
| 07 | ProgressService.PublishedAsync và progress.js chỉ hiện nội dung công bố. IPublishedOutcomes chờ dữ liệu điểm và phản biện của Thúy. Edge kiểm tra nhận xét và trạng thái chưa có kết quả. |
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
| 11 | Đạt một phần | Approve ủy quyền theo trạng thái. RejectionReachesBothObserversWithCorrectRecipientAndReason kiểm tra hai observer. Chờ chạy chung mẫu thứ ba. |
| 12 | Đạt một phần | Có thể thêm observer qua DI, đổi lại cần quản lý lỗi sau commit. Cần hai thành viên trình diễn mở rộng trực tiếp. |
| 13 | Đạt | StudentRound.Requests chỉ đọc, UpdateCredits kiểm tra trạng thái. ClosedRoundLocksCreditsAndQuotas kiểm tra đóng gói. |
| 14 | Đạt | User.GetRole trừu tượng và ba override, PolymorphicRolesMatchJwtPolicies. FinalReport dùng chung hợp đồng đọc Submission trong ProgressService.DownloadAsync. |
| 15 | Đạt | ProgressService điều phối, ProgressRepository quản lý transaction, IProgressObserver chỉ nhận AfterCommitAsync. JournalFailureRollsBackApprovalAndNotifications kiểm tra rollback ở phân hệ đăng ký. |
| 16 | Đạt một phần | Contracts.cs có IReviewerRooms, IPublishedOutcomes, IScoreTasks. Cần chạy với triển khai thật của cả hai nhánh. |
| 17 | Chưa đạt | scripts/demo.py phụ thuộc SDK, MySQL và Node. Chưa nghiệm thu một bản thực thi chung trên máy khác. |
| 18 | Đạt một phần | Demo ba vai trò và hơn 20 ca trong hai project test. Chưa xác nhận phân bổ và dữ liệu liên thông cả nhóm. |
| 19 | Đạt một phần | BusinessErrorFilter.cs, appsettings.json, nhánh chức năng và lịch sử Git. Chưa xác nhận phân bổ commit của nhóm khi tích hợp. |
| 20 | Đạt một phần | README.md, frontend.md, smoke.mjs có hướng dẫn và kịch bản. Cần đồng bộ báo cáo cuối và diễn tập hai người. |

## Điểm cần sửa trong báo cáo và thống nhất

- Trang 28 và 50 ghi User.GetRole trả AccountRole. Tên PascalCase khác getRole theo quy ước C#. Identity quản lý thông tin đăng nhập. Phản biện và hướng dẫn là vai trò theo đồ án. Score.Type là thuộc tính thay cho hàm đọc loại điểm.
- Trang 29 cần đối chiếu trạng thái từ chối bảo vệ và đã bảo vệ với nhánh của Thúy trước khi chốt sơ đồ. Trang 62 ghi rõ cửa sổ nhắc, đơn vị dung lượng và tách cấu hình điểm. Xác nhận một hay nhiều tệp mỗi lần nộp UC04.
- UC08–09 dùng bản có Version cao nhất. ProgressRepository khóa đợt rồi khóa đồ án. SubmissionWaitsForThesisLockAndRechecksDecisionBeforeAddingVersion dùng hai kết nối MySQL mô phỏng giao dịch quyết định. Chưa chạy bản ghép PR. Đề xuất UC09 gửi mã bản đã xem, so lại sau khóa, trả HTTP 409 nếu đã đổi và ghi mã bản vào nhật ký. Cần chốt có được quyết định trước hạn nộp lại hay không.
- UC10–11 cần hợp đồng chỉ đọc cho đúng người phản biện, chỉ PDF chính thức và hai nhận xét đã công bố. Không cấp quyền đọc toàn bộ lịch sử hoặc nháp. Kiểm tra hợp nhất snapshot EF, chạy migration từ develop và kiểm thử tranh phân công, rollback thông báo và nhật ký trước khi phát hành.
