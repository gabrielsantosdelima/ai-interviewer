using System.Diagnostics;
using System.Text;
using Interviewer.Web.Errors;

namespace Interviewer.Web.Judgment;

/// <summary>The executable that plays `claude` and the arguments that always precede ours (empty for the real one; a script host in tests).</summary>
public sealed record ClaudeCommand(string FileName, IReadOnlyList<string> PrefixArguments)
{
    public static ClaudeCommand Of(string fileName) => new(fileName, []);
}

/// <summary>Outcome of a one-shot run: stdout, a truncated stderr and the exit code.</summary>
public sealed record ProcessOutcome(int ExitCode, string Stdout, string Stderr);

/// <summary>
/// A `claude` child process. Arguments go through <see cref="ProcessStartInfo.ArgumentList"/> (never a shell) and carry
/// only host-owned text (flags, the prompt files of the repository, session ids); user text (CV, JD, answers, issue lines
/// that may quote answers) only travels on stdin. On timeout or cancellation the whole process tree is killed. Stderr is
/// kept truncated to <see cref="StderrLimit"/> characters for the log.
/// </summary>
public sealed class ClaudeProcess : IAsyncDisposable
{
    public const int StderrLimit = 2048;

    private readonly Process _process;
    private readonly StringBuilder _stderr = new();
    private readonly Task _stderrPump;
    private int _disposed;

    private ClaudeProcess(Process process)
    {
        _process = process;
        _stderrPump = PumpStderrAsync();
    }

    public bool HasExited
    {
        get
        {
            try
            {
                return _process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
    }

    public int Id => _process.Id;

    /// <summary>The exit code once the process exited, else null.</summary>
    public int? ExitCode
    {
        get
        {
            try
            {
                return _process.HasExited ? _process.ExitCode : null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }
    }

    /// <summary>Up to <see cref="StderrLimit"/> characters of stderr.</summary>
    public string Stderr
    {
        get
        {
            lock (_stderr)
            {
                return _stderr.ToString();
            }
        }
    }

    public static ClaudeProcess Start(ClaudeCommand command, IEnumerable<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string> environment)
    {
        var info = new ProcessStartInfo(command.FileName)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in command.PrefixArguments.Concat(arguments))
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var (key, value) in environment)
        {
            info.Environment[key] = value;
        }

        try
        {
            var process = Process.Start(info) ?? throw ApiException.JudgmentUnavailable($"could not start {command.FileName}");
            return new ClaudeProcess(process);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw ApiException.JudgmentUnavailable($"could not start {command.FileName}: {ex.Message}");
        }
    }

    /// <summary>
    /// Starts the process, writes <paramref name="stdin"/> and closes it, reads stdout to the end and waits for the exit.
    /// Past <paramref name="timeout"/> the tree is killed and a 504 <c>timeout</c> is thrown.
    /// </summary>
    public static async Task<ProcessOutcome> RunAsync(
        ClaudeCommand command,
        IEnumerable<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        string stdin,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        await using var process = Start(command, arguments, workingDirectory, environment);
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(timeout);
        try
        {
            await process.WriteAsync(stdin, timer.Token);
            process.CloseInput();
            var stdout = await process._process.StandardOutput.ReadToEndAsync(timer.Token);
            await process._process.WaitForExitAsync(timer.Token);
            await process._stderrPump.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            return new ProcessOutcome(process._process.ExitCode, stdout, process.Stderr);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            process.Kill();
            throw ApiException.Timeout($"{Path.GetFileName(command.FileName)} did not finish within {timeout.TotalMinutes:0.#} minutes; its process tree was stopped");
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            throw;
        }
    }

    public async Task WriteAsync(string text, CancellationToken cancellationToken)
    {
        await _process.StandardInput.WriteAsync(text.AsMemory(), cancellationToken);
        await _process.StandardInput.FlushAsync(cancellationToken);
    }

    public Task WriteLineAsync(string line, CancellationToken cancellationToken) => WriteAsync(line + "\n", cancellationToken);

    /// <summary>The next stdout line, or null at the end of the stream (the process exited).</summary>
    public async Task<string?> ReadLineAsync(CancellationToken cancellationToken) =>
        await _process.StandardOutput.ReadLineAsync(cancellationToken);

    public void CloseInput()
    {
        try
        {
            _process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The process is gone already.
        }
    }

    /// <summary>Kills the process and all its children; no-op once it exited.</summary>
    public void Kill()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Exited between the check and the kill.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Access denied on an exiting process: nothing left to stop.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        CloseInput();
        Kill();
        await _stderrPump.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _process.Dispose();
    }

    private async Task PumpStderrAsync()
    {
        var buffer = new char[1024];
        int read;
        while ((read = await _process.StandardError.ReadAsync(buffer)) > 0)
        {
            lock (_stderr)
            {
                var room = StderrLimit - _stderr.Length;
                if (room > 0)
                {
                    _stderr.Append(buffer, 0, Math.Min(room, read));
                }
            }
        }
    }
}
