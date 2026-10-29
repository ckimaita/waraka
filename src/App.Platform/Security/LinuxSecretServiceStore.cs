namespace App.Platform.Security;

public sealed class LinuxSecretServiceStore : CommandSecretStore
{
	protected override string Command => "secret-tool";

	protected override IReadOnlyList<string> SetArguments(string key) =>
		["store", "--label=Waraka secret", "waraka-secret-key", key];

	protected override IReadOnlyList<string> GetArguments(string key) =>
		["lookup", "waraka-secret-key", key];

	protected override IReadOnlyList<string> RemoveArguments(string key) =>
		["clear", "waraka-secret-key", key];
}
