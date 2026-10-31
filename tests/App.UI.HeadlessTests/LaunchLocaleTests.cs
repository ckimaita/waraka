using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using App.UI.Localization;

namespace App.UI.HeadlessTests;

public sealed class LaunchLocaleTests
{
    [Theory]
    [InlineData("es", "Nuevo mensaje")]
    [InlineData("fr", "Nouveau message")]
    [InlineData("sw", "Ujumbe mpya")]
    public void LaunchDraftsContainEverySourceKeyPreserveArgumentsAndFormatPlurals(string culture, string newMessage)
    {
        var manager = new ResourceManager("App.UI.Localization.Strings", typeof(ResourceLocalizationService).Assembly);
        var source = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        var translated = manager.GetResourceSet(CultureInfo.GetCultureInfo(culture), true, false)!;
        Assert.NotNull(translated);
        var sourceKeys = source.Cast<DictionaryEntry>().Select(e => (string)e.Key).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(sourceKeys, translated.Cast<DictionaryEntry>().Select(e => (string)e.Key).Order(StringComparer.Ordinal));
        var localization = new ResourceLocalizationService(); var original = CultureInfo.CurrentUICulture;
        try
        {
            localization.SetCulture(CultureInfo.GetCultureInfo(culture));
            Assert.Equal(newMessage, localization.GetString("NewMessage"));
            foreach (var key in sourceKeys)
            {
                var text = translated.GetString(key)!; Assert.False(string.IsNullOrWhiteSpace(text));
                static string[] Arguments(string value) => Regex.Matches(value, @"\{(\d+)(?=[:}])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToArray();
                Assert.Equal(Arguments(source.GetString(key)!), Arguments(text));
                Assert.NotNull(localization.Format(key, 2, 3, 4));
            }
            foreach (var count in new[] { 0, 1, 2, 11 })
            {
                var formatted = localization.Format("MessageCount", count);
                Assert.Contains(count.ToString(CultureInfo.GetCultureInfo(culture)), formatted);
                Assert.DoesNotContain("{", formatted);
            }
        }
        finally { localization.SetCulture(original); }
    }
}
