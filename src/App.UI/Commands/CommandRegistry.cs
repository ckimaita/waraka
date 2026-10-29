using System.Collections.ObjectModel;

namespace App.UI.Commands;

public sealed record CommandDefinition(string Id, string DisplayNameKey, string Context);

public sealed record KeyBinding(string Key, string CommandId);

public sealed record Keymap(string Context, IReadOnlyList<KeyBinding> Bindings);

public sealed record KeymapConflict(string Context, string Key, IReadOnlyList<string> CommandIds);

public sealed class CommandRegistry
{
    private readonly Dictionary<string, CommandDefinition> commands = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<Task>> handlers = new(StringComparer.Ordinal);

    public void Bind(string commandId, Func<Task> execute)
    {
        _ = Get(commandId);
        handlers[commandId] = execute;
    }

    public void Unbind(string commandId) => handlers.Remove(commandId);

    public bool CanExecute(string commandId) => handlers.ContainsKey(commandId);
    public event Action<string>? ExecutionFailed;
    public async Task ExecuteAsync(string commandId)
    {
        if (!handlers.TryGetValue(commandId, out var execute)) return;
        try { await execute(); }
        catch (OperationCanceledException) { }
        catch { ExecutionFailed?.Invoke(commandId); }
    }

    public IReadOnlyCollection<CommandDefinition> Commands => new ReadOnlyCollection<CommandDefinition>(commands.Values.ToList());

    public void Register(CommandDefinition command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.DisplayNameKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Context);

        if (!commands.TryAdd(command.Id, command))
        {
            throw new InvalidOperationException($"Command '{command.Id}' is already registered.");
        }
    }

    public bool Contains(string commandId) => commands.ContainsKey(commandId);

    public CommandDefinition Get(string commandId) => commands.TryGetValue(commandId, out var command)
        ? command
        : throw new KeyNotFoundException($"Command '{commandId}' is not registered.");

    public void ValidateKeymap(Keymap keymap)
    {
        var unknownCommands = keymap.Bindings
            .Where(binding => !Contains(binding.CommandId))
            .Select(binding => binding.CommandId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (unknownCommands.Length > 0)
        {
            throw new InvalidOperationException($"Keymap '{keymap.Context}' contains unknown commands: {string.Join(", ", unknownCommands)}.");
        }
    }

    public IReadOnlyList<KeymapConflict> FindConflicts(IEnumerable<Keymap> keymaps)
    {
        var conflicts = new List<KeymapConflict>();
        foreach (var keymap in keymaps.GroupBy(m => m.Context, StringComparer.Ordinal))
        {
            var grouped = keymap.SelectMany(m => m.Bindings)
                .GroupBy(binding => binding.Key, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Select(binding => binding.CommandId).Distinct(StringComparer.Ordinal).Skip(1).Any());

            foreach (var group in grouped)
            {
                conflicts.Add(new KeymapConflict(keymap.Key, group.Key, group.Select(binding => binding.CommandId).Distinct(StringComparer.Ordinal).ToArray()));
            }
        }

        return conflicts;
    }
}
