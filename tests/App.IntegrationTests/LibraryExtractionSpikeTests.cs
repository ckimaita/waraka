namespace App.IntegrationTests;

public sealed class LibraryExtractionSpikeTests
{
    [Fact]
    public async Task SyntheticFieldsRerunsBudgetsNoFetchAndUserStateProofPass()
    {
        var result = await App.LibrarySpike.LibrarySpikeHarness.RunAsync(Path.Combine(AppContext.BaseDirectory, "library-spike-corpus.json")); Assert.True(result.Passed, result.Report);
    }
}
