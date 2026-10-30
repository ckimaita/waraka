using App.Core.Mail;

namespace App.Core.Tests;

public sealed class MessageNavigationPolicyTests
{
    [Theory]
    [InlineData("data:text/html;base64,SGk=", true, true)]
    [InlineData("data:text/html;charset=utf-8,hello", true, true)]
    [InlineData("data:text/html,hello", false, false)]
    [InlineData("data:text/html-malicious,hello", true, false)]
    [InlineData("data:application/javascript,alert(1)", true, false)]
    [InlineData("https://example.test/", true, false)]
    [InlineData("about:blank", false, true)]
    [InlineData("#section", true, false)]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    public void OnlyHostInitiatedHtmlDataDocumentsBypassExternalNavigation(string? target, bool pending, bool expected) =>
        Assert.Equal(expected, MessageNavigationPolicy.IsHostedDocument(target is null ? null : new Uri(target, UriKind.RelativeOrAbsolute), pending));
}
