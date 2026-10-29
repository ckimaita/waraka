using App.UI.Commands;
using App.UI.Localization;
using System.Globalization;

namespace App.UI.HeadlessTests;

public class M0UiFoundationTests
{
    [Fact]
    public void RegistryReportsDuplicateKeyBindings()
    {
        var registry = new CommandRegistry();
        registry.Register(new CommandDefinition("mail.reply", "MailReply", "reader"));
        registry.Register(new CommandDefinition("mail.forward", "MailForward", "reader"));

        var conflicts = registry.FindConflicts([
            new Keymap("reader", [
                new KeyBinding("R", "mail.reply"),
                new KeyBinding("R", "mail.forward")
            ])]);

        var conflict = Assert.Single(conflicts);
        Assert.Equal("reader", conflict.Context);
        Assert.Equal("R", conflict.Key);
    }

    [Fact]
    public void LocalizationCanSwitchCulture()
    {
        var service = new ResourceLocalizationService();
        var changed = false;
        service.CultureChanged += (_, _) => changed = true;

        service.SetCulture(CultureInfo.GetCultureInfo("fr-FR"));

        Assert.True(changed);
        Assert.Equal("Waraka", service.GetString("AppName"));
    }
}
