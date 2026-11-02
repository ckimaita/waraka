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
        var store = new Store(); var model = new ContactsViewModel(store); model.DisplayName = "Jane"; model.Emails = "jane@example.test\nother@example.test"; await model.SaveAsync();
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
            var commands = new App.UI.Commands.CommandRegistry(); foreach (var id in new[] { "search", "import", "export", "new", "save", "delete", "delete.confirm", "delete.cancel" }) commands.Register(new("contacts." + id, "NavContacts", "contacts"));
            var model = new ContactsViewModel(new Store()); var view = new ContactsView(model, commands); var window = new Window { Content = view }; window.Show(); Assert.True(commands.CanExecute("contacts.save"));
            Assert.All(view.GetLogicalDescendants().OfType<TextBox>(), box => Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(box))));
            model.DisplayName = "Draft"; await commands.ExecuteAsync("contacts.new"); Assert.Empty(model.DisplayName);
            var nav = new App.UI.Shell.ShellNavigationModel(enableContacts: true); Assert.True(nav.TryNavigate(App.UI.Shell.ShellDestination.Contacts)); window.Close(); return true;
        }, CancellationToken.None);
    }

    private sealed class Store : ILocalContactStore
    {
        public List<LocalContact> Items { get; } = [];
        public Task<IReadOnlyList<LocalContact>> ListAsync(string search = "", int limit = 200, CancellationToken token = default) => Task.FromResult<IReadOnlyList<LocalContact>>(Items.Where(x => x.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray());
        public Task<long> SaveAsync(LocalContact item, CancellationToken token = default) { var id = item.Id == 0 ? 1 : item.Id; Items.RemoveAll(x => x.Id == id); Items.Add(item with { Id = id }); return Task.FromResult(id); }
        public Task DeleteAsync(long id, CancellationToken token = default) { Items.RemoveAll(x => x.Id == id); return Task.CompletedTask; }
    }
}
