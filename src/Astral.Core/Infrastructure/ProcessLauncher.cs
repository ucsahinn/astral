using System.Diagnostics;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Astral.Core.Diagnostics;

namespace Astral.Core.Infrastructure;

public sealed class ProcessLauncher : IProcessLauncher
{
    private static readonly ConcurrentDictionary<string, LogGate> LogGates =
        new(StringComparer.OrdinalIgnoreCase);
    internal const long MaxLogBytes = 5 * 1024 * 1024;
    internal static readonly TimeSpan DisposeKilledProcessExitTimeout =
        TimeSpan.FromMilliseconds(1200);
    internal static readonly TimeSpan DisposeLogPumpTimeout =
        TimeSpan.FromMilliseconds(600);

    public IManagedProcess Start(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        string logPath) =>
        Start(
            executable,
            arguments,
            workingDirectory,
            logPath,
            new Dictionary<string, string?>());

    public IManagedProcess Start(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        string logPath,
        IReadOnlyDictionary<string, string?> environment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(logPath);
        ArgumentNullException.ThrowIfNull(environment);

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            if (value is null)
            {
                startInfo.Environment.Remove(name);
            }
            else
            {
                startInfo.Environment[name] = value;
            }
        }

        var process = new Process
        {
            StartInfo = startInfo,
            EnableRaisingEvents = true
        };

        if (!process.Start())
        {
            process.Dispose();
            throw new InvalidOperationException(
                $"{Path.GetFileName(executable)} başlatılamadı.");
        }

        try
        {
            return new ManagedProcess(
                process,
                logPath,
                Path.GetFileNameWithoutExtension(executable));
        }
        catch
        {
            // Günlük açılamazsa süreci izleyecek kimse kalmaz; sahipsiz bırakılmaz.
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    or System.ComponentModel.Win32Exception)
            {
            }

