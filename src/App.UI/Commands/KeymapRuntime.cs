using System.Text.Json;
using Avalonia.Input;

namespace App.UI.Commands;

public sealed class KeymapRuntime(CommandRegistry commands, string? userPath = null)
{
    private IReadOnlyList<Keymap> keymaps = [];
    public string? ErrorKey { get; private set; }
    public async Task LoadAsync(CancellationToken token = default)
    {
        await using var stream = typeof(KeymapRuntime).Assembly.GetManifestResourceStream("App.UI.Commands.default-keymap.json")!;
        using var reader = new StreamReader(stream); var defaults = await reader.ReadToEndAsync(token);
        ErrorKey = null;
        try
        {
            var json = userPath is not null && File.Exists(userPath) ? await File.ReadAllTextAsync(userPath, token) : defaults;
            keymaps = Validate(json);
            if (userPath is not null && !File.Exists(userPath)) await File.WriteAllTextAsync(userPath, defaults, token);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
        { ErrorKey = "KeymapInvalid"; keymaps = Validate(defaults); }
    }

    private IReadOnlyList<Keymap> Validate(string json)
    {
        var maps = JsonSerializer.Deserialize<Keymap[]>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidOperationException();
        foreach (var map in maps)
        {
            if (map is null || string.IsNullOrWhiteSpace(map.Context) || map.Bindings is null || map.Bindings.Any(b => b is null || string.IsNullOrWhiteSpace(b.Key))) throw new InvalidOperationException();
            commands.ValidateKeymap(map);
            foreach (var binding in map.Bindings) _ = KeyGesture.Parse(binding.Key == "?" ? "Shift+OemQuestion" : binding.Key);
        }
        var normalized = maps.Select(m => new Keymap(m.Context, m.Bindings.Select(b => { var key = KeyGesture.Parse(b.Key == "?" ? "Shift+OemQuestion" : b.Key); return new KeyBinding(key.KeyModifiers + ":" + key.Key, b.CommandId); }).ToArray())).ToArray();
        if (commands.FindConflicts(normalized).Count > 0) throw new InvalidOperationException();
        return maps;
    }

    public string KeysFor(string commandId) => string.Join(", ", keymaps.SelectMany(m => m.Bindings).Where(b => b.CommandId == commandId).Select(b => b.Key).Distinct(StringComparer.OrdinalIgnoreCase));

    public string? Resolve(KeyEventArgs args, string context, bool editing)
    {
        if (editing && (!args.KeyModifiers.HasFlag(KeyModifiers.Control) || args.Key is Key.A or Key.C or Key.X or Key.V or Key.Z or Key.Y or Key.Left or Key.Right or Key.Home or Key.End or Key.Back or Key.Delete)) return null;
        var key = (args.KeyModifiers.HasFlag(KeyModifiers.Control) ? "Ctrl+" : "") +
            (args.KeyModifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : "") +
            (args.KeyModifiers.HasFlag(KeyModifiers.Meta) ? "Meta+" : "") +
            (args.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : "") + args.Key;
        if (args.Key == Key.OemQuestion && args.KeyModifiers == KeyModifiers.Shift) key = "?";
        return keymaps.Where(m => m.Context == context || m.Context == "main" && (context != "compose" || key == "Ctrl+K" || key == "?"))
            .OrderBy(m => m.Context == context ? 0 : 1).SelectMany(m => m.Bindings).FirstOrDefault(b =>
            {
                var gesture = KeyGesture.Parse(b.Key == "?" ? "Shift+OemQuestion" : b.Key);
                return gesture.Key == args.Key && gesture.KeyModifiers == args.KeyModifiers;
            })?.CommandId;
    }
}
