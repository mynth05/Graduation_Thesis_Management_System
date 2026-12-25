using System.Text;

namespace ThesisManagement.Application.Statistics;

// Bước 3: xuất số liệu ra CSV mở được bằng Excel (UTF-8 có BOM).
public static class StatisticsCsv
{
    public static byte[] Write(RoundStatisticsDto data)
    {
        var text = new StringBuilder();
        void Row(params object[] cells) => text.AppendJoin(',', cells.Select(Cell)).Append("\r\n");

        Row("Đợt", data.Name);
        Row("Năm học", data.AcademicYear);
        Row("Trạng thái", data.ArchivedAt is null ? "Chưa lưu trữ" : "Đã lưu trữ");
        Row("Số sinh viên", data.Students);
        Row("Đủ điều kiện", data.Eligible);
        Row("Đã có giảng viên hướng dẫn", data.Supervised);
        for (var i = 0; i < data.Stages.Count; i++)
        {
            Row($"Đợt {i + 1}: đã nộp", data.Stages[i].Submitted);
            Row($"Đợt {i + 1}: chưa nộp", data.Stages[i].NotSubmitted);
            Row($"Đợt {i + 1}: nhận xét quá hạn", data.Stages[i].LateComments);
        }
        Row("Đã nộp báo cáo cuối", data.FinalSubmitted);
        Row("Đủ điều kiện bảo vệ", data.DefenseEligible);
        Row("Bị từ chối bảo vệ (0 điểm)", data.Refused);
        Row("Đã công bố kết quả", data.Published);
        Row("Điểm trung bình", data.AverageScore);
        text.Append("\r\n");
        Row("Giảng viên", "Số sinh viên", "Hạn mức");
        foreach (var lecturer in data.Lecturers) Row(lecturer.Name, lecturer.Students, lecturer.Capacity);
        text.Append("\r\n");
        Row("Khoảng điểm", "Số đồ án");
        foreach (var band in data.Scores) Row(band.Label, band.Count);
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static string Cell(object value)
    {
        var text = FormattableString.Invariant($"{value}");
        // Excel coi ô bắt đầu bằng các ký tự này là công thức.
        if (value is string && text.Length > 0 && "=+-@\t\r".Contains(text[0])) text = "'" + text;
        return text.IndexOfAny([',', '"', '\r', '\n']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
    }
}