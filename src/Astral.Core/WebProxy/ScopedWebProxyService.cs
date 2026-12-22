using Astral.Core.Configuration;
using Astral.Core.Diagnostics;
using Astral.Core.Infrastructure;
using Astral.Core.Targets;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;

namespace Astral.Core.WebProxy;

public interface IScopedWebProxyService
{
    /// <summary>Proxy süreci Astral kapatmadan sonlandığında tetiklenir.</summary>
    event EventHandler? ProxyExited
    {
        add { }
        remove { }
    }

    Task ApplyAsync(
        RoutingPlan routingPlan,
        IProgress<string>? progress,
        CancellationToken cancellationToken);

    Task<ScopedWebProxyStatus> EnsureAppliedAsync(
        RoutingPlan routingPlan,
        IProgress<string>? progress,
        CancellationToken cancellationToken);

    Task<ScopedWebProxyStatus> GetStatusAsync(
        RoutingPlan routingPlan,
        CancellationToken cancellationToken);

    Task<ScopedWebProxyProof> VerifyTargetAccessAsync(
        RoutingPlan routingPlan,
        CancellationToken cancellationToken);

    Task ClearAsync(CancellationToken cancellationToken);
}

public sealed record ScopedWebProxyStatus(
    bool Required,
    bool IsApplied,
    string Message,
    string? ExpectedAutoConfigUrl = null,
    string? CurrentAutoConfigUrl = null,
    bool PacFileExists = false,
    bool StateFileExists = false,
    bool ProxyProcessRunning = false,
    int? ProxyPort = null)
{
    public static ScopedWebProxyStatus NotRequired(string message = "Web proxy kapsamı gerekmiyor.") =>
        new(false, true, message);

    public IReadOnlyDictionary<string, string?> ToDiagnosticDetails(string prefix = "webProxyScope")
    {
        return new Dictionary<string, string?>
        {
            [$"{prefix}.required"] = Required.ToString(),
            [$"{prefix}.applied"] = IsApplied.ToString(),
            [$"{prefix}.message"] = Message,
            [$"{prefix}.expectedAutoConfigUrl"] = ExpectedAutoConfigUrl,
            [$"{prefix}.currentAutoConfigUrl"] = RedactAutoConfigUrl(CurrentAutoConfigUrl),
            [$"{prefix}.pacFileExists"] = PacFileExists.ToString(),
            [$"{prefix}.stateFileExists"] = StateFileExists.ToString(),
            [$"{prefix}.proxyProcessRunning"] = ProxyProcessRunning.ToString(),
            [$"{prefix}.proxyPort"] = ProxyPort?.ToString(CultureInfo.InvariantCulture)
        };
    }

    private static string? RedactAutoConfigUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return value.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)
            ? "file"
            : value;
    }
}

public sealed record ScopedWebProxyProof(
    bool Required,
    bool IsVerified,
    string Message,
    string? Host = null,
    int? ProxyPort = null,
    int? StatusCode = null,
    int? RequiredTargetCount = null,
    int? VerifiedTargetCount = null,
    string? FailedTargets = null,
    int? ElapsedMilliseconds = null,
    string? VerifiedTargetIds = null)
{
    public static ScopedWebProxyProof NotRequired(
        string message = "Web proxy target proof is not required.") =>
        new(false, true, message);

    public static ScopedWebProxyProof Verified(
        string host,
        int proxyPort,
        string message = "Scoped web proxy target proof succeeded.",
        int statusCode = 200) =>
        new(
            true,
            true,
            message,
            host,
            proxyPort,
            statusCode,
            RequiredTargetCount: 1,
            VerifiedTargetCount: 1);

    public static ScopedWebProxyProof VerifiedAll(
        IReadOnlyList<string> hosts,
        int proxyPort,
        int requiredTargetCount,
        IReadOnlyList<string>? verifiedTargetIds = null) =>
        new(
            true,
            true,
            "Scoped web proxy target proof succeeded for all selected web targets.",
            string.Join(", ", hosts),
            proxyPort,
            200,
            requiredTargetCount,
            hosts.Count,
            VerifiedTargetIds: verifiedTargetIds is null
                ? null
                : string.Join(", ", verifiedTargetIds));

    public static ScopedWebProxyProof Failed(
        string? host,
        int? proxyPort,
        string message,
        int? statusCode = null,
        int? requiredTargetCount = null,
        int? verifiedTargetCount = null,
        string? failedTargets = null) =>
        new(
            true,
            false,
            message,
            host,
            proxyPort,
            statusCode,
            requiredTargetCount,
            verifiedTargetCount,
            failedTargets);

    public IReadOnlyDictionary<string, string?> ToDiagnosticDetails(
        string prefix = "webProxyProof")
    {
        return new Dictionary<string, string?>
        {
            [$"{prefix}.required"] = Required.ToString(),
            [$"{prefix}.verified"] = IsVerified.ToString(),
            [$"{prefix}.message"] = Message,
            [$"{prefix}.host"] = Host,
            [$"{prefix}.proxyPort"] = ProxyPort?.ToString(CultureInfo.InvariantCulture),
            [$"{prefix}.statusCode"] = StatusCode?.ToString(CultureInfo.InvariantCulture),
            [$"{prefix}.requiredTargetCount"] =
                RequiredTargetCount?.ToString(CultureInfo.InvariantCulture),
            [$"{prefix}.verifiedTargetCount"] =
                VerifiedTargetCount?.ToString(CultureInfo.InvariantCulture),
            [$"{prefix}.verifiedTargetIds"] = VerifiedTargetIds,
            [$"{prefix}.failedTargets"] = FailedTargets,
            [$"{prefix}.elapsedMs"] =
                ElapsedMilliseconds?.ToString(CultureInfo.InvariantCulture)
        };
    }
}

public sealed class NullScopedWebProxyService : IScopedWebProxyService
{
    public static NullScopedWebProxyService Instance { get; } = new();

    private NullScopedWebProxyService()
    {
    }