            process.Dispose();
            throw;
        }
    }

    private sealed class LogGate
    {
        public int Writers { get; set; }
    }

    // Yalnız dosyaya yazan başka süreç yokken çağrılır.
    private static void RotateLogIfNeeded(string logPath)
    {
        try
        {
            var file = new FileInfo(logPath);
            if (file.Exists && file.Length > MaxLogBytes)
            {
                File.Move(logPath, logPath + ".1", overwrite: true);
            }
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(exception);
        }
    }

    private sealed class ManagedProcess : IManagedProcess
    {
        private readonly Process _process;
        private readonly int _processId;
        private readonly string _processName;
        private readonly LogGate _logLock;
        private readonly StreamWriter _log;
        private readonly Task _stdoutPump;
        private readonly Task _stderrPump;
        private bool _disposed;
        private bool _exitConfirmed;

        public ManagedProcess(
            Process process,
            string logPath,
            string? processName)
        {
            _process = process;
            _processId = process.Id;
            _processName = string.IsNullOrWhiteSpace(processName)
                ? "Hedef"
                : processName;
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            _logLock = LogGates.GetOrAdd(
                Path.GetFullPath(logPath),
                static _ => new LogGate());
            lock (_logLock)
            {
                if (_logLock.Writers == 0)
                {
                    RotateLogIfNeeded(logPath);
                }

                _log = new StreamWriter(
                    new FileStream(
                        logPath,
                        FileMode.Append,
                        FileAccess.Write,
                        FileShare.ReadWrite | FileShare.Delete),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
                {
                    AutoFlush = true
                };
                _logLock.Writers++;
            }

            _process.Exited += OnExited;
            _stdoutPump = PumpAsync(_process.StandardOutput, _processName + ":OUT");
            _stderrPump = PumpAsync(_process.StandardError, _processName + ":ERR");
            WriteLog("SYS", $"{_processName} süreci başladı. PID={_process.Id}");
        }

        public event EventHandler? Exited;

        public bool HasExited
        {
            get
            {
                try
                {
                    if (_process.HasExited)
                    {
                        _exitConfirmed = true;
                        return true;
                    }

                    return false;
                }
                catch (ObjectDisposedException)
                {
                    return _exitConfirmed;
                }
                catch (InvalidOperationException) when (_disposed)
                {
                    // Tanıtıcı bırakıldı; kapandığı doğrulanmadıysa kapandı denmez.
                    return _exitConfirmed;
                }
                catch (InvalidOperationException)
                {
                    _exitConfirmed = true;
                    return true;
                }
            }
        }

        public bool ExitConfirmed => _exitConfirmed || HasExited;

        public int? ExitCode
        {
            get
            {
                if (!HasExited)
                {
                    return null;
                }

                try
                {
                    return _process.ExitCode;
                }
                catch (ObjectDisposedException)
                {
                    return null;
                }
                catch (InvalidOperationException)
                {
                    return null;
                }
            }
        }

        public int ProcessId => _processId;

        public DateTimeOffset? StartTime
        {
            get
            {
                try
                {
                    return new DateTimeOffset(_process.StartTime);
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException
                        or NotSupportedException
                        or System.ComponentModel.Win32Exception)
                {
                    return null;
                }
            }
        }

        public async Task StopAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            if (HasExited)
            {
                return;
            }

            try
            {
                var gracefulStopRequested = _process.CloseMainWindow();
                if (!gracefulStopRequested)
                {
                    _process.Kill(entireProcessTree: true);
                    await WaitForExitAfterKillAsync(timeout, cancellationToken);
                    return;
                }

                using var timeoutSource = new CancellationTokenSource(timeout);
                using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken,
                    timeoutSource.Token);
                await _process.WaitForExitAsync(linkedSource.Token);
                _exitConfirmed = true;
            }
            catch (OperationCanceledException)
            {
                if (!HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    await WaitForExitAfterKillAsync(timeout, cancellationToken);
                }
            }
        }

        private async Task WaitForExitAfterKillAsync(
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            using var timeoutSource = new CancellationTokenSource(timeout);
            using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                timeoutSource.Token);
            try
            {
                await _process.WaitForExitAsync(linkedSource.Token);
                _exitConfirmed = true;
            }
            catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested
                && !cancellationToken.IsCancellationRequested)
            {
                WriteLog("SYS", $"{_processName} zorla kapatma bekleme suresini asti.");
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _process.Exited -= OnExited;

            if (!HasExited)
            {
                try
                {
                    _process.Kill(entireProcessTree: true);
                    using var timeout = new CancellationTokenSource(
                        DisposeKilledProcessExitTimeout);
                    await _process.WaitForExitAsync(timeout.Token);
                    _exitConfirmed = true;
                }
                catch (OperationCanceledException)
                {
                    WriteLog("SYS", $"{_processName} süreci kapanma bekleme süresini aştı.");
                }
                catch (InvalidOperationException)
                {
                    _exitConfirmed = true;
                }
            }
            else
            {
                _exitConfirmed = true;
            }

            try
            {
                await Task.WhenAll(_stdoutPump, _stderrPump)
                    .WaitAsync(DisposeLogPumpTimeout);
            }
            catch (TimeoutException)
            {
                WriteLog("SYS", $"{_processName} log akışı kapanma bekleme süresini aştı.");
            }
            WriteLog(
                "SYS",
                $"{_processName} süreci kapandı. Kod={ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "bilinmiyor"}");
            _exitConfirmed = _exitConfirmed || HasExited;
            lock (_logLock)
            {
                _log.Dispose();
                _logLock.Writers--;
            }

            _process.Dispose();
        }

        private async Task PumpAsync(StreamReader reader, string channel)
        {
            try
            {
                while (await reader.ReadLineAsync() is { } line)
                {
                    WriteLog(channel, line);
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    or ObjectDisposedException
                    or InvalidOperationException)
            {
                // Process shutdown can close the pipe while the async pump is still unwinding.
            }
        }

        private void OnExited(object? sender, EventArgs e)
        {
            Exited?.Invoke(this, EventArgs.Empty);
        }

        private void WriteLog(string channel, string message)
        {
            var redactedMessage = AstralDiagnostics.RedactForLog(message)
                ?? string.Empty;
            lock (_logLock)
            {
                try
                {
                    // WireSock ve WebProxy aynı dosyaya yazar. Her akış kendi
                    // konumunu tuttuğu için sona gitmeden yazmak satırları ezer.
                    _log.BaseStream.Seek(0, SeekOrigin.End);
                    _log.WriteLine(
                        $"{DateTimeOffset.Now:O} [{channel}] {redactedMessage.ReplaceLineEndings(" ")}");
                }
                catch (Exception exception)
                    when (exception is IOException
                        or ObjectDisposedException)
                {
                }
            }
        }
    }
}
