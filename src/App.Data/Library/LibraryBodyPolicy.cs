using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using App.Core.Security;
namespace App.Data.Library;

public static class LibraryBodyPolicy
{
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static (string? Hash, bool Eligible, string Status) Classify(string? text, string? html, string? structured, string? rawHeaders, SmimeState smime, string? metadataStatus = null)
    {
        bool? encrypted = null;
        if (rawHeaders is { Length: <= 65536 }) try { using var json = JsonDocument.Parse(rawHeaders, new JsonDocumentOptions { MaxDepth = 16 }); if (json.RootElement.ValueKind == JsonValueKind.Object && (json.RootElement.TryGetProperty("WasEncrypted", out var flag) || json.RootElement.TryGetProperty("wasEncrypted", out flag)) && flag.ValueKind is JsonValueKind.True or JsonValueKind.False) encrypted = flag.GetBoolean(); } catch (JsonException) { }
        if (encrypted == true || smime is SmimeState.DecryptedUnsigned or SmimeState.CannotDecrypt or SmimeState.Unavailable || smime != SmimeState.None && encrypted != false) return (null, false, "protected");
        if (text?.Length > 1_048_576 || html?.Length > 1_048_576 || structured?.Length > 524288 || metadataStatus == "limited") return (null, false, "limited");
        return (Hash((text ?? "") + "\0" + (html ?? "") + "\0" + (structured ?? "")), true, metadataStatus ?? "unknown");
    }
    public static string? MessageId(string? headers)
    {
        if (headers is not { Length: <= 65536 }) return null; try { using var json = JsonDocument.Parse(headers, new JsonDocumentOptions { MaxDepth = 16 }); if (json.RootElement.ValueKind == JsonValueKind.Object && (json.RootElement.TryGetProperty("MessageId", out var value) || json.RootElement.TryGetProperty("messageId", out value)) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= 1024 } id && !id.Any(char.IsControl)) return id; } catch (JsonException) { }
        return null;
    }
}
