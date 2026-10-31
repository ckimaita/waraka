using System.Globalization;
using App.Core.Providers;
using App.Mail.Rendering;
using App.UI.Localization;

namespace App.UI.HeadlessTests;

public sealed class SanitizerAndPluralTests
{
    [Fact]
    public void HostPolicyUsesPlainFallbackForOversizedDocumentsAndStripsActiveSubresources()
    {
        App.Core.Mail.IHtmlDocumentPolicy policy = new SafeMessageRenderer();
        Assert.Null(policy.Sanitize(new string('x', 2_097_153), false));
        var document = policy.Sanitize("<iframe src='https://tracker.example.test/frame'></iframe><p>readable</p>", false);
        Assert.Contains("readable", document); Assert.DoesNotContain("iframe", document); Assert.DoesNotContain("tracker.example.test", document);
    }
    [Theory]
    [InlineData("<img src=https://tracker.example.test/pixel onerror=alert(1)>")]
    [InlineData("<svg><a xlink:href='javascript:alert(1)'>link</a></svg>")]
    [InlineData("<p style='background:url(https://tracker.example.test/a)'>text</p><link rel=stylesheet href=https://tracker.example.test/a>")]
    [InlineData("<form action=https://tracker.example.test><input autofocus onfocus=alert(1)></form><iframe srcdoc='<script>alert(1)</script>'></iframe>")]
    [InlineData("<meta http-equiv=refresh content='0;url=https://tracker.example.test'><img srcset='https://tracker.example.test/a 1x'>")]
    public void ParserAllowListBlocksActiveMarkupAndAllImplicitNetworkResources(string html)
    {
        var rendered = new SafeMessageRenderer().Render(new MessageContent("id", null, html, []));
        Assert.DoesNotContain("tracker.example.test", rendered.SanitizedHtml);
        Assert.DoesNotContain("<script", rendered.SanitizedHtml);
        Assert.DoesNotContain("javascript:", rendered.SanitizedHtml);
        Assert.Contains("script-src 'none'", rendered.SanitizedHtml);
        Assert.Contains("form-action 'none'", rendered.SanitizedHtml);
    }

    [Fact]
    public void InlineImagesRequireBoundedRasterContentAndRemainAvailableOffline()
    {
        var raster = "data:image/png;base64," + Convert.ToBase64String(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var svg = "data:image/svg+xml;base64," + Convert.ToBase64String("<svg onload='alert(1)'/>"u8.ToArray());
        var result = new SafeMessageRenderer().Render(new MessageContent("id", null, $"<img src='{raster}'><img src='{svg}'>", []));
        Assert.Contains(raster, result.SanitizedHtml); Assert.DoesNotContain(svg, result.SanitizedHtml);
        Assert.False(InlineImagePolicy.IsSafeDataUri("data:image/png;base64,not_base64"));
    }

    [Theory]
    [InlineData("en-US", 1, "one message")]
    [InlineData("en-US", 5, "5 messages")]
    [InlineData("ru", 1, "одно сообщение")]
    [InlineData("ru", 2, "2 сообщения")]
    [InlineData("ru", 5, "5 сообщений")]
    [InlineData("ar", 0, "لا رسائل")]
    [InlineData("ar", 1, "رسالة واحدة")]
    [InlineData("ar", 2, "رسالتان")]
    public void FormatterUsesTheSelectedLanguagesPluralRules(string culture, int count, string expected)
    {
        var localization = new ResourceLocalizationService(); localization.SetCulture(CultureInfo.GetCultureInfo(culture));
        Assert.Equal(expected, localization.Format("MessageCount", count));
    }
}