    public Task ApplyAsync(
        RoutingPlan routingPlan,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task<ScopedWebProxyStatus> EnsureAppliedAsync(
        RoutingPlan routingPlan,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(routingPlan.RequiresWebProxy
            ? new ScopedWebProxyStatus(
                Required: true,
                IsApplied: true,
                Message: "No-op web proxy servisi kapsamı uygulanmış kabul etti.")
            : ScopedWebProxyStatus.NotRequired());
    }

    public Task<ScopedWebProxyStatus> GetStatusAsync(
        RoutingPlan routingPlan,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(routingPlan.RequiresWebProxy
            ? new ScopedWebProxyStatus(
                Required: true,
                IsApplied: true,
                Message: "No-op web proxy servisi kapsamı uygulanmış kabul etti.")
            : ScopedWebProxyStatus.NotRequired());
    }

    public Task<ScopedWebProxyProof> VerifyTargetAccessAsync(
        RoutingPlan routingPlan,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(routingPlan.RequiresWebProxy
            ? ScopedWebProxyProof.VerifiedAll(
                routingPlan.SelectedTargets
                    .Where(target => target.HasWebScope)
                    .Select(target => target.Id)
                    .ToArray(),
                0,
                routingPlan.SelectedTargets.Count(target => target.HasWebScope))
            : ScopedWebProxyProof.NotRequired());
    }

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}

public sealed class WindowsScopedWebProxyService : IScopedWebProxyService, IAsyncDisposable
{
    private const int DefaultProxyPort = 18088;
    private const int MaxProbeHostsPerTarget = 2;
    internal const int MaxConcurrentProbeTargetsForTesting = 4;
    internal static TimeSpan TargetProofTimeoutForTesting => TargetProofTimeout;

    private const int MaxConcurrentProbeTargets = MaxConcurrentProbeTargetsForTesting;
    private const int MaxTargetProofAttempts = 2;
    private static readonly TimeSpan TargetProofTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TargetProofRetryDelay = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan ProcessStartupValidationDelay =
        TimeSpan.FromMilliseconds(450);
    private static readonly TimeSpan DefaultProxyListenTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan UnreachablePortTimeout = TimeSpan.FromSeconds(3);
    private const int MaxProxyPortAttempts = 3;
    private static readonly JsonSerializerOptions StateJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly AppPaths _paths;
    private readonly IInternetSettings _internetSettings;
    private readonly IProcessLauncher _processLauncher;

    // ISP DNS'i engelli hedeflere herkese açık bir engel sunucusu IP'si döndürür
    // (ör. Türk Telekom 195.175.254.2). Proxy yalnızca PAC ile seçilen hedefleri
    // alır ve WireSock AllowedApps içindedir; bu yüzden DoH sorgusu da tünelden
    // gider ve yalnızca seçili hedefler için yapılır.
    internal const string PublicDnsResolverEnvironmentVariable =
        "ASTRAL_WEBPROXY_ALLOW_PUBLIC_DNS_FALLBACK";

