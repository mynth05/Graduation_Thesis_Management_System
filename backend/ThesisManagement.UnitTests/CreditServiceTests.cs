using ThesisManagement.Application.Rounds;
using ThesisManagement.Domain.Enums;

namespace ThesisManagement.UnitTests;

public sealed class CreditServiceTests
{
    private const string Header = "StudentCode,RemainingCredits\n";
    private readonly RoundFixture _data = new();
    private CreditService Credits => new(_data, _data, _data, new CsvCreditFileReader());

    [Fact]
    public async Task ImportThenOpenAndRecheckUsingConfiguredThreshold()
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        using var file = new StringReader(Header + "\"001\",6\n002,7");
        var result = await Credits.ImportAsync(dto.Id, file);
        Assert.Empty(result.Errors);
        Assert.Empty(result.MissingCredits);
        Assert.Equal(2, result.Updated);
        Assert.Equal(RoundStatus.Open, (await _data.Service.OpenAsync(dto.Id)).Status);
        Assert.True((await _data.Checker.CheckAsync(dto.Id, _data.First.Id)).IsEligible);
        Assert.Equal(EligibilityStatus.ExcessCredits, (await _data.Checker.CheckAsync(dto.Id, _data.Second.Id)).Status);
        var update = await Credits.UpdateAsync(dto.Id, _data.Second.Id, 6);
        Assert.True(update.IsEligible);
        Assert.Equal(RoundAction.CreditsUpdated, _data.Changes.Last().Action);
        _data.User = _data.Second;
        Assert.Equal(update, await _data.Checker.CheckAsync(dto.Id, _data.Second.Id));
    }

    [Fact]
    public async Task PartialImportReportsMissingStudentsAndKeepsPriorCredits()
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        using var first = new StringReader(Header + "001,0");
        var result = await Credits.ImportAsync(dto.Id, first);
        Assert.Equal("002", Assert.Single(result.MissingCredits).StudentCode);
        using var second = new StringReader(Header + "002,6");
        Assert.Empty((await Credits.ImportAsync(dto.Id, second)).MissingCredits);
        Assert.Equal(0, (await _data.Checker.CheckAsync(dto.Id, _data.First.Id)).RemainingCredits);
    }

    [Fact]
    public async Task InvalidBatchReportsEachLineAndPreservesExistingData()
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        await Credits.UpdateAsync(dto.Id, _data.First.Id, 9);
        using var file = new StringReader(Header + "001,1\n999,3\n002,-2\n001,4\n002,3.5");
        var result = await Credits.ImportAsync(dto.Id, file);
        Assert.Equal(0, result.Updated);
        Assert.Equal(new long[] { 3, 4, 5, 6 }, result.Errors.Select(e => e.Line));
        Assert.Equal(9, (await _data.Checker.CheckAsync(dto.Id, _data.First.Id)).RemainingCredits);
        Assert.Equal(2, _data.Changes.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData(Header)]
    [InlineData("Code,Count\n001,3")]
    [InlineData(Header + "001,2,3")]
    [InlineData(Header + "001,2147483648")]
    [InlineData(Header + ",0")]
    public async Task InvalidInputDoesNotSave(string csv)
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        using var file = new StringReader(csv);
        var result = await Credits.ImportAsync(dto.Id, file);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(2, result.MissingCredits.Count);
        Assert.Single(_data.Changes);
    }

    [Fact]
    public async Task BlankLinesAndMalformedQuotesKeepPhysicalLineNumbers()
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        using var file = new StringReader(Header + "\n001,4\n\"002,2\n\n999,0");
        var result = await Credits.ImportAsync(dto.Id, file);
        Assert.Equal(new long[] { 4, 6 }, result.Errors.Select(e => e.Line));
        Assert.Equal(0, result.Updated);
        Assert.Single(_data.Changes);
    }

    [Fact]
    public async Task StudentCannotModifyCredits()
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        _data.User = _data.First;
        using var file = new StringReader(Header + "001,1");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Credits.ImportAsync(dto.Id, file));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Credits.UpdateAsync(dto.Id, _data.First.Id, 0));
        Assert.Single(_data.Changes);
    }

    [Fact]
    public async Task ClosedRoundRefusesImport()
    {
        var dto = await _data.Service.CreateAsync(_data.Request);
        _data.Now = dto.Milestones.Single(m => m.Type == MilestoneType.RoundEnd).At;
        using var file = new StringReader(Header + "001,1");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Credits.ImportAsync(dto.Id, file));
        Assert.Single(_data.Changes);
    }
}
