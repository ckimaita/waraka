using System.Text.Json;
using System.Text.Json.Serialization;

namespace App.UI.Commands;

public sealed class KeymapLoader
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public Keymap Load(string json)
    {
        var keymap = JsonSerializer.Deserialize<Keymap>(json, SerializerOptions)
            ?? throw new InvalidOperationException("The keymap JSON is empty.");

        if (string.IsNullOrWhiteSpace(keymap.Context))
        {
            throw new InvalidOperationException("A keymap context is required.");
        }

        return keymap;
    }
}