    internal static IReadOnlyDictionary<string, string?> CreateProxyEnvironment(
        string? bundleExtractionBaseDirectory)
    {
        var environment = new Dictionary<string, string?>
        {
            [PublicDnsResolverEnvironmentVariable] = "1"
        };
        if (bundleExtractionBaseDirectory is not null)
        {
            environment["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = bundleExtractionBaseDirectory;
        }

        return environment;
    }
    private readonly string _webProxyExecutable;
    private readonly IAstralDiagnostics _diagnostics;
    private readonly TimeSpan _proxyListenTimeout;
    private readonly Func<int, CancellationToken, Task<bool>>? _loopbackProbe;
    private readonly int _preferredProxyPort;
    private readonly Action<string>? _executableTrustVerifier;
    private readonly Func<Stream, string, CancellationToken, Task<int?>>
        _targetHttpsProofVerifier;
    private readonly bool _deleteExecutableDirectoryOnDispose;
    private readonly string? _bundleExtractionBaseDirectory;
    private IManagedProcess? _proxyProcess;

    public event EventHandler? ProxyExited;

    public WindowsScopedWebProxyService(
        AppPaths paths,
        IInternetSettings internetSettings,
        IProcessLauncher processLauncher,
        string webProxyExecutable,
        IAstralDiagnostics? diagnostics = null,
        int preferredProxyPort = DefaultProxyPort,
        Action<string>? executableTrustVerifier = null,
        bool deleteExecutableDirectoryOnDispose = false,
        string? bundleExtractionBaseDirectory = null,
        TimeSpan? proxyListenTimeout = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _internetSettings = internetSettings ?? throw new ArgumentNullException(nameof(internetSettings));
        _processLauncher = processLauncher ?? throw new ArgumentNullException(nameof(processLauncher));
        _webProxyExecutable = string.IsNullOrWhiteSpace(webProxyExecutable)
            ? throw new ArgumentException("Web proxy yolu boş olamaz.", nameof(webProxyExecutable))
            : Path.GetFullPath(webProxyExecutable);
        _diagnostics = diagnostics ?? NullAstralDiagnostics.Instance;
        _proxyListenTimeout = proxyListenTimeout ?? DefaultProxyListenTimeout;
        if (preferredProxyPort is <= 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(
                nameof(preferredProxyPort),
                "Proxy portu 1-65535 aralığında olmalıdır.");
        }

        _preferredProxyPort = preferredProxyPort;
        _executableTrustVerifier = executableTrustVerifier;
        _targetHttpsProofVerifier = VerifyTargetHttpsAsync;
        _deleteExecutableDirectoryOnDispose = deleteExecutableDirectoryOnDispose;
        _bundleExtractionBaseDirectory = string.IsNullOrWhiteSpace(
            bundleExtractionBaseDirectory)
            ? null
            : Path.GetFullPath(bundleExtractionBaseDirectory);
        if (_bundleExtractionBaseDirectory is not null
            && !IsChildPath(
                Path.GetDirectoryName(_webProxyExecutable)!,
                _bundleExtractionBaseDirectory))
        {
            throw new ArgumentException(
                "Bundle extraction klasörü staged WebProxy dizini altında olmalıdır.",
                nameof(bundleExtractionBaseDirectory));
        }
    }

    public async Task ApplyAsync(
        RoutingPlan routingPlan,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(routingPlan);
        cancellationToken.ThrowIfCancellationRequested();

        if (!routingPlan.RequiresWebProxy)
        {
            await ClearAsync(cancellationToken);
            return;
        }

        if (!File.Exists(_webProxyExecutable))
        {
            throw new FileNotFoundException(
                "Astral web proxy çalıştırılabilir dosyası bulunamadı.",
                _webProxyExecutable);
        }

        _paths.EnsureDirectories();
        await StopProxyProcessAsync(cancellationToken);
        await StopOwnedOrphanProxyProcessesAsync(cancellationToken);

        var proxyPort = SelectAvailableProxyPort(_preferredProxyPort);
        if (proxyPort != _preferredProxyPort)
        {
            _diagnostics.Warning(
                "webProxy.portFallback",
                "Varsayılan yerel proxy portu kullanımda; bu oturum için yedek port seçildi.",
                new Dictionary<string, string?>
                {
                    ["preferredPort"] = _preferredProxyPort.ToString(CultureInfo.InvariantCulture),
                    ["selectedPort"] = proxyPort.ToString(CultureInfo.InvariantCulture)
                });
        }

        string pacUrl;
        for (var attempt = 1; ; attempt++)
        {
            var pacScript = ProxyPacScriptBuilder.Build(
                routingPlan.ProxyRules,
                "127.0.0.1",
                proxyPort);
            await File.WriteAllTextAsync(_paths.WebProxyPacFile, pacScript, cancellationToken);
            pacUrl = PacEndpoint.CreateUrl(proxyPort, pacScript);

            var arguments = new List<string>
            {
                "--port",
                proxyPort.ToString(CultureInfo.InvariantCulture)
            };
            foreach (var rule in routingPlan.ProxyRules)
            {
                arguments.Add("--allow");
                arguments.Add(rule.Pattern);
            }

            _executableTrustVerifier?.Invoke(_webProxyExecutable);
            if (_bundleExtractionBaseDirectory is null)
            {
                _proxyProcess = _processLauncher.Start(
                    _webProxyExecutable,
                    arguments,
                    Path.GetDirectoryName(_webProxyExecutable)!,
                    _paths.TunnelLog,
                    CreateProxyEnvironment(null));
            }
            else
            {
                PrepareBundleExtractionDirectory(_bundleExtractionBaseDirectory);
                _proxyProcess = _processLauncher.Start(
                    _webProxyExecutable,
                    arguments,
                    Path.GetDirectoryName(_webProxyExecutable)!,
                    _paths.TunnelLog,
                    CreateProxyEnvironment(_bundleExtractionBaseDirectory));
            }
            try
            {
                await EnsureProxyProcessStartedAsync(proxyPort, cancellationToken);
                break;
            }
            catch (LoopbackPortUnreachableException) when (attempt < MaxProxyPortAttempts)
            {
                // Bazı ağ filtreleri tek bir portun loopback trafiğini düşürebiliyor;
                // proxy dinliyor olsa da tarayıcı ulaşamaz. Başka portla yeniden denenir.
                var unreachablePort = proxyPort;
                proxyPort = SelectEphemeralProxyPort();
                _diagnostics.Warning(
                    "webProxy.portUnreachable",
                    "Yerel proxy portu dinliyor ancak ulaşılamıyor; başka port deneniyor.",
                    new Dictionary<string, string?>
                    {
                        ["unreachablePort"] = unreachablePort.ToString(CultureInfo.InvariantCulture),
                        ["selectedPort"] = proxyPort.ToString(CultureInfo.InvariantCulture)
                    });
            }
        }

        _proxyProcess!.Exited += OnProxyProcessExited;
        progress?.Report("Seçili web hedefleri için yerel proxy hazır");

        cancellationToken.ThrowIfCancellationRequested();
        ApplyPacSetting(pacUrl);
        _diagnostics.Info(
            "webProxy.apply",
            "Seçili web hedefleri için PAC ayarı uygulandı.",
            new Dictionary<string, string?>
            {
                ["proxyRuleCount"] = routingPlan.ProxyRules.Count.ToString(CultureInfo.InvariantCulture),
                ["proxyPort"] = proxyPort.ToString(CultureInfo.InvariantCulture),
                ["pac"] = "http"
            });
    }

    public async Task<ScopedWebProxyStatus> EnsureAppliedAsync(
        RoutingPlan routingPlan,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(routingPlan);
        cancellationToken.ThrowIfCancellationRequested();

        var status = await GetStatusAsync(routingPlan, cancellationToken);
        if (!routingPlan.RequiresWebProxy || status.IsApplied)
        {
            return status;
        }

        _diagnostics.Warning(
            "webProxy.ensure",
            "Scoped PAC ayarında sapma algılandı; seçili web hedefleri için yeniden uygulanıyor.",
            status.ToDiagnosticDetails());
        progress?.Report("Seçili web hedefleri için proxy kapsamı yenileniyor");

        await ApplyAsync(routingPlan, progress, cancellationToken);
        var refreshed = await GetStatusAsync(routingPlan, cancellationToken);
        if (refreshed.IsApplied)
        {
            _diagnostics.Info(
                "webProxy.ensure",
                "Scoped PAC ayarı yeniden doğrulandı.",
                refreshed.ToDiagnosticDetails());
            return refreshed;
        }

        throw new InvalidOperationException(
            "Seçili web hedefleri için scoped PAC ayarı doğrulanamadı: " +
            refreshed.Message);
    }

    public async Task<ScopedWebProxyStatus> GetStatusAsync(
        RoutingPlan routingPlan,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(routingPlan);
        cancellationToken.ThrowIfCancellationRequested();

        if (!routingPlan.RequiresWebProxy)
        {
            return ScopedWebProxyStatus.NotRequired();
        }

        var pacScript = await TryReadPacScriptAsync(cancellationToken);
        var proxyPort = TryReadProxyPortFromPac(pacScript);
        var expectedPacUrl = pacScript is not null && proxyPort is { } port
            ? PacEndpoint.CreateUrl(port, pacScript)
            : null;
        var proxyProcessRunning = _proxyProcess is not null && !_proxyProcess.HasExited;
        var pacFileExists = pacScript is not null;
        var stateFileExists = File.Exists(_paths.WebProxyStateFile);
        var state = ReadState();
        var currentAutoConfigUrl = _internetSettings.GetAutoConfigUrl();
        var stateOwnerValid = state is not null;
        var stateAppliedValid = expectedPacUrl is not null
            && state?.AppliedAutoConfigURL == expectedPacUrl;
        var autoConfigValid = expectedPacUrl is not null
            && currentAutoConfigUrl == expectedPacUrl;
        var isApplied = pacFileExists
            && stateFileExists
            && stateOwnerValid
            && stateAppliedValid
            && autoConfigValid
            && proxyProcessRunning
            && proxyPort is not null;

        var message = isApplied
            ? "Scoped PAC aktif ve seçili web hedefleri yerel proxyye yönleniyor."
            : CreateStatusMessage(
                pacFileExists,
                stateFileExists,
                stateOwnerValid,
                stateAppliedValid,
                autoConfigValid,
                proxyProcessRunning,
                proxyPort);

        return new ScopedWebProxyStatus(
            Required: true,
            IsApplied: isApplied,
            Message: message,
            ExpectedAutoConfigUrl: expectedPacUrl,
            CurrentAutoConfigUrl: currentAutoConfigUrl,
            PacFileExists: pacFileExists,
            StateFileExists: stateFileExists,
            ProxyProcessRunning: proxyProcessRunning,
            ProxyPort: proxyPort);
    }

    public async Task<ScopedWebProxyProof> VerifyTargetAccessAsync(
        RoutingPlan routingPlan,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(routingPlan);
        cancellationToken.ThrowIfCancellationRequested();

        if (!routingPlan.RequiresWebProxy)
        {
            return ScopedWebProxyProof.NotRequired();
        }

        var elapsed = Stopwatch.StartNew();
        var status = await GetStatusAsync(routingPlan, cancellationToken);
        if (!status.IsApplied)
        {
            return ScopedWebProxyProof.Failed(
                host: null,
                proxyPort: status.ProxyPort,
                "Scoped web proxy is not applied: " + status.Message)
                with
                {
                    ElapsedMilliseconds = (int)elapsed.ElapsedMilliseconds
                };
        }

        if (status.ProxyPort is not int proxyPort)
        {
            return ScopedWebProxyProof.Failed(
                host: null,
                proxyPort: null,
                "Scoped web proxy port could not be determined.")
                with
                {
                    ElapsedMilliseconds = (int)elapsed.ElapsedMilliseconds
                };
        }

        var probeTargets = EnumerateProbeTargets(routingPlan).ToArray();
        if (probeTargets.Length == 0)
        {
            return ScopedWebProxyProof.Failed(
                host: null,
                proxyPort,
                "No safe probe host is available for selected web targets.",
                requiredTargetCount: 0,
                verifiedTargetCount: 0)
                with
                {
                    ElapsedMilliseconds = (int)elapsed.ElapsedMilliseconds
                };
        }

        var proofResults = await VerifyProbeTargetsAsync(
            probeTargets,
            proxyPort,
            cancellationToken);
        var verifiedHosts = proofResults
            .Where(result => result.VerifiedHost is not null)
            .Select(result => result.TargetLabel + "=" + result.VerifiedHost)
            .ToArray();
        var verifiedTargetIds = proofResults
            .Where(result => result.VerifiedHost is not null)
            .Select(result => result.TargetId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var targetFailures = proofResults
            .Where(result => result.Failure is not null)
            .Select(result => result.TargetLabel + "=" + result.Failure)
            .ToArray();

        if (targetFailures.Length == 0)
        {
            var verified = ScopedWebProxyProof.VerifiedAll(
                verifiedHosts,
                proxyPort,
                probeTargets.Length,
                verifiedTargetIds)
                with
                {
                    ElapsedMilliseconds = (int)elapsed.ElapsedMilliseconds
                };
            _diagnostics.Info(
                "webProxy.proof",
                "Scoped web proxy target proof succeeded for all selected web targets.",
                verified.ToDiagnosticDetails());
            return verified;
        }

        var message = "Selected target proxy proof failed: " +
            string.Join("; ", targetFailures);
        var failed = ScopedWebProxyProof.Failed(
            host: null,
            proxyPort,
            message,
            requiredTargetCount: probeTargets.Length,
            verifiedTargetCount: verifiedHosts.Length,
            failedTargets: string.Join("; ", targetFailures))
            with
            {
                ElapsedMilliseconds = (int)elapsed.ElapsedMilliseconds
            };
        _diagnostics.Warning(
            "webProxy.proof",
            "Scoped web proxy target proof failed.",
            failed.ToDiagnosticDetails());
        return failed;
    }

    public async Task ClearAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            // Önce ayar geri alınır; tarayıcı kapanmış bir proxy'ye yönlenmez.
            RestorePacSetting();
        }
        finally
        {
            await StopProxyProcessAsync(cancellationToken);
            await StopOwnedOrphanProxyProcessesAsync(cancellationToken);
        }

        try
        {
            if (File.Exists(_paths.WebProxyPacFile))
            {
                File.Delete(_paths.WebProxyPacFile);
            }
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
            _diagnostics.Warning(
                "webProxy.clear",
                "PAC dosyası temizlenemedi.",
                new Dictionary<string, string?>
                {
                    ["diagnostic"] = exception.Message
                });
        }
    }

