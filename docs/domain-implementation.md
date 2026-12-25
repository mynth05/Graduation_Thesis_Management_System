# Domain quản lý đồ án tốt nghiệp

> Ghi chép trong quá trình phát triển, giữ lại để tham khảo. Hiện trạng cuối cùng xem ở [README](../README.md) và báo cáo.

Tài liệu dưới đây mô tả mốc PR #1. Xem [cập nhật UC19 và UC21](thesis-rounds.md) về năm học, mở đợt, quản lý hồ sơ và kiểm thử sau tích hợp.

Đối chiếu 35 yêu cầu ban đầu với báo cáo OOP gốc (mục 1.5, 2.3, 3.3) và [phân công](Phân%20công%20công%20việc.md). Các tệp PDF cá nhân nằm ngoài Git.

## Cấu trúc và quan hệ

Các đường dẫn dưới đây tính từ backend/ThesisManagement.Domain.

| Tệp | Kiểu và trách nhiệm |
| --- | --- |
| Common/Entity.cs | Entity cung cấp Id và kiểm tra điều kiện chung. |
| Entities/Accounts.cs | User trừu tượng, Student, Lecturer, Admin và Department. Một Lecturer có thể giữ nhiều vai trò theo đồ án. |
| Entities/ThesisRound.cs | ThesisRound sở hữu lịch gồm các Milestone bất biến, cho phép thay mốc tương lai và các ngưỡng của đợt. |
| Entities/Registration.cs | StudentRound gắn Student với ThesisRound, lưu tín chỉ, lịch sử SupervisionRequest và tối đa một Thesis. SupervisionQuota thuộc cặp Lecturer và ThesisRound. |
| Entities/Thesis.cs | Thesis có một Student, một Supervisor, một ChatBox hướng dẫn và tối đa một ChatBox phản biện, hai ProgressStage, các bản FinalReport, một Result và quan hệ tùy trạng thái với ReviewAssignment, Committee. |
| Entities/Reports.cs | ProgressStage quản lý Submission và ProgressComment. FinalReport kế thừa Submission, bổ sung Title và kiểm tra PDF khi tạo. Mọi Submission đều có tệp, mốc và thời gian bất biến, dùng được qua kiểu cơ sở. |
| Entities/ChatBox.cs | ChatBox kiểm tra người tham gia khi đọc và gửi Message. |
| Entities/ReviewAssignment.cs | ReviewAssignment quản lý ReviewEvaluation và khóa nội dung khi công bố. |
| Entities/Committee.cs | Committee chứa ba CommitteeMember và kiểm tra giao lịch giữa hai hội đồng. |
| Entities/Score.cs | Score trừu tượng. SupervisorScore, ReviewerScore và DefenseScoreSheet ghi đè CanGrade để Result xử lý đa hình. |
| Entities/Result.cs | Result giữ điểm riêng, trả PublishedGrades sau công bố và ghi lịch sử hiệu chỉnh. |
| Entities/Communication.cs | AuditLog bất biến và Notification có thao tác đánh dấu đã đọc. |
| ValueObjects/FileRef.cs, ScoreWeights.cs | FileRef mô tả tệp. ScoreWeights xác thực ba trọng số. |
| Enums/DomainEnums.cs | AccountStatus, RequestStatus, ThesisStatus, CommentStatus, MilestoneType, CommitteeRole, NotificationType và ScoreType. |

Collection được bọc chỉ đọc. Các thao tác nghiệp vụ kiểm soát thay đổi trạng thái. Domain chỉ dùng thư viện nền .NET. Application tham chiếu Domain, Infrastructure tham chiếu Application và Domain, API tham chiếu Application và Infrastructure. UnitTests tham chiếu Domain và Application, IntegrationTests tham chiếu API.

Chưa triển khai trọn vẹn State, Observer, Strategy hay Factory Method. Có thể tách hành vi theo trạng thái khi luồng phức tạp hơn, phát sự kiện sau duyệt hoặc công bố, tách thuật toán tổng hợp khi có nhiều cách tính và bổ sung cơ chế khởi tạo đa hình khi xuất hiện các quy trình tạo khác nhau.

## Quy tắc và ranh giới trách nhiệm

