using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Writer;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;

namespace ThesisManagement.Infrastructure.Persistence;

public static class DemoReport
{
    // Số 0 dành cho báo cáo cuối, 1 và 2 cho hai lần nộp tiến độ.
    public static async Task<byte[]> BuildAsync(string studentName, string supervisorName, string name, int stageNumber)
    {
        if (stageNumber is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(stageNumber));
        var pdf = new PdfDocumentBuilder();
        var page = pdf.AddPage(PageSize.A4);
        var fontPath = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf"),
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
        }.FirstOrDefault(File.Exists);
        var font = fontPath is null ? pdf.AddStandard14Font(Standard14Font.Helvetica)
            : pdf.AddTrueTypeFont(await File.ReadAllBytesAsync(fontPath));
        void Line(string text, int y, int size = 12)
        {
            if (fontPath is null)
                text = new string(text.Replace('đ', 'd').Replace('Đ', 'D')
                    .Normalize(System.Text.NormalizationForm.FormD).Where(c => c < 128).ToArray());
            page.AddText(text, size, new PdfPoint(48, y), font);
        }

        Line("ĐẠI HỌC BÁCH KHOA HÀ NỘI     /     TÀI LIỆU MINH HỌA", 780, 11);
        Line(stageNumber == 0 ? "Báo cáo cuối cùng" : $"Báo cáo tiến độ lần {stageNumber}", 710, 24);
        Line("Hệ thống quản lý thư viện số", 670, 18);
        Line($"Sinh viên: {studentName}", 620);
        Line($"Giảng viên hướng dẫn: {supervisorName}", 594);
        Line($"Đợt: {name}", 568);
        Line("Nội dung thực hiện", 500, 16);
        var summary = stageNumber switch
        {
            1 => "Phân tích luồng mượn, trả sách và thiết kế dữ liệu độc giả, sách, phiếu mượn.",
            2 => "Cài đặt tra cứu, ghi nhận mượn trả và kiểm tra điều kiện còn sách.",
            _ => "Hoàn thiện quy trình mượn trả, tra cứu sách và theo dõi các phiếu quá hạn."
        };
        Line(summary, 460);
        Line("Tình huống kiểm tra", 390, 16);
        Line("Khi bản sách cuối đã được mượn, yêu cầu tiếp theo phải bị từ chối.", 350);
        Line("Khi sách được trả, số bản khả dụng tăng một và phiếu cũ được đóng.", 325);
        Line("Dữ liệu mô phỏng phục vụ trình diễn phần mềm.", 60, 10);
        return pdf.Build();
    }
}