    public async ValueTask DisposeAsync()
    {
        await ClearAsync(CancellationToken.None);
        if (_deleteExecutableDirectoryOnDispose)
        {
            TryDeleteStagedExecutableDirectory();
        }
    }

    internal WindowsScopedWebProxyService(
        AppPaths paths,
        IInternetSettings internetSettings,
        IProcessLauncher processLauncher,
        string webProxyExecutable,
        Func<Stream, string, CancellationToken, Task<int?>> targetHttpsProofVerifier,
        IAstralDiagnostics? diagnostics = null,
        int preferredProxyPort = DefaultProxyPort,
        Action<string>? executableTrustVerifier = null,
        bool deleteExecutableDirectoryOnDispose = false,
        string? bundleExtractionBaseDirectory = null,
        TimeSpan? proxyListenTimeout = null,
        Func<int, CancellationToken, Task<bool>>? loopbackProbe = null)
        : this(
            paths,
            internetSettings,
            processLauncher,
            webProxyExecutable,
            diagnostics,
            preferredProxyPort,
            executableTrustVerifier,
            deleteExecutableDirectoryOnDispose,
            bundleExtractionBaseDirectory,
            proxyListenTimeout)
    {
        _loopbackProbe = loopbackProbe;
        _targetHttpsProofVerifier =
            targetHttpsProofVerifier
            ?? throw new ArgumentNullException(
                nameof(targetHttpsProofVerifier));
    }

