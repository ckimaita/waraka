using System.Text.Json;
using Avalonia.Input;

namespace App.UI.Commands;

public sealed class KeymapRuntime(CommandRegistry commands, string? userPath = null)
{
    private IReadOnlyList<Keymap> keymaps = [];
    public async Task LoadAsync(CancellationToken token = default)
    {
        string json;
        if (userPath is not null && File.Exists(userPath)) json = await File.ReadAllTextAsync(userPath, token);
        else
        {
            await using var stream = typeof(KeymapRuntime).Assembly.GetManifestResourceStream("App.UI.Commands.default-keymap.json")!;
            using var reader = new StreamReader(stream);
            json = await reader.ReadToEndAsync(token);
            if (userPath is not null) await File.WriteAllTextAsync(userPath, json, token);
        }
        var maps = JsonSerializer.Deserialize<Keymap[]>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
        foreach (var map in maps) commands.ValidateKeymap(map);
        if (commands.FindConflicts(maps).Count > 0) throw new InvalidOperationException("KeymapConflict");
        keymaps = maps;
    }

    public string KeysFor(string commandId) => string.Join(", ", keymaps.SelectMany(m => m.Bindings).Where(b => b.CommandId == commandId).Select(b => b.Key).Distinct(StringComparer.OrdinalIgnoreCase));

    public string? Resolve(KeyEventArgs args, string context, bool editing)
    {
        if (editing && !args.KeyModifiers.HasFlag(KeyModifiers.Control)) return null;
        var key = (args.KeyModifiers.HasFlag(KeyModifiers.Control) ? "Ctrl+" : "") +
            (args.KeyModifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : "") +
            (args.KeyModifiers.HasFlag(KeyModifiers.Meta) ? "Meta+" : "") +
            (args.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : "") + args.Key;
        if (args.Key == Key.OemQuestion && args.KeyModifiers == KeyModifiers.Shift) key = "?";
        return keymaps.Where(m => m.Context == context || m.Context == "main" && (context != "compose" || key == "Ctrl+K" || key == "?"))
            .OrderBy(m => m.Context == context ? 0 : 1).SelectMany(m => m.Bindings).FirstOrDefault(b => b.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.CommandId;
    }
}