| Số | Domain đã kiểm tra | Application và lưu trữ cần thực hiện |
| --- | --- | --- |
| 1–2 | Admin hoạt động cấp Student và Lecturer. Vai trò theo từng quan hệ. | Khởi tạo Admin tin cậy, liên kết duy nhất với Identity, cấm tự đăng ký, xác thực và phân quyền mọi thao tác. |
| 3–6 | Tín chỉ không âm, tối đa mặc định 8. Kiểm tra cửa sổ đăng ký từ lúc mở đến trước hạn, một yêu cầu chờ và một đồ án trên cùng StudentRound. | Truy vấn yêu cầu chờ của sinh viên trên mọi đợt. Bảo đảm duy nhất hồ sơ và đồ án theo sinh viên, đợt, kể cả khi ghi đồng thời. |
| 7–10 | Kiểm tra hạn mức khi gửi và khi duyệt, yêu cầu lý do từ chối, giữ lịch sử. Approve tạo Thesis cùng ChatBox và gắn một người hướng dẫn. | Duy nhất hạn mức theo giảng viên và đợt. Dùng transaction và kiểm soát cạnh tranh cho yêu cầu, hạn mức, hồ sơ, đồ án và chat. |
| 11–12 | Chỉ sinh viên và giảng viên của từng phòng có thể đọc, gửi. Không có thao tác xóa. Hết đợt chỉ đọc. | Lấy người gọi từ phiên đã xác thực, kiểm tra quyền cả API và SignalR. Không trả trực tiếp đồ thị entity. |
| 13–19 | Mười hai mốc bắt buộc tăng nghiêm ngặt. Hai kỳ tiến độ chỉ nhận xét, giữ các phiên bản, lấy bản cuối, khóa khi công bố. Có thể nhận xét khi thiếu bài. | Theo dõi và nhắc giảng viên còn thiếu nhận xét kể cả khi không có bài, kiểm tra trước khi đóng hồ sơ. |
| 20–21 | Cần hai nhận xét đã công bố. Báo cáo cuối có tiêu đề, đuôi .pdf, MIME application/pdf và giới hạn mặc định 100 × 1024² byte. | Xác minh nội dung và kích thước tệp thật, kiểm soát truy cập kho tệp. |
| 22–23 | ConfirmEligibility cần báo cáo cuối và khóa phiên bản. Chỉ sau đó mới được chấm và phân công phản biện khác người hướng dẫn. | Xác định người có quyền xác nhận và tiêu chí học vụ cụ thể. |
| 24–28 | Ba người riêng biệt, đủ chủ tịch, thư ký, ủy viên. Không có người hướng dẫn, cho phép phản biện. Cần phản biện công bố. ConflictsWith kiểm tra trùng người và giao khoảng thời gian, cho phép hai lịch liền kề. | Truy vấn mọi hội đồng liên quan, gọi ConflictsWith và chống xếp lịch đồng thời. |
| 29–33 | Điểm decimal từ 0 đến 10 trước khi làm tròn. Mỗi người một phiếu theo vai trò. Cần điểm hướng dẫn, phản biện và đúng ba phiếu hợp lệ. Chỉ đọc kết quả sau khi Admin công bố. | Cấp trọng số cấu hình tin cậy, kiểm tra danh tính người chấm và quyền xem từng đồ án, lọc DTO. |
| 34–35 | Sau công bố chỉ Correct của Admin được thay điểm, bắt buộc lý do và ghi AuditLog. Chặn ghi nghiệp vụ của hồ sơ từ mốc kết thúc kể cả hiệu chỉnh. | Lưu thay đổi cùng nhật ký trong transaction, bảo vệ nhật ký, cấp thời gian máy chủ và chặn cả thao tác tạo mới trong đợt đã đóng. |

Các phương thức nhận DateTimeOffset từ bên gọi. Khóa đăng ký, nộp bài, sửa và công bố nhận xét ngay tại hạn tương ứng. Mốc kết thúc có hiệu lực ngay tại thời điểm đó. Đánh dấu đọc thông báo và quản lý tài khoản độc lập với hồ sơ đợt. Điểm thành phần, trung bình hội đồng và tổng kết làm tròn một chữ số theo AwayFromZero. Tổng dùng trung bình hội đồng đã làm tròn. Trọng số không âm và có tổng đúng 1.

## Các điểm đã rà soát