    private void TryDeleteStagedExecutableDirectory()
    {
        var directory = Path.GetDirectoryName(_webProxyExecutable);
        if (string.IsNullOrWhiteSpace(directory)
            || !Directory.Exists(directory))
        {
            return;
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
            _diagnostics.Warning(
                "webProxy.stagingCleanup",
                "Korumalı WebProxy oturum klasörü temizlenemedi.",
                new Dictionary<string, string?>
                {
                    ["diagnostic"] = exception.Message
                });
        }
    }

    private static void PrepareBundleExtractionDirectory(string directory)
    {
        Directory.CreateDirectory(directory);
        if (new DirectoryInfo(directory).Attributes.HasFlag(
                FileAttributes.ReparsePoint))
        {
            throw new InvalidDataException(
                "Bundle extraction klasörü symlink veya reparse point olamaz.");
        }
    }

    private static bool IsChildPath(string parentPath, string candidatePath)
    {
        var parent = Path.GetFullPath(parentPath).TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(candidatePath);
        return candidate.StartsWith(parent, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<ProbeTarget> EnumerateProbeTargets(
        RoutingPlan routingPlan)
    {
        foreach (var target in routingPlan.SelectedTargets)
        {
            if (!target.HasWebScope)
            {
                continue;
            }

            var hosts = EnumerateTargetProbeHosts(target)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            yield return new ProbeTarget(
                target.Id,
                target.Label,
                hosts);
        }
    }

    private static IEnumerable<string> EnumerateTargetProbeHosts(
        TargetDefinition target)
    {
        if (target.Metadata.TryGetValue("probeHosts", out var rawHosts))
        {
            foreach (var rawHost in rawHosts.Split(
                     ';',
                     StringSplitOptions.RemoveEmptyEntries
                        | StringSplitOptions.TrimEntries))
            {
                var host = TryNormalizeProbeHost(rawHost);
                if (host is not null)
                {
                    yield return host;
                }
            }
        }

        if (target.Metadata.TryGetValue("launchUrl", out var launchUrl)
            && Uri.TryCreate(launchUrl, UriKind.Absolute, out var launchUri)
            && launchUri.Scheme == Uri.UriSchemeHttps)
        {
            var host = TryNormalizeProbeHost(launchUri.Host);
            if (host is not null)
            {
                yield return host;
            }
        }

        foreach (var domain in target.Domains)
        {
            if (domain.IsWildcard)
            {
                continue;
            }

            var host = TryNormalizeProbeHost(domain.Value);
            if (host is not null)
            {
                yield return host;
            }
        }
    }

    private static string? TryNormalizeProbeHost(string value)
    {
        try
        {
            if (value.Contains('*', StringComparison.Ordinal))
            {
                return null;
            }

            return DomainPattern.NormalizeHost(value);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private async Task<ScopedWebProxyProof> TryVerifySingleHostAsync(
        string host,
        int proxyPort,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(TargetProofTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeout.Token);
        try
        {
            using var client = new TcpClient();
            client.NoDelay = true;
            await client.ConnectAsync(
                IPAddress.Loopback,
                proxyPort,
                linked.Token);
            await using var stream = client.GetStream();
            var request = Encoding.ASCII.GetBytes(
                "CONNECT " + host + ":443 HTTP/1.1\r\n" +
                "Host: " + host + ":443\r\n" +
                "User-Agent: Astral-Probe\r\n" +
                "Proxy-Connection: close\r\n\r\n");
            await stream.WriteAsync(request, linked.Token);
            var responseHeader = await ReadProxyResponseHeaderAsync(
                stream,
                linked.Token);
            var statusCode = TryParseHttpStatusCode(responseHeader);
            if (statusCode != 200)
            {
                return ScopedWebProxyProof.Failed(
                    host,
                    proxyPort,
                    "Proxy CONNECT returned HTTP " +
                    (statusCode?.ToString(CultureInfo.InvariantCulture) ?? "unknown") +
                    ".",
                    statusCode);
            }

            var targetStatusCode = await _targetHttpsProofVerifier(
                stream,
                host,
                linked.Token);
            return targetStatusCode is >= 200 and < 500
                ? ScopedWebProxyProof.Verified(
                    host,
                    proxyPort,
                    "Scoped web proxy end-to-end TLS/HTTP proof succeeded.",
                    targetStatusCode.Value)
                : ScopedWebProxyProof.Failed(
                    host,
                    proxyPort,
                    "Target HTTPS request returned HTTP " +
                    (targetStatusCode?.ToString(CultureInfo.InvariantCulture)
                        ?? "unknown") +
                    ".",
                    targetStatusCode);
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested)
        {
            return ScopedWebProxyProof.Failed(
                host,
                proxyPort,
                "Proxy end-to-end TLS/HTTP proof timed out.");
        }
        catch (Exception exception)
            when (exception is IOException
                or SocketException
                or InvalidOperationException
                or AuthenticationException)
        {
            var diagnostic = exception is AuthenticationException
                    && exception.InnerException is not null
                ? exception.Message + " " + exception.InnerException.Message
                : exception.Message ?? exception.GetType().Name;
            return ScopedWebProxyProof.Failed(
                host,
                proxyPort,
                "Proxy end-to-end TLS/HTTP proof failed: " +
                (AstralDiagnostics.RedactForLog(
                    diagnostic)
                    ?? exception.GetType().Name) +
                ".");
        }
    }

    private static async Task<int?> VerifyTargetHttpsAsync(
        Stream stream,
        string host,
        CancellationToken cancellationToken)
    {
        await using var tlsStream = new SslStream(
            stream,
            leaveInnerStreamOpen: false);
        await tlsStream.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions
            {
                TargetHost = host,
                EnabledSslProtocols = SslProtocols.None
            },
            cancellationToken);
        var targetRequest = Encoding.ASCII.GetBytes(
            "GET / HTTP/1.1\r\n" +
            "Host: " + host + "\r\n" +
            "User-Agent: Astral-Probe\r\n" +
            "Accept: */*\r\n" +
            "Connection: close\r\n\r\n");
        await tlsStream.WriteAsync(targetRequest, cancellationToken);
        var targetResponseHeader = await ReadProxyResponseHeaderAsync(
            tlsStream,
            cancellationToken);
        return TryParseHttpStatusCode(targetResponseHeader);
    }

    private async Task<ProbeTargetResult> VerifyProbeTargetAsync(
        ProbeTarget target,
        int proxyPort,
        CancellationToken cancellationToken)
    {
        var probeFailures = new List<string>();
        foreach (var host in target.Hosts.Take(MaxProbeHostsPerTarget))
        {
            var proof = await TryVerifySingleHostAsync(
                host,
                proxyPort,
                cancellationToken);
            if (proof.IsVerified)
            {
                return ProbeTargetResult.Verified(target, host);
            }

            probeFailures.Add(CreateProbeFailureSummary(proof));
        }

        return ProbeTargetResult.Failed(
            target,
            probeFailures.Count == 0
                ? "no-safe-probe-host"
                : string.Join(",", probeFailures));
    }

    private async Task<IReadOnlyList<ProbeTargetResult>> VerifyProbeTargetsAsync(
        IReadOnlyList<ProbeTarget> probeTargets,
        int proxyPort,
        CancellationToken cancellationToken)
    {
        var pending = probeTargets.ToDictionary(
            target => target.Id,
            StringComparer.OrdinalIgnoreCase);
        var verified = new List<ProbeTargetResult>();
        var lastFailures = Array.Empty<ProbeTargetResult>();

        for (var attempt = 1;
             attempt <= MaxTargetProofAttempts && pending.Count > 0;
             attempt++)
        {
            var results = await VerifyProbeTargetBatchAsync(
                pending.Values.ToArray(),
                proxyPort,
                cancellationToken);

            foreach (var result in results)
            {
                if (result.VerifiedHost is null)
                {
                    continue;
                }

                verified.Add(result);
                pending.Remove(result.TargetId);
            }

            lastFailures = results
                .Where(result => result.VerifiedHost is null)
                .ToArray();

            if (pending.Count > 0 && attempt < MaxTargetProofAttempts)
            {
                await Task.Delay(TargetProofRetryDelay, cancellationToken);
            }
        }

        return verified
            .Concat(lastFailures.Where(failure => pending.ContainsKey(failure.TargetId)))
            .ToArray();
    }

    private async Task<IReadOnlyList<ProbeTargetResult>> VerifyProbeTargetBatchAsync(
        IReadOnlyList<ProbeTarget> targets,
        int proxyPort,
        CancellationToken cancellationToken)
    {
        using var gate = new SemaphoreSlim(MaxConcurrentProbeTargets);
        var tasks = targets.Select(async target =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                return await VerifyProbeTargetAsync(
                    target,
                    proxyPort,
                    cancellationToken);
            }
            finally
            {
                gate.Release();
            }
        });

        return await Task.WhenAll(tasks);
    }

    private static async Task<string> ReadProxyResponseHeaderAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        const int maxHeaderBytes = 8 * 1024;
        var buffer = new byte[256];
        using var memory = new MemoryStream();
        while (memory.Length < maxHeaderBytes)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            memory.Write(buffer, 0, read);
            if (EndsWithHeaderTerminator(memory))
            {
                break;
            }
        }

