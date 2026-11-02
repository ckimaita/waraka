namespace App.IntegrationTests;

public sealed class LibraryExtractionSpikeTests
{
    [Fact]
    public void SeparateStructuredBlocksAndPreCapturedCultureArePreserved()
    {
        var input = new App.Core.Library.ParsedLibraryMessage(1, 1, null, null, null, null, "", "", [
            new("jsonld", "{\"@context\":\"https://schema.org\",\"@type\":\"Invoice\",\"totalPaymentDue\":{\"price\":\"10.20\",\"priceCurrency\":\"USD\"}}", "jsonld:0"),
            new("jsonld", "{\"@context\":\"https://schema.org\",\"@type\":\"Invoice\",\"totalPaymentDue\":{\"price\":\"20.30\",\"priceCurrency\":\"USD\"}}", "jsonld:1")], [], DocumentCulture: "fr");
        var prepared = App.Mail.Library.LibraryMessageParser.Prepare(input, "<p>Receipt</p>", new App.Mail.Rendering.SafeMessageRenderer(), false);
        Assert.Equal("fr", prepared.DocumentCulture);
        Assert.Equal(2, prepared.StructuredData.Count);
        var batch = new App.Mail.Library.VersionedLibraryExtractor(new App.Calendar.CalendarDocumentCodec()).Extract(prepared);
        Assert.Equal(2, batch.Items.Count(i => i.Kind == App.Core.Library.LibraryKind.Receipt));
    }

    [Fact]
    public async Task WorkerProcessesLocalBodyAndDoesNotRescheduleCompletedRun()
    {
        var path = Path.Combine(Path.GetTempPath(), "waraka-library-worker-" + Guid.NewGuid().ToString("N") + ".db");
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        App.Data.DependencyInjection.AddMailtreeData(services, path);
        using var provider = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);
        T Get<T>() where T : notnull => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<T>(provider);
        try
        {
            await Get<App.Data.Sqlite.SqliteDatabase>().InitializeAsync();
            await using (var c = await Get<App.Data.Sqlite.SqliteConnectionFactory>().OpenAsync())
            {
                await using var cmd = c.CreateCommand(); cmd.CommandText = "INSERT INTO accounts(id,display_name,kind,email,config_json,secret_ref,sync_policy_json,created_utc) VALUES(1,'Synthetic','imap','synthetic@example.test','{}','ref','{}',0); INSERT INTO folders(id,account_id,server_path) VALUES(1,1,'INBOX'); INSERT INTO messages(id,folder_id,smime_state) VALUES(1,1,'None');"; await cmd.ExecuteNonQueryAsync();
            }
            await Get<App.Data.Repositories.MailReadRepository>().SaveBodyAsync(1, "Verification code: 123456", null, null, null);
            var worker = new App.Mail.Library.LibraryExtractionWorker(Get<App.Data.Repositories.ExtractionRepository>(), new App.Calendar.CalendarDocumentCodec(), new App.Mail.Rendering.SafeMessageRenderer());
            var work = Assert.Single(await worker.FindPendingAsync(1));
            await worker.ProcessAsync(work);
            Assert.Empty(await worker.FindPendingAsync(1));
            await using var connection = await Get<App.Data.Sqlite.SqliteConnectionFactory>().OpenAsync();
            await using var check = connection.CreateCommand(); check.CommandText = "SELECT count(*) FROM extractions WHERE kind=1 AND base_payload IS NOT NULL";
            Assert.Equal(1L, await check.ExecuteScalarAsync());
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); File.Delete(path); }
    }

    [Fact]
    public async Task SyntheticFieldsRerunsBudgetsNoFetchAndUserStateProofPass()
    {
        var result = await App.LibrarySpike.LibrarySpikeHarness.RunAsync(Path.Combine(AppContext.BaseDirectory, "library-spike-corpus.json")); Assert.True(result.Passed, result.Report);
    }
}
