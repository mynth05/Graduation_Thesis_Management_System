using ThesisManagement.Domain.Entities;

namespace ThesisManagement.Application.Rounds;

public sealed record CreditImportResult(int Updated, IReadOnlyList<CreditError> Errors,
    IReadOnlyList<EligibilityDto> MissingCredits);

public sealed class CreditService(IThesisRoundRepository repository, ICurrentUser current,
    TimeProvider clock, ICreditFileReader reader)
{
    public async Task<EligibilityDto> UpdateAsync(Guid roundId, Guid studentId, int credits,
        CancellationToken cancellationToken = default)
    {
        var admin = RoundAccess.Admin(current);
        var round = await repository.RequireAsync(roundId, cancellationToken);
        var entry = RoundAccess.Enrollment(round, studentId);
        var previous = entry.RemainingCredits;
        var now = clock.GetUtcNow();
        entry.UpdateCredits(credits, now);
        await repository.SaveAsync(round, new(roundId, admin.Id, RoundAction.CreditsUpdated, now,
            $"{studentId}: {previous} -> {credits}"), cancellationToken);
        return EligibilityChecker.Describe(entry);
    }

    public async Task<CreditImportResult> ImportAsync(Guid roundId, TextReader input,
        CancellationToken cancellationToken = default)
    {
        var admin = RoundAccess.Admin(current);
        var round = await repository.RequireAsync(roundId, cancellationToken);
        var file = reader.Read(input, cancellationToken);
        var entries = round.Enrollments.ToDictionary(e => e.Student.StudentCode, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var errors = file.Errors.ToList();
        foreach (var row in file.Rows)
        {
            if (!entries.ContainsKey(row.StudentCode))
                errors.Add(new(row.Line, "Mã sinh viên không thuộc đợt."));
            else if (!seen.Add(row.StudentCode))
                errors.Add(new(row.Line, "Mã sinh viên lặp lại trong tệp."));
            else if (row.RemainingCredits < 0)
                errors.Add(new(row.Line, "Số tín chỉ không được âm."));
        }

        if (errors.Count > 0)
            return new(0, errors.OrderBy(e => e.Line).ToArray(), Missing(round));

        cancellationToken.ThrowIfCancellationRequested();
        var now = clock.GetUtcNow();
        foreach (var row in file.Rows)
            entries[row.StudentCode].UpdateCredits(row.RemainingCredits, now);
        await repository.SaveAsync(round, new(roundId, admin.Id, RoundAction.CreditsImported, now,
            $"Rows: {file.Rows.Count}"), cancellationToken);
        return new(file.Rows.Count, [], Missing(round));
    }

    private static EligibilityDto[] Missing(ThesisRound round) =>
        round.Enrollments.Where(e => e.RemainingCredits is null).Select(EligibilityChecker.Describe).ToArray();
}
