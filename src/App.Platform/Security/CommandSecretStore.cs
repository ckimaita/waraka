using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using App.Core.Security;

namespace App.Platform.Security;

public abstract class CommandSecretStore : ISecretStore
{
    protected abstract string Command { get; }
    protected abstract IReadOnlyList<string> SetArguments(string key);
    protected abstract IReadOnlyList<string> GetArguments(string key);
    protected abstract IReadOnlyList<string> RemoveArguments(string key);

    public Task SetAsync(string key, string secret, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (secret.Contains('\n') || secret.Contains('\r')) throw new ArgumentException("Native command secret input must be a single line.", nameof(secret));
        return Task.Run(() => RunAsync(SetArguments(ValidateKey(key)), secret, cancellationToken), cancellationToken);
    }

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        var result = await RunProcessAsync(GetArguments(ValidateKey(key)), null, cancellationToken).ConfigureAwait(false);
        var output = result.ExitCode == 1 ? null : EnsureSuccess(result, "read").Output;
        return output is not null && output.EndsWith("\n", StringComparison.Ordinal) ? output[..^1] : output;
    }, cancellationToken);

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.Run(async () =>
    {
        var result = await RunProcessAsync(RemoveArguments(ValidateKey(key)), null, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode is not 0 and not 1)
        {
            EnsureSuccess(result, "remove");
        }
    }, cancellationToken);

    private async Task RunAsync(IReadOnlyList<string> arguments, string input, CancellationToken cancellationToken)
    {
        var result = await RunProcessAsync(arguments, input, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "write");
    }

    private async Task<ProcessResult> RunProcessAsync(IReadOnlyList<string> arguments, string? input, CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = Command,
                RedirectStandardInput = input is not null,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            }
        };
        foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);

        try
        {
            if (!process.Start()) throw new InvalidOperationException($"Could not start native secret-store command '{Command}'.");
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            throw new PlatformNotSupportedException($"The native secret-store command '{Command}' is unavailable.", exception);
        }

        using var cancellation = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception) { }
        });
        if (input is not null)
        {
            await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken).ConfigureAwait(false);
            await process.StandardInput.WriteAsync("\n".AsMemory(), cancellationToken).ConfigureAwait(false);
            process.StandardInput.Close();
        }

        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return new ProcessResult(process.ExitCode, await outputTask.ConfigureAwait(false), await errorTask.ConfigureAwait(false));
    }

    private static string ValidateKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return key;
    }

    private ProcessResult EnsureSuccess(ProcessResult result, string operation) =>
        result.ExitCode == 0
            ? result
            : throw new InvalidOperationException($"The native secret store could not {operation} the requested secret.");

    private sealed record ProcessResult(int ExitCode, string Output, string Error);
}
