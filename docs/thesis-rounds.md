# Quản lý đợt và kiểm tra điều kiện làm đồ án

> Ghi chép trong quá trình phát triển, giữ lại để tham khảo. Hiện trạng cuối cùng xem ở [README](../README.md) và báo cáo.

Phạm vi gồm UC19 và UC21 của Hiếu, theo đặc tả trong báo cáo OOP và [phân công](Phân%20công%20công%20việc.md). Xem thêm [mô hình nền tảng](domain-implementation.md).

## Luồng quản trị

1. `ThesisRoundService.CreateAsync` nhận tên, năm học và 12 mốc. `IRoundRoster` cung cấp sinh viên và giảng viên thuộc phạm vi quản trị của khoa trong năm học đó. Đợt nháp có một hồ sơ cho mỗi sinh viên và hạn mức mặc định cho từng giảng viên.
2. `CreditService.ImportAsync` kiểm tra toàn bộ tệp trước khi cập nhật. Có lỗi thì trả danh sách dòng lỗi, không lưu lô. `UpdateAsync` sửa tín chỉ của một sinh viên. Cả hai đi qua `StudentRound.UpdateCredits` để tính lại điều kiện. Những người không có trong tệp giữ dữ liệu trước đó.
3. `ThesisRoundService.SetQuotaAsync` thay đổi hạn mức của một giảng viên. Hạn mức không âm, không thấp hơn số đã nhận. `RescheduleAsync` chỉ thay mốc tương lai theo thứ tự tăng nghiêm ngặt.
4. `OpenAsync` mở đợt trước khi hết đăng ký. Cần có hạn mức và dữ liệu tín chỉ. Đợt mở sớm vẫn phải chờ mốc bắt đầu đăng ký. `RoundStatus.Ended` phản ánh thời gian, không thay cho lưu trữ và đóng đợt thuộc UC20.
5. `EligibilityChecker.CheckAsync` cho sinh viên xem chính mình và quản trị xem từng hồ sơ. `ListAsync` dành cho quản trị. Khi hồ sơ đang chờ thay đổi từ đủ sang không đủ điều kiện, hệ thống chặn duyệt và giữ yêu cầu đang chờ.

## Dữ liệu tín chỉ

Báo cáo chưa chỉ định định dạng tệp. Bộ đọc CSV đầu tiên nhận hai cột sau, mỗi bản ghi một dòng. Mã sinh viên là chuỗi giữ số 0 ở đầu. Dòng trắng được bỏ qua nhưng vẫn tính khi báo số dòng lỗi.

```csv
StudentCode,RemainingCredits
001,8
002,10
```

Không có tín chỉ trong hồ sơ khác với 0 tín chỉ. `MissingCredits` chặn đăng ký, `CreditImportResult.MissingCredits` và `EligibilityDto.NeedsCreditData` báo quản trị bổ sung. Hồ sơ có dữ liệu dùng ngưỡng riêng của đợt, mặc định 8 và tính cả giá trị bằng ngưỡng. Mã không có trong danh sách của đợt là lỗi nhập liệu.

## Hợp đồng tích hợp

- `IRoundSchedule.GetAsync` trả `RoundDto` cho quản trị hoặc thành viên của đợt. Thuý có thể tra `MilestoneDto.Type` theo PeerReview, Defense, ScoreEntry và Publication. Thời điểm kết thúc từng phiên vẫn lấy từ Committee.End. Không thêm nghiệp vụ chấm điểm vào dịch vụ lịch.
- `IEligibilityChecker` dùng cho UC01 và UC19. Trạng thái được tính và lưu ngay khi tạo hoặc cập nhật hồ sơ, truy vấn chỉ đọc. `ICurrentUser` phải lấy danh tính từ phiên đã xác thực. `TimeProvider` cấp thời gian UTC.
- `RoundOptions` cần được cấp từ cấu hình khi tích hợp API. Hạn mức mặc định là tham số bắt buộc. `ICreditFileReader` cho phép thay bộ đọc nếu nhóm chọn định dạng khác.
- `IThesisRoundRepository.FindAsync` phải tải đủ lịch, hồ sơ, sinh viên, hạn mức và giảng viên. `SaveAsync` phải lưu thay đổi và `RoundChange` trong cùng giao dịch, kiểm tra phiên bản đồng thời và hủy phiên làm việc nếu lưu thất bại. Đặt khóa duy nhất theo cặp đợt và sinh viên, đợt và giảng viên. Cấu hình cột tín chỉ cho phép null và lưu Eligibility.
- `ThesisRound` yêu cầu năm học. Tạo hồ sơ và hạn mức qua `Enroll` và `SetQuota`, không khởi tạo trực tiếp StudentRound hoặc SupervisionQuota.

## Kiểm chứng

Sau PR #1 có 80 ca Domain. Nhánh này thêm 6 ca Domain, 5 ca RoundServiceTests và 12 ca CreditServiceTests. Tổng 103 ca nghiệp vụ. Chạy `dotnet build` và `dotnet test` trong backend. Các service dùng kho dữ liệu giả lập và thời gian cố định trong test. Chưa có adapter MySQL, Identity, gửi thông báo chủ động, API hoặc giao diện.
