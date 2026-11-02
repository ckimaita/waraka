using App.Core.Calendar;
using App.Core.Library;
using App.Data.Repositories;
using App.Mail.Rendering;

namespace App.Mail.Library;

public sealed class LibraryExtractionWorker(ExtractionRepository repository, ICalendarDocumentCodec calendar, SafeMessageRenderer sanitizer) : ILibraryExtractionWorker
{
    private readonly Lazy<IExtractor> engine = new(() => new VersionedLibraryExtractor(calendar));
    public Task<IReadOnlyList<LibraryWorkItem>> FindPendingAsync(long accountId, CancellationToken token = default) => Task.Run(async () =>
    {
        var extractor = engine.Value;
        await repository.RegisterAsync(extractor.Id, extractor.Version, token);
        return await repository.PendingAsync(accountId, extractor.Id, extractor.Version, token);
    }, token);
    public Task ProcessAsync(LibraryWorkItem work, CancellationToken token = default) => Task.Run(async () =>
    {
        var extractor = engine.Value;
        if (work.Extractor != extractor.Id || work.Version != extractor.Version) return;
        var snapshot = await repository.SnapshotAsync(work, token);
        if (snapshot is null) return;
        ExtractionBatch batch; var status = "complete";
        try
        {
            if (snapshot.DataStatus == "limited") throw new ExtractionLimitException();
            var parsed = LibraryMessageParser.Prepare(snapshot.Parsed, snapshot.Html, sanitizer, snapshot.DataStatus == "unknown");
            batch = extractor.Extract(parsed, token);
        }
        catch (ExtractionLimitException) { batch = new([], ["limit"]); status = "limited"; }
        await repository.CommitAsync(snapshot, batch, status, token);
    }, token);
}
