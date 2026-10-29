using System.Collections.ObjectModel;

namespace App.UI.Commands;

public sealed record CommandDefinition(string Id, string DisplayNameKey, string Context);

public sealed record KeyBinding(string Key, string CommandId);

public sealed record Keymap(string Context, IReadOnlyList<KeyBinding> Bindings);

public sealed record KeymapConflict(string Context, string Key, IReadOnlyList<string> CommandIds);

public sealed class CommandRegistry
{
	private readonly Dictionary<string, CommandDefinition> commands = new(StringComparer.Ordinal);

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
		foreach (var keymap in keymaps)
		{
			var grouped = keymap.Bindings
				.GroupBy(binding => binding.Key, StringComparer.Ordinal)
				.Where(group => group.Select(binding => binding.CommandId).Distinct(StringComparer.Ordinal).Skip(1).Any());

			foreach (var group in grouped)
			{
				conflicts.Add(new KeymapConflict(keymap.Context, group.Key, group.Select(binding => binding.CommandId).Distinct(StringComparer.Ordinal).ToArray()));
			}
		}

		return conflicts;
	}
}
