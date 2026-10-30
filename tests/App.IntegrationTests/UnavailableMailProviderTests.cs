using App.Core.Providers;
using App.Mail;

namespace App.IntegrationTests;

public sealed class UnavailableMailProviderTests
{
    private readonly UnavailableMailProvider _sut = new();

    [Fact]
    public async Task ListFoldersAsync_ReturnsEmptyList()
    {
        var folders = await _sut.ListFoldersAsync();

        Assert.Empty(folders);
    }

    [Fact]
    public async Task FetchHeadersAsync_ThrowsProviderException_WithLocalKind()
    {
        var ex = await Assert.ThrowsAsync<ProviderException>(
            () => _sut.FetchHeadersAsync("INBOX", 50));

        Assert.Equal(ProviderErrorKind.Local, ex.Kind);
    }

    [Fact]
    public async Task TestConnectionAsync_ThrowsProviderException_WithLocalKind()
    {
        var ex = await Assert.ThrowsAsync<ProviderException>(
            () => _sut.TestConnectionAsync());

        Assert.Equal(ProviderErrorKind.Local, ex.Kind);
    }

    [Fact]
    public void Capabilities_ReturnsNone()
    {
        Assert.Equal(ProviderCapability.None, _sut.Capabilities.Flags);
    }
}
