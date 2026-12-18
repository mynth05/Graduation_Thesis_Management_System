using System.Globalization;
using Microsoft.VisualBasic.FileIO;

namespace ThesisManagement.Application.Rounds;

public sealed record CreditRow(long Line, string StudentCode, int RemainingCredits);
public sealed record CreditError(long Line, string Message);
public sealed record CreditFile(IReadOnlyList<CreditRow> Rows, IReadOnlyList<CreditError> Errors);

public interface ICreditFileReader
{
    CreditFile Read(TextReader input, CancellationToken cancellationToken);
}

public sealed class CsvCreditFileReader : ICreditFileReader
{
    public CreditFile Read(TextReader input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var rows = new List<CreditRow>();
        var errors = new List<CreditError>();
        var header = true;
        long line = 0;
        while (input.ReadLine() is { } raw)
        {
            cancellationToken.ThrowIfCancellationRequested();
            line++;
            if (string.IsNullOrWhiteSpace(raw)) continue;
            using var source = new StringReader(raw);
            using var parser = new TextFieldParser(source);
            parser.SetDelimiters(",");
            parser.HasFieldsEnclosedInQuotes = true;
            string[]? fields;
            try
            {
                fields = parser.ReadFields();
            }
            catch (MalformedLineException)
            {
                errors.Add(new(line, "Dòng CSV sai định dạng."));
                if (header) return new(rows, errors);
                continue;
            }

            if (header)
            {
                if (fields is not [var code, var credits] ||
                    !code.TrimStart('\uFEFF').Equals("StudentCode", StringComparison.OrdinalIgnoreCase) ||
                    !credits.Equals("RemainingCredits", StringComparison.OrdinalIgnoreCase))
                    return new(rows, [new(line, "Cần tiêu đề StudentCode,RemainingCredits.")]);
                header = false;
                continue;
            }

            if (fields is not [var studentCode, var text] || string.IsNullOrWhiteSpace(studentCode) ||
                !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
            {
                errors.Add(new(line, "Cần mã sinh viên và số tín chỉ nguyên không âm."));
                continue;
            }
            rows.Add(new(line, studentCode.Trim(), count));
        }

        if (rows.Count == 0 && errors.Count == 0)
            errors.Add(new(1, "Tệp không có dữ liệu tín chỉ."));
        return new(rows, errors);
    }
}
