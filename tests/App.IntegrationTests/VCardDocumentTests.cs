using System.Text;
using App.Core.Contacts;
using App.Mail.Contacts;

namespace App.IntegrationTests;

public sealed class VCardDocumentTests
{
    private readonly VCardDocumentCodec codec = new();
    private const string Card = "BEGIN:VCARD\r\nVERSION:4.0\r\nUID:urn:test:one\r\nFN:Zoë\\, Support\r\nitem1.EMAIL;TYPE=work:zoe@example.test\r\nTEL;VALUE=uri:tel:+15550100\r\nNOTE:First\\nSecond\r\nX-CUSTOM:keep me\r\nPHOTO:https://127.0.0.1:9/not-fetched\r\nEND:VCARD\r\n";
    [Fact]
    public void UnicodeEscapesLabelsAndUnknownFieldsRoundTripWithoutFetchingMedia()
    {
        var contact = Assert.Single(codec.ReadMany(Card)); Assert.Equal("Zoë, Support", contact.DisplayName); Assert.Equal("First\nSecond", contact.Notes); Assert.Equal("urn:test:one", contact.Uid);
        var output = codec.WriteMany([contact with { DisplayName = "Edited" }]); Assert.Contains("X-CUSTOM:keep me", output); Assert.Contains("EMAIL;TYPE=work", output); Assert.Contains("PHOTO:https://127.0.0.1:9/not-fetched", output);
        var again = Assert.Single(codec.ReadMany(output)); Assert.Equal("Edited", again.DisplayName); Assert.Equal(contact.Emails, again.Emails); Assert.Equal(contact.Phones, again.Phones); Assert.Equal(contact.Notes, again.Notes);
    }
    [Fact]
    public void VersionThreeAndUidlessCardsHaveStableImportIdentity()
    {
        var input = "BEGIN:VCARD\r\nVERSION:3.0\r\nN:Family;Given;;;\r\nFN:Given Family\r\nEMAIL:given@example.test\r\nEND:VCARD\r\n";
        var first = Assert.Single(codec.ReadMany(input)); Assert.Equal(first.Uid, Assert.Single(codec.ReadMany(input)).Uid);
        var output = codec.WriteMany([first]); Assert.Contains("VERSION:3.0", output); Assert.Contains("N:Family;Given;;;", output); Assert.Equal(first.Uid, Assert.Single(codec.ReadMany(output)).Uid);
    }
    [Fact]
    public void FoldingUsesUtf8OctetsWithoutSplittingUnicodeScalars()
    {
        var original = new LocalContact(1, "日本語の名前", ["one@example.test"], [], string.Concat(Enumerable.Repeat("日本語🙂 ", 100)), "urn:test:unicode");
        var raw = codec.WriteMany([original]); Assert.All(raw.Split("\r\n"), line => Assert.InRange(Encoding.UTF8.GetByteCount(line), 0, 75));
        var decoded = Assert.Single(codec.ReadMany(raw)); Assert.Equal(original.DisplayName, decoded.DisplayName); Assert.Equal(original.Notes, decoded.Notes);
    }
    [Theory]
    [InlineData("BEGIN:VCARD\nVERSION:2.1\nFN:Old\nEND:VCARD")]
    [InlineData("BEGIN:VCARD\nVERSION:4.0\nFN:Missing end")]
    [InlineData("BEGIN:VCARD\nVERSION:4.0\nFN:One\nFN:Two\nEND:VCARD")]
    [InlineData("BEGIN:VCARD\nVERSION:4.0\nFN;ENCODING=QUOTED-PRINTABLE:Old\nEND:VCARD")]
    [InlineData("BEGIN:VCARD\nVERSION:4.0\nFN:Bad\\nName\nEND:VCARD")]
    [InlineData("BEGIN:VCARD\nVERSION:4.0\nFN:Bad\nEMAIL:injected@example.test\\nOTHER:bad\nEND:VCARD")]
    [InlineData("BEGIN:VCARD\nVERSION:4.0\nFN:Bad\nBEGIN:OTHER\nEND:VCARD")]
    public void UnsupportedMalformedAndInjectedCardsFailAsAWhole(string input) => Assert.Throws<ArgumentException>(() => codec.ReadMany(input));
    [Fact]
    public void OversizedInputAndTooManyContactsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => codec.ReadMany(new string('x', 2_097_153)));
        Assert.Throws<ArgumentException>(() => codec.ReadMany(string.Concat(Enumerable.Repeat(Card, 1001))));
    }
}
