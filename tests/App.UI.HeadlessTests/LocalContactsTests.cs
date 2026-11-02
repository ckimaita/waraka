using App.Core.Contacts;
using App.UI.Contacts;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.LogicalTree;

namespace App.UI.HeadlessTests;

public sealed class LocalContactsTests
{
    [Fact]
    public async Task LocalContactWorkflowRequiresExplicitDeleteConfirmation()
    {
        var store = new Store(); var model = new ContactsViewModel(store); model.New(); model.DisplayName = "Jane"; model.Emails = "jane@example.test\nother@example.test"; await model.SaveAsync();
        Assert.Equal(2, Assert.Single(model.Items).Emails.Count); await model.DeleteAsync(); Assert.Single(store.Items);
        model.RequestDelete(); model.CancelDelete(); await model.DeleteAsync(); Assert.Single(store.Items);
        model.RequestDelete(); await model.DeleteAsync(); Assert.Empty(store.Items); Assert.Empty(model.Items);
    }
    [Fact]
    public async Task LocalContactsPageBindsNamedCommandsAndHasAccessibleFields()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
        await session.Dispatch(async () =>
        {
            var commands = new App.UI.Commands.CommandRegistry(); foreach (var id in new[] { "activity.message", "activity.file", "activity.files", "capture.pause", "capture.enable", "capture.rules", "edit", "edit.cancel", "edit.discard", "edit.keep", "email.add", "phone.add", "email.remove", "phone.remove", "email.send", "email.copy", "phone.copy", "search", "import", "export", "new", "save", "delete", "delete.confirm", "delete.cancel" }) commands.Register(new("contacts." + id, "NavContacts", "contacts"));
            var model = new ContactsViewModel(new Store()); var view = new ContactsView(model, commands); var window = new Window { Content = view }; window.Show(); for (var i = 0; i < 100 && model.IsBusy; i++) await Task.Delay(10); Assert.False(model.IsBusy); Assert.True(commands.CanExecute("contacts.save"));
            Assert.All(view.GetLogicalDescendants().OfType<TextBox>(), box => Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(box))));
            model.DisplayName = "Draft"; await commands.ExecuteAsync("contacts.new"); Assert.Empty(model.DisplayName);
            var nav = new App.UI.Shell.ShellNavigationModel(enableContacts: true); Assert.True(nav.TryNavigate(App.UI.Shell.ShellDestination.Contacts)); window.Close(); return true;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ExplicitEditLocksSelectionAndKeepsTheOriginalSaveTarget()
    {
        var store = new Store(); store.Items.AddRange([new(1, "Alice", ["alice@example.test"], [], ""), new(2, "Bob", ["bob@example.test"], [], "")]);
        var model = new ContactsViewModel(store); await model.RefreshAsync(); model.Selected = model.Items[0]; model.Edit(); model.DisplayName = "Alice changed"; model.Selected = model.Items[1];
        Assert.Equal(1, model.Selected!.Id); Assert.False(model.CanBrowse); await model.SaveAsync(); Assert.False(model.IsEditing);
        Assert.Equal("Alice changed", store.Items.Single(x => x.Id == 1).DisplayName); Assert.Equal("Bob", store.Items.Single(x => x.Id == 2).DisplayName);
    }
    [Fact]
    public async Task CancelPreservesDirtyFieldsUntilDiscardAndSupportsMultipleAddresses()
    {
        var model = new ContactsViewModel(new Store()); model.New(); model.DisplayName = "Friend"; model.EmailFields[0].Value = "one@example.test"; model.AddEmail(); model.EmailFields[1].Value = "two@example.test"; model.AddPhone(); model.PhoneFields[0].Value = "+1 555 0100";
        model.CancelEdit(); Assert.True(model.ConfirmDiscard); Assert.True(model.IsEditing); model.KeepEditing(); Assert.False(model.ConfirmDiscard); Assert.Contains("two@example.test", model.Emails);
        var removed = model.EmailFields[1]; model.RemoveEmail(removed); Assert.DoesNotContain("two@example.test", model.Emails); model.CancelEdit(); model.DiscardEdit(); Assert.False(model.IsEditing); Assert.True(model.ShowEmptyDetail); Assert.Empty(model.DisplayName);
    }
    [Fact]
    public async Task SendEmailUsesOnlyAnAddressBelongingToTheSelectedContact()
    {
        var store = new Store(); store.Items.Add(new(1, "Friend", ["first@example.test", "second@example.test"], [], "")); var model = new ContactsViewModel(store); await model.RefreshAsync(); model.Selected = Assert.Single(model.Items);
        var recipients = new List<string>(); model.ComposeRequested += address => { recipients.Add(address); return Task.CompletedTask; }; await model.SendEmailAsync("second@example.test"); await model.SendEmailAsync("other@example.test"); Assert.Equal(["second@example.test"], recipients);
        model.Edit(); await model.SendEmailAsync(); Assert.Single(recipients);
    }
    [Fact]
    public async Task LargeContactListsDiscloseThatOnlyTheFirstMatchesAreShown()
    {
        var store = new Store(); for (var i = 0; i < 205; i++) store.Items.Add(new(i + 1, "Contact " + i, [], [], "")); var model = new ContactsViewModel(store); await model.RefreshAsync(); Assert.Equal(200, model.Rows.Count); Assert.Contains("200", model.PageSummary); Assert.Contains("First", model.PageSummary, StringComparison.OrdinalIgnoreCase);
    }
    [Fact]
    public async Task CommandActionsCannotChangeAddressRowsWhileSaveIsInProgress()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var store = new Store { SavingGate = gate.Task }; var model = new ContactsViewModel(store);
        model.New(); model.DisplayName = "Friend"; model.EmailFields[0].Value = "friend@example.test"; var original = model.EmailFields[0]; var save = model.SaveAsync(); await store.SaveStarted.Task;
        Assert.True(model.IsBusy); model.AddEmail(); model.AddPhone(); model.RemoveEmail(original); model.New(); model.CancelEdit(); Assert.Single(model.EmailFields); Assert.Same(original, model.EmailFields[0]); Assert.True(model.IsEditing);
        gate.SetResult(); await save; Assert.Equal("friend@example.test", Assert.Single(Assert.Single(store.Items).Emails)); Assert.False(model.IsEditing);
    }
    [Fact]
    public async Task OriginsAndCaptureControlsKeepReviewedContactsDistinctFromManualContacts()
    {
        var store = new Store(); store.Items.AddRange([
            new(1,"Manual",[],[],"",Origins:ContactOrigins.Manual,Reviewed:true),
            new(2,"Automatic",[],[],"",Origins:ContactOrigins.AutomaticIncoming,Reviewed:true),
            new(3,"Imported",[],[],"",Origins:ContactOrigins.Imported,Reviewed:true)]);
        var settings = new CaptureSettings(); var model = new ContactsViewModel(store, captureSettings: settings);
        await model.RefreshAsync(); Assert.True(model.CaptureEnabled); Assert.Equal(3, model.Rows.Count);
        model.OriginFilterIndex = (int)ContactOriginFilter.Automatic; await model.RefreshAsync(); model.Selected = Assert.Single(model.Items);
        Assert.Contains("reviewed", model.OriginLabel, StringComparison.OrdinalIgnoreCase); Assert.Equal(2, model.Selected.Id);
        model.ExcludedParts = "invalid@rule"; await model.SetCaptureEnabledAsync(false); Assert.False(model.CaptureEnabled); Assert.Equal(["noreply"], settings.Value.ExcludedLocalParts);
        model.ExcludedParts = "robot\nnewsletter"; await model.SaveCaptureRulesAsync(); Assert.Equal(["robot", "newsletter"], settings.Value.ExcludedLocalParts);
    }
    [Fact]
    public async Task LateActivityDoesNotReplaceANewerContactAndActionsValidateMembership()
    {
        var store = new Store(); store.Items.AddRange([new(1, "One", [], [], ""), new(2, "Two", [], [], "")]); var service = new ActivityService(); var model = new ContactsViewModel(store, activityService: service); await model.RefreshAsync();
        model.Selected = model.Items[0]; var first = model.ActivityTask; model.Selected = model.Items[1]; var second = model.ActivityTask;
        var old = new ContactMessage("old", "1", "Old", null); service.First.SetResult(new([old], [], 0)); await first; Assert.Empty(model.RecentMessages);
        var current = new ContactMessage("current", "1", "Current", null); service.Second.SetResult(new([current], [], 0)); await second; Assert.Equal(current, Assert.Single(model.RecentMessages));
        var opened = new List<ContactMessage>(); model.MessageRequested += item => { opened.Add(item); return Task.CompletedTask; }; await model.OpenMessageAsync(old); await model.OpenMessageAsync(current); Assert.Equal([current], opened);
        model.Edit(); await model.OpenMessageAsync(current); Assert.Single(opened); model.InvalidateActivity(); Assert.Empty(model.RecentMessages);
    }
    private sealed class ActivityService : IContactActivityService
    {
        public TaskCompletionSource<ContactActivity> First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<ContactActivity> Second { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<ContactActivity> LoadAsync(long id, CancellationToken token = default) => id == 1 ? First.Task : Second.Task;
    }
    private sealed class CaptureSettings : IAutomaticContactSettings
    {
        public AutomaticContactSettings Value { get; private set; } = new(true, NodaTime.Instant.FromUnixTimeSeconds(1), ["noreply"]);
        public Task<AutomaticContactSettings> GetAsync(CancellationToken token = default) => Task.FromResult(Value);
        public Task SaveAsync(bool enabled, IReadOnlyList<string> parts, CancellationToken token = default) { Value = Value with { Enabled = enabled, ExcludedLocalParts = parts }; return Task.CompletedTask; }
    }
    private sealed class Store : ILocalContactStore
    {
        public List<LocalContact> Items { get; } = [];
        public Task? SavingGate { get; init; }
        public TaskCompletionSource SaveStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IReadOnlyList<LocalContact>> ListAsync(string search = "", int limit = 200, CancellationToken token = default) => Task.FromResult<IReadOnlyList<LocalContact>>(Items.Where(x => x.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase)).Take(limit).ToArray());
        public async Task<long> SaveAsync(LocalContact item, CancellationToken token = default) { SaveStarted.TrySetResult(); if (SavingGate is { } gate) await gate; var id = item.Id == 0 ? Items.Select(x => x.Id).DefaultIfEmpty().Max() + 1 : item.Id; Items.RemoveAll(x => x.Id == id); Items.Add(item with { Id = id }); return id; }
        public Task DeleteAsync(long id, CancellationToken token = default) { Items.RemoveAll(x => x.Id == id); return Task.CompletedTask; }
    }
}
