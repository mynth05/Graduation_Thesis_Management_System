using ThesisManagement.Infrastructure.Persistence;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ThesisManagement.IntegrationTests;

public sealed class DemoReportTests
{
    [Theory]
    [InlineData(0, "qua han")]
    [InlineData(1, "doc gia")]
    [InlineData(2, "tra cuu")]
    public async Task GeneratedPdfContainsTheCorrectReport(int stage, string expected)
    {
        var bytes = await DemoReport.BuildAsync("Sinh vien A", "Giang vien B", "2026-2027", stage);
        using var pdf = PdfDocument.Open(bytes);
        var text = ContentOrderTextExtractor.GetText(Assert.Single(pdf.GetPages()));
        var normalized = new string(text.Replace('đ', 'd').Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => c < 128).ToArray());
        Assert.Contains("Sinh vien A", normalized);
        Assert.Contains("Giang vien B", normalized);
        Assert.Contains("2026-2027", normalized);
        Assert.Contains(expected, normalized);
    }
}