- Sequence của yêu cầu và Version của bản nộp xác định bản mới nhất kể cả khi trùng thời gian hoặc thứ tự tải thay đổi. Không dùng thứ tự vật lý của bảng.
- Kiểm tra mốc duyệt, nhận xét, nộp cuối, đủ điều kiện, phản biện, ghi và công bố điểm. Ở UC14, DefenseScoreSheet.CanGrade chỉ cho chấm từ giờ kết thúc buổi bảo vệ. Test DefenseCannotBeGradedDuringSession xác nhận việc chặn giữa buổi.
- Kiểm tra lại tài khoản khi quyết định yêu cầu, ghi tiến độ, phản biện và xếp hội đồng. Chat và lịch sử hiệu chỉnh trả bản chụp để lần đọc trước không nhận thêm nội dung sau khi mất quyền.
- Mỗi Score chỉ gắn một Result. Hiệu chỉnh giữ nguyên Id phiếu, ghi giá trị trước và sau, tính lại điểm khi đọc. Không cho phép công bố lần hai để thay trọng số.
- 38 test ban đầu có kiểm tra hành vi. Một số phép thử gộp nhiều điều kiện, ví dụ ghi lại điểm sau công bố cũng trùng phiếu. Đã bổ sung test riêng cho công bố lại, sửa điểm sai, quyền và các biên thời gian.

## Chuẩn bị ánh xạ EF Core và MySQL

