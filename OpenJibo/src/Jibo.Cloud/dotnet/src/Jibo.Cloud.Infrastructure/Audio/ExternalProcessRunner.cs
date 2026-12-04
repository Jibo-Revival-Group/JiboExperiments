using System.Diagnostics;

namespace Jibo.Cloud.Infrastructure.Audio;

public sealed class ExternalProcessRunner : IExternalProcessRunner
{
    public async Task<ExternalProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);

        process.Start();

        var stdOutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stdErrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The child exited between cancellation and the kill.
            }

            throw;
        }
        var stdOut = await stdOutTask;
        var stdErr = await stdErrTask;

        return process.ExitCode != 0
            ? throw new InvalidOperationException(
                $"External process '{fileName}' failed with exit code {process.ExitCode}: {stdErr}")
            : new ExternalProcessResult(process.ExitCode, stdOut, stdErr);
    }
}