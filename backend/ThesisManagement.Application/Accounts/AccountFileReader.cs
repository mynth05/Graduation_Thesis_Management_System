using Microsoft.VisualBasic.FileIO;

namespace ThesisManagement.Application.Accounts;

// Đọc tệp CSV của phòng đào tạo: FullName,Code,Email,Type,Department.
public static class AccountFileReader
{
    private static readonly string[] Header = ["FullName", "Code", "Email", "Type", "Department"];

    public static AccountFile Read(TextReader input, int maxRows, CancellationToken token)
    {
        var rows = new List<AccountRow>();
        var errors = new List<AccountError>();
        var header = true;
        long line = 0;
        while (input.ReadLine() is { } raw)
        {
            token.ThrowIfCancellationRequested();
            line++;
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var fields = Split(raw);
            if (header)
            {
                if (fields is null || !fields.Select(f => f.TrimStart('\uFEFF'))
                        .SequenceEqual(Header, StringComparer.OrdinalIgnoreCase))
                    return new([], [new(line, $"Cần tiêu đề {string.Join(",", Header)}.")]);
                header = false;
                continue;
            }

            // Vượt giới hạn thì từ chối cả tệp, chưa tài khoản nào được tạo.
            if (rows.Count + errors.Count >= maxRows)
                throw new AccountException($"Tệp vượt quá {maxRows} dòng dữ liệu.");
            if (fields is not [var name, var code, var email, var type, var department])
                errors.Add(new(line, "Dòng CSV cần đúng 5 cột."));
            else if (Kind(type) is not { } kind)
                errors.Add(new(line, "Loại tài khoản phải là Student hoặc Lecturer."));
            else
                rows.Add(new(line, new AccountInput(name, code, email, kind, department)));
        }

        if (rows.Count == 0 && errors.Count == 0) errors.Add(new(1, "Tệp không có dữ liệu tài khoản."));
        return new(rows, errors);
    }

    private static AccountKind? Kind(string text) => text.Trim().ToLowerInvariant() switch
    {
        "student" => AccountKind.Student,
        "lecturer" => AccountKind.Lecturer,
        _ => null
    };

    private static string[]? Split(string raw)
    {
        using var parser = new TextFieldParser(new StringReader(raw)) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        try { return parser.ReadFields(); }
        catch (MalformedLineException) { return null; }
    }
}