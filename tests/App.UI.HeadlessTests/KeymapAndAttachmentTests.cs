using App.Core.Mail;
using App.UI.Attachments;
using App.UI.Commands;
using Avalonia.Input;

namespace App.UI.HeadlessTests;

public sealed class KeymapAndAttachmentTests
{
    [Fact]
    public async Task CustomKeymapFailurePreservesFileAndUsesDefaultsWithoutStealingCut()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "invalid-json");
            var registry = new CommandRegistry(); using var stream = typeof(KeymapRuntime).Assembly.GetManifestResourceStream("App.UI.Commands.default-keymap.json")!;
            using var document = await System.Text.Json.JsonDocument.ParseAsync(stream);
            foreach (var id in document.RootElement.EnumerateArray().SelectMany(m => m.GetProperty("bindings").EnumerateArray()).Select(b => b.GetProperty("commandId").GetString()!).Distinct()) registry.Register(new(id, "CommandHelp", "main"));
            var runtime = new KeymapRuntime(registry, path); await runtime.LoadAsync();
            Assert.Equal("KeymapInvalid", runtime.ErrorKey); Assert.Equal("invalid-json", await File.ReadAllTextAsync(path));
            Assert.Null(runtime.Resolve(new KeyEventArgs { Key = Key.X, KeyModifiers = KeyModifiers.Control }, "compose", true));
            Assert.Equal("compose.send", runtime.Resolve(new KeyEventArgs { Key = Key.Enter, KeyModifiers = KeyModifiers.Control }, "compose", true));
            Assert.Equal("att.view.grid", runtime.Resolve(new KeyEventArgs { Key = Key.G }, "attachments", false));
            Assert.Null(runtime.Resolve(new KeyEventArgs { Key = Key.G }, "attachments", true));
        }
        finally { File.Delete(path); }
    }
    [Fact]
    public async Task AttachmentViewsKeepFiltersAndPagingBoundedAndNeverOpenAutomatically()
    {
        var service = new Files(); var model = new AttachmentsViewModel(service) { Search = "report", Pdf = true, DirectionIndex = 1, Sender = "a@example.test" };
        await model.LoadAsync(); Assert.Single(model.Rows); Assert.Equal(0, service.Copies);
        Assert.Equal("report", service.Query!.Search); Assert.Null(service.Query.Direction); Assert.Equal("pdf", Assert.Single(service.Query.Types!));
        await model.NextAsync(); Assert.Equal(100, service.Query.Offset);
        await model.ChangeViewAsync("sender"); Assert.True(model.IsGrouped); Assert.True(service.Query.BySender); Assert.Single(model.Groups);
        await model.ChangeViewAsync("grid"); Assert.True(model.IsGrid); Assert.False(model.IsGrouped);
        model.Selected = model.Rows[0]; using var destination = new MemoryStream(); await model.ExportAsync(destination); Assert.Equal(1, service.Copies);
    }
    [Fact]
    public async Task GlobalAttachmentBrowsingIgnoresLegacyDirectionAndMessageScopeStaysExplicit()
    {
        var service = new Files(); var model = new AttachmentsViewModel(service) { DirectionIndex = 2 }; await model.LoadAsync(); Assert.Null(service.Query!.Direction); Assert.Null(service.Query.MessageId);
        await model.ShowMessageAsync("sent-message"); Assert.Equal("sent-message", service.Query.MessageId); model.Selected = Assert.Single(model.Rows); await model.LoadAsync(); Assert.NotNull(model.Selected);
        await model.ClearMessageFilterAsync(); Assert.Null(service.Query.MessageId);
    }
    private sealed class Files : IAttachmentService
    {
        public AttachmentQuery? Query; public int Copies;
        public Task<AttachmentPage> QueryAsync(AttachmentQuery query, CancellationToken token = default) { Query = query; return Task.FromResult(new AttachmentPage([new(1, "2", "3", "report.pdf", "application/pdf", "pdf", 42, "received", "a@example.test", "subject", NodaTime.Instant.FromUnixTimeSeconds(0), false)], 200)); }
        public Task CopyToAsync(long id, Stream destination, CancellationToken token = default) { Copies++; return destination.WriteAsync(new byte[] { 1, 2, 3 }, token).AsTask(); }
    }
}