Đã kiểm tra tĩnh. Chưa có provider, DbContext, migration hoặc kiểm thử lưu và đọc lại. Domain giữ constructor không công khai cho các kiểu cần gán quan hệ sau khởi tạo và private setter cho dữ liệu lưu. Tham khảo [constructor EF Core](https://learn.microsoft.com/en-us/ef/core/modeling/constructors) và [navigation EF Core](https://learn.microsoft.com/en-us/ef/core/modeling/relationships/navigations).

- Đề xuất TPH riêng cho User, Score và Submission. Dùng Id do Domain tạo. Cấu hình rõ hai quan hệ của bảng Submission với ProgressStage và Thesis theo loại báo cáo.
- Khai báo hai quan hệ riêng cho Chat và ReviewerChat với khóa duy nhất theo đồ án và vai trò. Khai báo một-một Thesis với Result, ReviewAssignment và StudentRound. Ánh xạ các trường riêng như _thesis, _round, _status, _weights, _scores, _history, _messages, _comment và các danh sách qua field access. Bỏ qua thuộc tính suy diễn như PublishedComment, SubmissionDeadline, CommentDeadline, Official, OfficialReport, LatestRequest, Thesis.Status và Score.Type khi dùng discriminator riêng.
- Ánh xạ FileRef, ScoreWeights theo chủ sở hữu. Với Milestone, CommitteeMember và AuditLog cần khóa theo chủ sở hữu và loại mốc, vai trò hoặc mã nhật ký riêng. Tránh dùng riêng thời gian làm khóa. Nạp đủ dữ liệu liên quan trước khi gọi nghiệp vụ, nhất là các điểm, nhận xét và lịch sử.
- Ràng buộc duy nhất theo hồ sơ và Sequence, theo kỳ và Version, theo đồ án và Version báo cáo cuối, theo ResultId, vai trò điểm và người chấm. Đặt khóa riêng cho cặp đợt và người học, đợt và người hướng dẫn. Chống ghi đồng thời ở bước duyệt và sửa điểm.
- Đề xuất lưu thời gian UTC bằng datetime(6) qua converter, quy định cách xử lý độ chính xác dưới micro giây và lưu offset riêng nếu cần. Điểm dùng decimal(3,1), trọng số cần thống nhất độ chính xác trước migration. Kiểm thử lại ranh giới thời gian, thứ tự phiên bản, tính toàn vẹn nhật ký và tải lại từng loại kế thừa bằng provider MySQL được chọn.

## Hợp đồng Domain sau rà soát PR #1

| Nơi dùng | Hợp đồng và điều kiện |
| --- | --- |
| UC01–02 | StudentRound.Register kiểm tra SupervisionQuota.HasRoom và lưu Message tùy chọn. Gửi yêu cầu không giữ chỗ. Approve gọi Assign rồi Reserve, kiểm tra lại trước khi tăng Accepted. Nếu hết chỗ, yêu cầu giữ Pending. |
| UC03, UC10 | Thesis.Chat có từ lúc duyệt. Khi đã gán phản biện, bên UC10 gọi Thesis.OpenReviewerChat(now) trong cùng giao dịch. Phương thức dùng chính Review.Reviewer, gọi lại trả cùng phòng. ChatBox.Read và Send chỉ chấp nhận sinh viên và LecturerId của phòng. |
| UC04–08, UC11 | Đọc ProgressStage.Official và Thesis.OfficialReport theo Version. ReadComment cho người hướng dẫn đọc nháp, sinh viên chỉ thấy bản đã công bố. Dùng PublishedComment để chuyển nhận xét đã công bố sau khi xác thực quyền. Không truyền toàn bộ entity ra API. |
| UC06, UC19 | ThesisRound.GetMilestone(type), Date(type), Milestone.IsPassed(now) và Reschedule(type, newDate, now). Chỉ thay được mốc chưa tới bằng thời điểm tương lai, kiểm tra lại thứ tự trước khi ghi. Đọc lại lịch sau khi sửa để tính nhắc trước 3 ngày và 1 ngày. |

Thứ tự bắt buộc là RegistrationStart → RegistrationEnd → FirstProgress → FirstComment → SecondProgress → SecondComment → FinalReport → PeerReview → Defense → ScoreEntry → Publication → RoundEnd. Giữ hai mốc biên của mô hình cũ ngoài 10 loại mốc trong báo cáo. Defense là mốc cấp đợt, lịch từng phiên dùng Committee.Start và End. Publication không tự công bố điểm, RoundEnd không thay thế quy trình duyệt đóng và lưu trữ.

Khi cấu hình EF Core, lưu MilestoneType theo tên ổn định hoặc chỉ định mã rõ ràng vì giá trị số của một số mốc cũ đã đổi. Nếu đã có dữ liệu thử nghiệm dạng số, phải chuyển đổi trước. Kiểm tra cả thay thế Milestone cùng khóa và nạp lại hai phòng riêng. Tránh tạo trùng phòng trong hai giao dịch đồng thời.

### Việc còn lại trên nhánh riêng

- **Hiếu** phụ trách cập nhật tín chỉ và hạn mức theo cấu hình, tóm tắt và tệp tiến độ, tệp chat, dịch vụ nhắc hạn, State và Observer. Cần tích hợp xác thực người gọi, thời gian máy chủ, giao dịch và kiểm thử cạnh tranh. Các phương thức ghi Domain chưa thể xác thực danh tính thực tế của người gọi.
- **Thuý** phụ trách từ chối bảo vệ kèm lý do, hạn phản biện, tích hợp lời gọi mở phòng, chỉnh sửa hội đồng, chỉ chấm sau buổi bảo vệ, sửa điểm trước hạn, công bố và đóng đợt, hoàn thiện audit. Các mốc dùng chung chưa tự áp đặt các quy tắc này. Cần kiểm thử từ chối chấm trong phiên và khi quá hạn, sửa điểm trước hạn và khóa sau công bố.

## Hai nhóm commit Domain ban đầu

### 1. `feat(domain): model accounts, round schedules and shared validation`

- `backend/ThesisManagement.Domain/Common/Entity.cs`
- `backend/ThesisManagement.Domain/Entities/Accounts.cs`
- `backend/ThesisManagement.Domain/Entities/Communication.cs`
- `backend/ThesisManagement.Domain/Entities/ThesisRound.cs`
- `backend/ThesisManagement.Domain/Enums/DomainEnums.cs`
- `backend/ThesisManagement.Domain/ValueObjects/FileRef.cs`
- `backend/ThesisManagement.Domain/ValueObjects/ScoreWeights.cs`
- `backend/ThesisManagement.UnitTests/RoundAndAccountTests.cs`
- `backend/ThesisManagement.Domain/Class1.cs` (xóa)
- `backend/ThesisManagement.UnitTests/UnitTest1.cs` (xóa)

Mốc này đã build trong bản sao tạm và qua 6 test. Các tệp mẫu được xóa cùng các kiểu và test đầu tiên thay thế chúng.

### 2. `feat(domain): enforce thesis lifecycle from registration to audited results`

- `backend/ThesisManagement.Domain/Entities/ChatBox.cs`
- `backend/ThesisManagement.Domain/Entities/Committee.cs`
- `backend/ThesisManagement.Domain/Entities/Registration.cs`
- `backend/ThesisManagement.Domain/Entities/Reports.cs`
- `backend/ThesisManagement.Domain/Entities/Result.cs`
- `backend/ThesisManagement.Domain/Entities/ReviewAssignment.cs`
- `backend/ThesisManagement.Domain/Entities/Score.cs`
- `backend/ThesisManagement.Domain/Entities/Thesis.cs`
- `backend/ThesisManagement.UnitTests/DomainTests.cs`
- `docs/domain-implementation.md`

Thesis, StudentRound, ChatBox, ProgressStage và Result tham chiếu trực tiếp lẫn nhau. Giữ chung nhóm để tránh mốc trung gian thiếu kiểu. Ở mốc ban đầu có 61 test Domain. Thay đổi có sẵn trong .gitignore nằm ngoài hai nhóm.

## Kiểm thử

Chạy `dotnet build` và `dotnet test --no-build` trong backend. Có 80 ca Domain, gồm 74 ca trong DomainTests và 6 trong RoundAndAccountTests. Các phương thức Theory chạy nhiều bộ dữ liệu. Test mẫu IntegrationTests tính riêng. Hai nhóm commit ban đầu được giữ trong lịch sử trước đợt rà soát.


### DomainTests.cs

- `DefaultLimitAcceptsEight`
- `ExcessCreditsBlockRegistration`
- `CustomCreditLimitApplies`
- `RegistrationOutsideWindowRejected`
- `PendingRequestBlocksAnother`
- `BlankReasonLeavesPending`
- `RejectedStudentCanRetry`
- `ApprovalCreatesSingleThesis`
- `ApprovalRechecksLastPlaceWithoutLosingPendingRequest`
- `FullQuotaRejectsRegistrationWithoutBlockingOtherLecturers`
- `ChatExcludesOutsiders`
- `ClosedChatRetainsMessages`
- `LateProgressRejected`
- `LatestProgressIsOfficial`
- `PublishedCommentLocksSubmissionAndText`
- `OnePublishedCommentIsInsufficient`
- `MissingProgressStillAllowsEvaluation`
- `InvalidReplacementPreservesOfficialReport`
- `FinalRequiresTitleAndPdf`
- `LateFinalRejected`
- `EligibilityRequiredForReview`
- `SupervisorCannotReview`
- `DraftReviewBlocksScheduling`
- `SupervisorCannotSitOnPanel`
- `DuplicateMemberRejected`
- `IncompletePanelRejected`
- `OverlappingPanelsConflictButAdjacentDoNot`
- `ScoresValidatedBeforeRounding`
- `ReplaceableReportCannotBeGraded`
- `OutsiderCannotSupplyThirdDefenseScore`
- `TwoSheetsCannotPublish`
- `CompleteScoresHiddenUntilPublication`
- `ReviewerCanAlsoGradeDefense`
- `CorrectionRequiresAudit`
- `RoundEndLocksCorrections`
- `RoundEndLocksPendingDecisionsAndComments`
- `WrongRoundCannotConsumeQuota`
- `ZeroQuotaBlocksRegistration`
- `DisabledLecturerCannotDecide`
- `RetryCannotPredateRejection`
- `ApprovalSetsEarliestActivityTime`
- `ChatSnapshotDoesNotLeakFutureMessages`
- `SameInstantSubmissionsHaveDistinctVersions`
- `CommentPublicationCannotPredateDraft`
- `FinalCannotPredatePublishedComments`
- `CustomPdfLimitAndExtensionAreEnforced`
- `ReviewLockedAfterPublication`
- `DuplicateRolesWithDistinctLecturersRejected`
- `DisabledPanelMemberBlocksScheduling`
- `DefenseScoreRejectsBeforeStartAndAcceptsAfterEnd`
- `WrongExaminerCannotGrade`
- `PublicationCannotPredateLastScore`
- `RepublishingCannotReplaceWeights`
- `InvalidCorrectionsLeaveResultAndHistoryIntact`
- `DefenseCorrectionRecalculatesRoundedMeanAndTotal`
- `DisabledParticipantCannotModifyProgress`
- `RegistrationClosesAtDeadline`
- `SubmissionClosesBeforeCommentWindowEnds`
- `CommentDeadlineLocksDraftAndPublication`
- `FinalDeadlineLocksTitleAndFile`
- `ExistingStageUsesRescheduledDeadline`
- `InvalidChangesDoNotOverwriteSchedule`
- `MissingSharedDeadlineRejected`
- `OnlySupervisorCanReadDraftUntilPublication`
- `PublicationWithoutCommentDoesNotLockStage`
- `ReviewerChatRequiresAssignmentAndCannotBeBackdated`
- `SupervisorAndReviewerChatsRemainPrivateAndSeparate`

### RoundAndAccountTests.cs

- `DisabledAdminCannotIssueAccounts`
- `DuplicateDeadlineRejected`
- `WeightSumMustBeOne`
- `OnlyRecipientCanAcknowledgeOnce`
- `RoundRequiresBothProgressDeadlines`
- `RoundRejectsNegativeCreditLimit`
