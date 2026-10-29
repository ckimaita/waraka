namespace App.Platform.Security;

public sealed class MacKeychainSecretStore : CommandSecretStore
{
	protected override string Command => "security";

	protected override IReadOnlyList<string> SetArguments(string key) =>
		["add-generic-password", "-a", key, "-s", "com.byte10.waraka.secret", "-U", "-w"];

	protected override IReadOnlyList<string> GetArguments(string key) =>
		["find-generic-password", "-a", key, "-s", "com.byte10.waraka.secret", "-w"];

	protected override IReadOnlyList<string> RemoveArguments(string key) =>
		["delete-generic-password", "-a", key, "-s", "com.byte10.waraka.secret"];
}