        return Encoding.ASCII.GetString(memory.ToArray());
    }

    private static bool EndsWithHeaderTerminator(MemoryStream memory)
    {
        if (memory.Length < 4)
        {
            return false;
        }

        var buffer = memory.GetBuffer();
        var offset = (int)memory.Length - 4;
        return buffer[offset] == '\r'
            && buffer[offset + 1] == '\n'
            && buffer[offset + 2] == '\r'
            && buffer[offset + 3] == '\n';
    }

    private static int? TryParseHttpStatusCode(string responseHeader)
    {
        var firstLine = responseHeader.Split(
            ["\r\n", "\n"],
            StringSplitOptions.None).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(firstLine))
        {
            return null;
        }

        var parts = firstLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2
            && int.TryParse(
                parts[1],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var statusCode)
            ? statusCode
            : null;
    }

    private static string CreateProbeFailureSummary(ScopedWebProxyProof proof)
    {
        var host = string.IsNullOrWhiteSpace(proof.Host)
            ? "unknown-host"
            : proof.Host;
        return host + "=" + proof.Message;
    }

    private sealed record ProbeTarget(
        string Id,
        string Label,
        IReadOnlyList<string> Hosts);

    private sealed record ProbeTargetResult(
        string TargetId,
        string TargetLabel,
        string? VerifiedHost,
        string? Failure)
    {
        public static ProbeTargetResult Verified(ProbeTarget target, string host) =>
            new(target.Id, target.Label, host, null);

        public static ProbeTargetResult Failed(ProbeTarget target, string failure) =>
            new(target.Id, target.Label, null, failure);
    }

    private async Task StopProxyProcessAsync(CancellationToken cancellationToken)
    {
        if (_proxyProcess is null)
        {
            return;
        }

        _proxyProcess.Exited -= OnProxyProcessExited;
        await _proxyProcess.StopAsync(TimeSpan.FromSeconds(2), cancellationToken);
        await _proxyProcess.DisposeAsync();
        _proxyProcess = null;
    }

    private async Task StopOwnedOrphanProxyProcessesAsync(CancellationToken cancellationToken)
    {
        var currentProxyProcessId = _proxyProcess?.ProcessId;
        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName(
                Path.GetFileNameWithoutExtension(_webProxyExecutable));
        }
        catch (Exception exception)
            when (exception is InvalidOperationException
                or System.ComponentModel.Win32Exception)
        {
            _diagnostics.Warning(
                "webProxy.orphan",
                "Astral web proxy surec listesi okunamadi.",
                new Dictionary<string, string?>
                {
                    ["diagnostic"] = exception.Message
                });
            return;
        }

        foreach (var process in processes)
        {
            using (process)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (currentProxyProcessId == process.Id
                    || !IsSameExecutablePath(process, _webProxyExecutable))
                {
                    continue;
                }

                try
                {
                    _diagnostics.Warning(
                        "webProxy.orphan",
                        "Onceki oturumdan kalan Astral.WebProxy sureci kapatiliyor.",
                        new Dictionary<string, string?>
                        {
                            ["processId"] = process.Id.ToString(CultureInfo.InvariantCulture)
                        });
                    process.Kill(entireProcessTree: true);
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                        cancellationToken,
                        timeout.Token);
                    await process.WaitForExitAsync(linked.Token);
                }
                catch (OperationCanceledException)
                    when (!cancellationToken.IsCancellationRequested)
                {
                    _diagnostics.Warning(
                        "webProxy.orphan",
                        "Astral.WebProxy orphan sureci kapanma zaman asimina ugradi.",
                        new Dictionary<string, string?>
                        {
                            ["processId"] = process.Id.ToString(CultureInfo.InvariantCulture)
                        });
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException
                        or System.ComponentModel.Win32Exception)
                {
                    _diagnostics.Warning(
                        "webProxy.orphan",
                        "Astral.WebProxy orphan sureci kapatilamadi.",
                        new Dictionary<string, string?>
                        {
                            ["processId"] = process.Id.ToString(CultureInfo.InvariantCulture),
                            ["diagnostic"] = exception.Message
                        });
                }
            }
        }
    }

    private static bool IsSameExecutablePath(Process process, string executablePath)
    {
        try
        {
            var processPath = process.MainModule?.FileName;
            return !string.IsNullOrWhiteSpace(processPath)
                && string.Equals(
                    Path.GetFullPath(processPath),
                    Path.GetFullPath(executablePath),
                    StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception)
            when (exception is InvalidOperationException
                or NotSupportedException
                or System.ComponentModel.Win32Exception
                or IOException)
        {
            return false;
        }
    }

    private async Task EnsureProxyProcessStartedAsync(
        int proxyPort,
        CancellationToken cancellationToken)
    {
        if (_proxyProcess is null)
        {
            throw new InvalidOperationException(
                "Astral yerel web proxy başlatılamadı.");
        }

        await Task.Delay(ProcessStartupValidationDelay, cancellationToken);
        var waited = Stopwatch.StartNew();
        Stopwatch? listeningSince = null;
        while (!_proxyProcess.HasExited)
        {
            if (_proxyListenTimeout == TimeSpan.Zero
                || await IsProxyReachableAsync(proxyPort, cancellationToken))
            {
                return;
            }

            if (!IsListeningOnLoopback(proxyPort))
            {
                listeningSince = null;
            }
            else if ((listeningSince ??= Stopwatch.StartNew()).Elapsed
                >= (_proxyListenTimeout < UnreachablePortTimeout
                    ? _proxyListenTimeout
                    : UnreachablePortTimeout))
            {
                await StopProxyProcessAsync(cancellationToken);
                throw new LoopbackPortUnreachableException(
                    "Astral yerel web proxy başlatılamadı. " +
                    $"Port {proxyPort.ToString(CultureInfo.InvariantCulture)} dinliyor ancak " +
                    "bağlantı kabul etmedi; güvenlik yazılımı yerel bağlantıyı engelliyor olabilir.");
            }

            if (waited.Elapsed >= _proxyListenTimeout)
            {
                await StopProxyProcessAsync(cancellationToken);
                throw new InvalidOperationException(
                    "Astral yerel web proxy başlatılamadı. Süreç açıldı ancak " +
                    $"{_proxyListenTimeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} saniye içinde bağlantı kabul etmedi.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }

        var exitCode = _proxyProcess.ExitCode;
        await StopProxyProcessAsync(cancellationToken);
        throw new InvalidOperationException(
            "Astral yerel web proxy başlatılamadı. " +
            $"Port {proxyPort.ToString(CultureInfo.InvariantCulture)} dinlenemedi; " +
            "önceki oturumdan kalan proxy süreci veya başka bir yerel servis portu kullanıyor olabilir. " +
            $"Çıkış kodu: {exitCode?.ToString(CultureInfo.InvariantCulture) ?? "bilinmiyor"}.");
    }

    private async Task<bool> IsProxyReachableAsync(
        int port,
        CancellationToken cancellationToken)
    {
        if (_loopbackProbe is not null)
        {
            return await _loopbackProbe(port, cancellationToken);
        }

        // Portu araya giren başka bir süreç dinliyorsa PAC ona yönlendirilmez.
        return await CanConnectLoopbackAsync(port, cancellationToken)
            && _proxyProcess is not null
            && LoopbackListener.GetOwnerProcessId(port) == _proxyProcess.ProcessId;
    }

    private void OnProxyProcessExited(object? sender, EventArgs e) =>
        ProxyExited?.Invoke(this, EventArgs.Empty);

    private static async Task<bool> CanConnectLoopbackAsync(
        int port,
        CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
            return true;
        }
        catch (Exception exception)
            when (exception is SocketException
                || exception is OperationCanceledException
                    && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private void ApplyPacSetting(string pacUrl)
    {
        var current = _internetSettings.GetAutoConfigUrl();
        var state = ReadState();

        // Yeniden uygulamada mevcut adres zaten Astral'ındır; kullanıcının asıl
        // PAC adresi yalnız kayıtlı durumda bulunur ve korunmalıdır.
        var previous = IsAstralPacUrl(current)
            || state is not null && current == state.AppliedAutoConfigURL
                ? state?.PreviousAutoConfigURL
                : current;
        if (IsAstralPacUrl(previous) || string.IsNullOrWhiteSpace(previous))
        {
            previous = null;
        }

        var temporaryPath = _paths.WebProxyStateFile + ".tmp";
        File.WriteAllText(
            temporaryPath,
            JsonSerializer.Serialize(
                new PacState("Astral", pacUrl, previous),
                StateJsonOptions));
        File.Move(temporaryPath, _paths.WebProxyStateFile, overwrite: true);
        _internetSettings.SetAutoConfigUrl(pacUrl);
    }

    private void RestorePacSetting()
    {
        var current = _internetSettings.GetAutoConfigUrl();
        var state = ReadState();
        if (IsAstralPacUrl(current)
            || state is not null
                && !string.IsNullOrWhiteSpace(current)
                && current == state.AppliedAutoConfigURL)
        {
            _internetSettings.SetAutoConfigUrl(
                IsAstralPacUrl(state?.PreviousAutoConfigURL)
                    ? null
                    : state?.PreviousAutoConfigURL);
        }

        if (File.Exists(_paths.WebProxyStateFile))
        {
            File.Delete(_paths.WebProxyStateFile);
        }
    }

    private PacState? ReadState()
    {
        try
        {
            if (!File.Exists(_paths.WebProxyStateFile))
            {
                return null;
            }

            var state = JsonSerializer.Deserialize<PacState>(
                File.ReadAllText(_paths.WebProxyStateFile),
                StateJsonOptions);
            return state?.Owner == "Astral" ? state : null;
        }
        catch (Exception exception)
            when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            _diagnostics.Warning(
                "webProxy.state",
                "PAC durum dosyası okunamadı.",
                new Dictionary<string, string?>
                {
                    ["diagnostic"] = exception.Message
                });
            return null;
        }
    }

    private bool IsAstralPacUrl(string? url)
    {
        // file:// adresleri v2.2.45 ve öncesinden kalmış olabilir.
        return PacEndpoint.IsPacUrl(url)
            || string.Equals(
                url,
                new Uri(_paths.WebProxyPacFile).AbsoluteUri,
                StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                url,
                new Uri(GetLegacySharedPacFile()).AbsoluteUri,
                StringComparison.OrdinalIgnoreCase);
    }

    private static int SelectAvailableProxyPort(int preferredPort)
    {
        if (CanBindLoopback(preferredPort))
        {
            return preferredPort;
        }

        return SelectEphemeralProxyPort();
    }

    private static int SelectEphemeralProxyPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static bool IsListeningOnLoopback(int port)
    {
        try
        {
            return IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveTcpListeners()
                .Any(endpoint => endpoint.Port == port
                    && endpoint.Address.Equals(IPAddress.Loopback));
        }
        catch (NetworkInformationException)
        {
            return false;
        }
    }

    private sealed class LoopbackPortUnreachableException(string message)
        : InvalidOperationException(message);

    private static bool CanBindLoopback(int port)
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private string GetLegacySharedPacFile()
    {
        return Path.Combine(
            _paths.SharedDataDirectory,
            "web-proxy",
            "astral-scoped.pac");
    }

    private async Task<string?> TryReadPacScriptAsync(CancellationToken cancellationToken)
    {
        try
        {
            return File.Exists(_paths.WebProxyPacFile)
                ? await File.ReadAllTextAsync(_paths.WebProxyPacFile, cancellationToken)
                : null;
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int? TryReadProxyPortFromPac(string? script)
    {
        if (script is null)
        {
            return null;
        }

        const string marker = "PROXY 127.0.0.1:";
        var markerIndex = script.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (markerIndex < 0)
        {
            return null;
        }

        var start = markerIndex + marker.Length;
        var end = start;
        while (end < script.Length && char.IsDigit(script[end]))
        {
            end++;
        }

        if (end == start)
        {
            return null;
        }

        return int.TryParse(
            script[start..end],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var port)
            && port is > 0 and <= 65535
                ? port
                : null;
    }

    private static string CreateStatusMessage(
        bool pacFileExists,
        bool stateFileExists,
        bool stateOwnerValid,
        bool stateAppliedValid,
        bool autoConfigValid,
        bool proxyProcessRunning,
        int? proxyPort)
    {
        var missing = new List<string>();
        if (!pacFileExists)
        {
            missing.Add("PAC dosyası yok");
        }

        if (!stateFileExists)
        {
            missing.Add("PAC state dosyası yok");
        }
        else
        {
            if (!stateOwnerValid)
            {
                missing.Add("PAC state sahibi geçersiz");
            }

            if (!stateAppliedValid)
            {
                missing.Add("PAC state URL eşleşmiyor");
            }
        }

        if (!autoConfigValid)
        {
            missing.Add("Windows AutoConfigURL seçili PAC'a işaret etmiyor");
        }

        if (!proxyProcessRunning)
        {
            missing.Add("Astral.WebProxy süreci çalışmıyor");
        }

        if (proxyPort is null)
        {
            missing.Add("PAC içinden yerel proxy portu okunamadı");
        }

        return "Scoped PAC doğrulanamadı: " + string.Join("; ", missing) + ".";
    }

    private sealed record PacState(
        string? Owner = null,
        string? AppliedAutoConfigURL = null,
        string? PreviousAutoConfigURL = null);
}
