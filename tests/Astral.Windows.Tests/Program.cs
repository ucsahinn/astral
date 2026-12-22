using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Astral.App;
using Astral.App.Installation;
using Astral.App.Security;
using Astral.Core.Configuration;
using Astral.Core.Connection;
using Astral.Core.Diagnostics;
using Astral.Core.Discord;
using Astral.Core.Firewall;
using Astral.Core.Infrastructure;
using Astral.Core.Maintenance;
using Astral.Core.Provisioning;
using Astral.Core.Targets;
using Astral.Core.Updates;
using Astral.Core.WireSock;

if (!OperatingSystem.IsWindows())
{
    Console.WriteLine("ATLANDI Windows paket doğrulama testleri Windows gerektirir.");
    return 0;
}

var verifier = new WireSockPackageVerifier();

if (args.Length == 1 && args[0] == "--window-lifetime")
{
    RunWindowLifetimeOnly();
    return 0;
}

if (args.Length == 1)
{
    verifier.VerifyInstaller(Path.GetFullPath(args[0]));
    Console.WriteLine("GEÇTİ Resmi WireSock kurucu güven doğrulaması");
    return 0;
}

{
    var self = Environment.ProcessPath!;
    if (!Astral.App.Installation.StartMenuShortcutService.ShouldRepoint(null, self)
        || !Astral.App.Installation.StartMenuShortcutService.ShouldRepoint(@"C:\yok\Astral.exe", self)
        || Astral.App.Installation.StartMenuShortcutService.ShouldRepoint(self, self))
    {
        throw new InvalidOperationException("Başlat menüsü kısayol yönlendirme kuralı beklenmedik sonuç verdi.");
    }
    Console.WriteLine("GEÇTİ Başlat menüsü kısayol yönlendirme kuralı");
    var junctionProbe = Path.Combine(Path.GetTempPath(), "astral-junction-" + Guid.NewGuid().ToString("N"));
    var junctionTarget = Directory.CreateDirectory(junctionProbe + "-target").FullName;
    using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe")
    {
        ArgumentList = { "/c", "mklink", "/J", junctionProbe, junctionTarget },
        UseShellExecute = false,
        RedirectStandardOutput = true,
        CreateNoWindow = true
    })!)
    {
        mklink.WaitForExit();
        if (mklink.ExitCode != 0)
        {
            throw new InvalidOperationException("Test junction oluşturulamadı.");
        }
    }
    try
    {
        if (!Astral.App.Installation.StartMenuShortcutService.HasReparsePointInPath(Path.Combine(junctionProbe, "Astral VPN.lnk"))
            || Astral.App.Installation.StartMenuShortcutService.HasReparsePointInPath(Path.Combine(junctionTarget, "Astral VPN.lnk")))
        {
            throw new InvalidOperationException("Başlat menüsü kısayolu bağlantı (reparse point) içeren yolu reddetmedi.");
        }
    }
    finally
    {
        Directory.Delete(junctionProbe);
        Directory.Delete(junctionTarget);
    }
    Console.WriteLine("GEÇTİ Başlat menüsü kısayolu bağlantılı yolu reddeder");
}

static void RunWindowLifetimeOnly()
{
    WindowsPresentationEnvironment.EnsureProcessEnvironment();
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        try
        {
            var application = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(
                    "pack://application:,,,/Astral;component/Resources/Theme.xaml",
                    UriKind.Absolute)
            });
            application.Startup += (_, _) =>
            {
                try
                {
                    VerifyWindowLifetimeBehavior();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    application.Shutdown();
                }
            };
            application.Run();
        }
        catch (Exception exception)
        {
            failure ??= exception;
        }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    if (failure is not null)
    {
        ExceptionDispatchInfo.Capture(failure).Throw();
    }
}

VerifyScopedProxyFallbackMessageStaysTurkish();
VerifyUnsignedReleaseTrustDiagnosticIsHonest();
VerifyStartupArgumentsAreRedacted();
VerifyPortablePackageSelfTestUsesRelativeUnicodePath();
RenderWindows();

var temporaryFile = Path.Combine(
    Path.GetTempPath(),
    $"Astral-unsigned-{Guid.NewGuid():N}.exe");

try
{
    await File.WriteAllTextAsync(temporaryFile, "authenticode-imzali-olmayan-paket");

    try
    {
        verifier.VerifyInstaller(temporaryFile);
    }
    catch (InvalidDataException)
    {
        Console.WriteLine("GEÇTİ İmzasız WireSock paketi reddedildi");
        return 0;
    }

    Console.Error.WriteLine("KALDI İmzasız WireSock paketi kabul edildi");
    return 1;
}
finally
{
    File.Delete(temporaryFile);
}

static void VerifyPortablePackageSelfTestUsesRelativeUnicodePath()
{
    var root = Path.Combine(
        Path.GetTempPath(),
        $"Astral Taşınabilir Şüphe {Guid.NewGuid():N}");
    var requiredPaths = new[]
    {
        "Astral.Updater.exe",
        "Astral.WebProxy.exe",
        Path.Combine("Assets", "background.mp4"),
        Path.Combine("installers", "wiresock-vpn-client-x64-1.4.7.1.msi"),
        "astral.update-manifest.json"
    };

    try
    {
        foreach (var relativePath in requiredPaths)
        {
            var path = Path.Combine(root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "portable");
        }

        PortablePackageSelfTest.Verify(root);
        File.Delete(Path.Combine(
            root,
            "installers",
            "wiresock-vpn-client-x64-1.4.7.1.msi"));
        PortablePackageSelfTest.Verify(root);
        File.Delete(Path.Combine(root, "Astral.WebProxy.exe"));
        try
        {
            PortablePackageSelfTest.Verify(root);
            throw new InvalidOperationException("Eksik companion portable self-test tarafından kabul edildi.");
        }
        catch (FileNotFoundException)
        {
        }

        Console.WriteLine("GEÇTİ Portable başlangıç self-test'i göreli Unicode yolda zorunlu dosyaları doğrular");
    }
    finally
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

static void RenderWindows()
{
    WindowsPresentationEnvironment.EnsureProcessEnvironment();

    Exception? failure = null;
    var thread = new Thread(() =>
    {
        try
        {
            var application = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(
                    "pack://application:,,,/Astral;component/Resources/Theme.xaml",
                    UriKind.Absolute)
            });

            application.Startup += (_, _) =>
            {
                try
                {
                    // Sonuç, testi çalıştıran ekranın boyutuna bağlı olmasın.
                    MainWindow.WorkAreaOverrideForTesting = new Size(1920, 1040);
                    VerifyPackagedBackgroundVideoOpensSmoothly();
                    RenderMainWindow();
                    VerifyBackgroundVideoRespectsReducedMotion();
                    VerifyBackgroundVideoFailureUsesNeutralFallback();
                    VerifyConnectedTargetCardsRequireProbeEvidence();
                    VerifyQueuedSnapshotsDoNotOverwriteDirectUiState();
                    VerifyStartupUpdateCheckShowsAvailableUpdate();
                    VerifyStartupUpdateFailureLeavesRetryAvailable();
                    VerifyConnectCanBeCancelledFromToggle();
                    VerifyMaintenanceBlocksCloseAndControls();
                    VerifyWindowScalesToSmallWorkArea();
                    VerifyStartupTaskDefinition();
                    VerifyWindowLifetimeBehavior();
                    VerifySingleInstanceMessageIncludesProcessHint();
                    VerifyPortableInstallDiagnosticsSanitizesLegacyBrand();
                    RenderConsentWindow();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    application.Shutdown();
                }
            };

            application.Run();
        }
        catch (Exception exception)
        {
            failure ??= exception;
        }
    });

    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();

    if (failure is not null)
    {
        ExceptionDispatchInfo.Capture(failure).Throw();
    }
}

static void VerifyStartupArgumentsAreRedacted()
{
    var safe = App.FormatStartupArgumentsForDiagnostics(
        ["--background-start", "--token", "super-secret-value"]);

    Assert(safe.Contains("--background-start", StringComparison.Ordinal));
    Assert(safe.Contains("unknown-argument-count=2", StringComparison.Ordinal));
    Assert(!safe.Contains("--token", StringComparison.OrdinalIgnoreCase));
    Assert(!safe.Contains("super-secret-value", StringComparison.Ordinal));

    var repeatedSafeSwitch = App.FormatStartupArgumentsForDiagnostics(
        ["--background-start", "--background-start"]);
    Assert(repeatedSafeSwitch == "--background-start");
    Console.WriteLine("GEÇTİ Başlangıç argümanları tanılama kaydında redakte edilir");
}

static void VerifyUnsignedReleaseTrustDiagnosticIsHonest()
{
    var method = typeof(App).GetMethod(
        "CreateReleaseTrustDiagnosticForTesting",
        BindingFlags.Static | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("Release trust tanı üreticisi bulunamadı.");

    var message = (string?)method.Invoke(null, [false])
        ?? throw new InvalidOperationException("Release trust tanısı üretilemedi.");
    Assert(message.Contains("desteklenen imzasız resmi sürüm", StringComparison.OrdinalIgnoreCase));
    Assert(message.Contains("yerel geliştirme derlemesi", StringComparison.OrdinalIgnoreCase));
    Assert(!message.Contains("workflow", StringComparison.OrdinalIgnoreCase));
    Assert(!message.Contains("reddeder", StringComparison.OrdinalIgnoreCase));

    Console.WriteLine("GEÇTİ İmzasız paket tanısı resmi sürüm ile geliştirme derlemesini dürüstçe ayırdı");
}

static void VerifyScopedProxyFallbackMessageStaysTurkish()
{
    var registry = TargetRegistry.CreateDefault();
    Assert(registry.TryGet(TargetIds.Pastebin, out var target));
    var method = typeof(MainWindow).GetMethod(
        "ProbeTargetHostsViaScopedProxyAsync",
        BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new MissingMethodException(
            typeof(MainWindow).FullName,
            "ProbeTargetHostsViaScopedProxyAsync");

    var task = (Task)(method.Invoke(
        null,
        [target, Array.Empty<string>(), 0, CancellationToken.None])
        ?? throw new InvalidOperationException("Scoped proxy probe task olusturulmadi."));
    task.GetAwaiter().GetResult();

    var tuple = task.GetType().GetProperty("Result")?.GetValue(task)
        ?? throw new InvalidOperationException("Scoped proxy probe sonucu okunamadi.");
    var result = tuple.GetType().GetField("Item2")?.GetValue(tuple)
        ?? throw new InvalidOperationException("Scoped proxy hedef sonucu okunamadi.");
    var message = result.GetType().GetProperty("Message")?.GetValue(result) as string;

    Assert(message == "CONNECT 443 rota doğrulanamadı.");
    Console.WriteLine("GEÇTİ Scoped proxy fallback metni Türkçe kaldı");
}

static void VerifyPackagedBackgroundVideoOpensSmoothly()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var previousVideoSetting = Environment.GetEnvironmentVariable(
        "ASTRAL_DISABLE_BACKGROUND_VIDEO");
    try
    {
        Environment.SetEnvironmentVariable(
            "ASTRAL_DISABLE_BACKGROUND_VIDEO",
            null);
        MainWindow.IsReducedMotionPreferredOverrideForTesting = () => false;

        var videoPath = MainWindow.GetLocalBackgroundVideoPathForTesting();
        var video = new FileInfo(videoPath);
        Assert(video.Exists);
        Assert(video.Length > 0 && video.Length < 2_000_000);

        window = CreateMainWindow(root);
        window.Show();
        window.UpdateLayout();
        PumpDispatcherUntil(
            () => window.IsBackgroundVideoStartedForTesting,
            TimeSpan.FromSeconds(8));

        var backgroundVideo = FindVisualChildren<MediaElement>(window).Single();
        Assert(backgroundVideo.Source is { IsFile: true });
        Assert(backgroundVideo.Visibility == Visibility.Visible);
        Assert(!window.IsBackgroundVideoOpeningForTesting);
    }
    finally
    {
        MainWindow.IsReducedMotionPreferredOverrideForTesting = null;
        ForceCloseWindow(window);
        Environment.SetEnvironmentVariable(
            "ASTRAL_DISABLE_BACKGROUND_VIDEO",
            previousVideoSetting);
        Directory.Delete(root, recursive: true);
    }

    Console.WriteLine("GEÇTİ Paketli yerel arka plan videosu akıcı oynatım için açıldı");
}

static void RenderMainWindow()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var previousVideoSetting = Environment.GetEnvironmentVariable(
        "ASTRAL_DISABLE_BACKGROUND_VIDEO");
    var localBackgroundVideoPath = MainWindow.GetLocalBackgroundVideoPathForTesting();

    try
    {
        Environment.SetEnvironmentVariable(
            "ASTRAL_DISABLE_BACKGROUND_VIDEO",
            "1");
        if (File.Exists(localBackgroundVideoPath))
        {
            File.Delete(localBackgroundVideoPath);
        }

        window = CreateMainWindow(root);
        window.Show();
        window.UpdateLayout();
        SaveWindowPng(window, Path.Combine(
            FindRepositoryRoot(),
            "artifacts",
            "ui-main-window-v2.3.0.png"));

        Assert(window.ResizeMode == ResizeMode.NoResize);
        Assert(window.Width == 1280);
        Assert(window.Height == 720);
        Assert(window.MinWidth == 1280);
        Assert(window.MinHeight == 720);
        Assert(window.MaxWidth == 1280);
        Assert(window.MaxHeight == 720);
        Assert(window.WindowState == WindowState.Normal);

        var backgroundVideo = FindVisualChildren<MediaElement>(window).Single();
        Assert(backgroundVideo.Visibility == Visibility.Collapsed);
        Assert(backgroundVideo.Source is null);
        Assert(MainWindow.BackgroundVideoStartPriorityForTesting == DispatcherPriority.ContextIdle);
        Assert(FindVisualChildren<System.Windows.Shapes.Rectangle>(window)
            .Count(rectangle => !rectangle.IsHitTestVisible
                && rectangle.CacheMode is BitmapCache) >= 5);

        var text = string.Join(
            "\n",
            FindVisualChildren<TextBlock>(window)
                .Where(block => block.IsVisible)
                .Select(block => block.Text));
        Assert(text.Contains("Astral VPN", StringComparison.Ordinal));
        Assert(text.Contains("Seçili hedef VPN kapsamı hazır", StringComparison.Ordinal));
        Assert(text.Contains("Hedef kapsamı", StringComparison.Ordinal));
        Assert(text.Contains("Desteklenen hedefler", StringComparison.Ordinal));
        Assert(!text.Contains("TÜNEL KAPSAMI", StringComparison.Ordinal));
        Assert(!text.Contains("Hedefleri Seç", StringComparison.Ordinal));
        Assert(!text.Contains("Hedef Merkezi", StringComparison.Ordinal));
        Assert(!text.Contains("Özel EXE", StringComparison.Ordinal));
        Assert(!text.Contains("Özel Domain", StringComparison.Ordinal));
        Assert(!text.Contains("Tarayıcı modu", StringComparison.Ordinal));
        Assert(text.Contains("İŞLETİM MERKEZİ", StringComparison.Ordinal));
        Assert(text.Contains("Arka plan", StringComparison.Ordinal));
        Assert(text.Contains("Başlangıç", StringComparison.Ordinal));
        Assert(text.Contains("Hedef testi", StringComparison.Ordinal));
        Assert(text.Contains("Debug", StringComparison.Ordinal));
        Assert(text.Contains("Ayrıntılı tanı kapalı.", StringComparison.Ordinal));
        Assert(!text.Contains("Rapor hazırla", StringComparison.Ordinal));
        Assert(text.Contains("Bağlanınca seçili hedefleri ölçer.", StringComparison.Ordinal));
        Assert(!text.Contains("Hızlı Test", StringComparison.Ordinal));
        Assert(!text.Contains("Hedef testi:", StringComparison.Ordinal));
        Assert(!text.Contains("Kapsam durumu:", StringComparison.Ordinal));
        Assert(text.Contains("Hazır", StringComparison.Ordinal));
        Assert(text.Contains("Astral Bağlı Değil", StringComparison.Ordinal));
        Assert(!text.Contains("Rapor alt bardan.", StringComparison.Ordinal));
        var buttonNames = FindVisualChildren<Button>(window)
            .Where(button => button.Visibility == Visibility.Visible)
            .Select(AutomationProperties.GetName)
            .Where(content => !string.IsNullOrWhiteSpace(content))
            .ToArray();
        Assert(buttonNames.Contains("Astral onar"));
        Assert(buttonNames.Contains("Profil temizle"));
        Assert(buttonNames.Contains("Tanı paketi oluştur"));
        Assert(buttonNames.Contains("Seçili hedeflerde bağlantı testini başlat"));
        Assert(!buttonNames.Contains("Tanılama geçmişini aç"));
        Assert(!buttonNames.Contains("Tanılama raporu hazırla"));
        Assert(buttonNames.Contains("Sürüm notlarını aç"));
        Assert(!buttonNames.Any(button => button.Contains("WireSock", StringComparison.OrdinalIgnoreCase)));
        Assert(buttonNames.Any(button =>
            button.Contains("Güncelleme", StringComparison.Ordinal)));
        Assert(!buttonNames.Contains("Yükle"));
        var updateButton = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "AutoUpdateButton");
        Assert(updateButton.Visibility == Visibility.Visible);
        var targetTestButton = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "TargetTestButton");
        Assert(!targetTestButton.IsEnabled);
        Assert(targetTestButton.ToolTip?.ToString() == "Önce Astral bağlantısını açın.");
        Assert(ToolTipService.GetShowOnDisabled(targetTestButton) == true);
        Assert(ToolTipService.GetShowsToolTipOnKeyboardFocus(targetTestButton) == true);
        var targetTestStatusText = FindVisualChildren<TextBlock>(window)
            .Single(block => block.Name == "TargetTestStatusText");
        Assert(targetTestStatusText.Text == "Bekliyor");
        var targetTestCard = FindVisualChildren<Border>(window)
            .Single(border => border.Name == "TargetTestCardBorder");
        Assert(FindVisualChildren<TextBlock>(targetTestCard)
            .Any(block => block.Text == "Hedef testi"));
        var releaseNotesButton = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "ReleaseNotesButton");
        var releaseNotesButtonText = FindVisualChildren<TextBlock>(releaseNotesButton)
            .Select(block => block.Text)
            .ToArray();
        Assert(releaseNotesButtonText.Contains("Sürüm Notları", StringComparer.Ordinal));
        Assert(releaseNotesButton.ToolTip?.ToString() == "Sürüm notlarını aç");
        Assert(!releaseNotesButton.ToolTip!.ToString()!.Contains("klasör", StringComparison.OrdinalIgnoreCase));
        Assert(ToolTipService.GetShowsToolTipOnKeyboardFocus(releaseNotesButton) == true);
        Assert(!FindVisualChildren<Button>(window)
            .Any(button => button.Name == "DiagnosticsHistoryButton"));
        var diagnosticsBundleButton = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "DiagnosticsBundleButton");
        Assert(diagnosticsBundleButton.ToolTip?.ToString() == "Tanı paketi oluştur ve klasörü aç");
        Assert(FindVisualChildren<TextBlock>(diagnosticsBundleButton)
            .Any(block => block.Text == "Rapor Oluştur"));
        Assert(ToolTipService.GetShowsToolTipOnKeyboardFocus(diagnosticsBundleButton) == true);
        var repairButton = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "RepairButton");
        Assert(!repairButton.IsEnabled);
        Assert(repairButton.ToolTip?.ToString() == "Sorun algılanmadığı için onarım gerekmiyor.");
        Assert(ToolTipService.GetShowOnDisabled(repairButton) == true);
        Assert(ToolTipService.GetShowsToolTipOnKeyboardFocus(repairButton) == true);
        var cleanProfileButton = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "CleanProfileButton");
        Assert(ToolTipService.GetShowsToolTipOnKeyboardFocus(cleanProfileButton) == true);
        var releaseNotesWindowOpened = false;
        window.Dispatcher.BeginInvoke(new Action(() =>
        {
            var releaseWindow = Application.Current.Windows
                .OfType<ReleaseNotesWindow>()
                .SingleOrDefault();
            if (releaseWindow is not null)
            {
                releaseNotesWindowOpened = true;
                releaseWindow.Close();
            }
        }), DispatcherPriority.ApplicationIdle);
        releaseNotesButton.RaiseEvent(new RoutedEventArgs(
            ButtonBase.ClickEvent,
            releaseNotesButton));
        Assert(releaseNotesWindowOpened);
        var switches = FindVisualChildren<CheckBox>(window).ToArray();
        var targetToggles = switches
            .Where(toggle => toggle.Name.StartsWith(
                "TargetToggle_",
                StringComparison.Ordinal))
            .ToArray();
        Assert(targetToggles.Length == 10);
        var targetRows = FindVisualChildren<UniformGrid>(window)
            .Where(grid => grid.Name is "TargetCardsTopPanel" or "TargetCardsBottomPanel")
            .ToDictionary(grid => grid.Name, grid => grid);
        Assert(targetRows["TargetCardsTopPanel"].Children.Count == 10);
        Assert(targetRows["TargetCardsBottomPanel"].Children.Count == 0);
        var targetNames = targetToggles
            .Select(AutomationProperties.GetName)
            .ToArray();
        var expectedTargets = new[]
                 {
                     "Discord hedefi",
                     "Bigo Live hedefi",
                     "Azar hedefi",
                     "LiVU hedefi",
                     "Radio Garden hedefi",
                     "Pastebin hedefi",
                     "Wattpad hedefi",
                     "Roblox hedefi",
                     "Pixiv hedefi",
                     "4chan hedefi"
                 };
        foreach (var expectedTarget in expectedTargets)
        {
            Assert(targetNames.Contains(expectedTarget));
        }
        foreach (var iconKey in new[]
                 {
                     "discord",
                     "bigo-live",
                     "azar",
                     "livu",
                     "radio-garden",
                     "pastebin",
                     "wattpad",
                     "roblox",
                     "pixiv",
                     "4chan"
                 })
        {
            Assert(MainWindow.TryLoadTargetIconForTesting(iconKey));
        }
        Assert(MainWindow.TryReadProxyPortFromPacForTesting(
            "function FindProxyForURL(url, host) { return \"PROXY 127.0.0.1:55010\"; }",
            out var parsedProxyPort));
        Assert(parsedProxyPort == 55010);
        Assert(!MainWindow.TryReadProxyPortFromPacForTesting(
            "function FindProxyForURL(url, host) { return \"DIRECT\"; }",
            out _));
        var registry = TargetRegistry.CreateDefault();
        Assert(registry.TryGet("radio-garden", out var radioGardenTarget));
        Assert(MainWindow.TryGetTargetLaunchUriForTesting(
            radioGardenTarget,
            out var radioGardenLaunchUri));
        Assert(radioGardenLaunchUri.AbsoluteUri == "https://radio.garden/");
        Assert(radioGardenTarget.Domains.Any(domain => domain.Matches(radioGardenLaunchUri.Host)));
        var radioGardenHosts = MainWindow.GetTargetTestHostsForTesting(radioGardenTarget);
        Assert(radioGardenHosts.Contains("radio.garden", StringComparer.OrdinalIgnoreCase));
        Assert(radioGardenHosts.Contains("www.radio.garden", StringComparer.OrdinalIgnoreCase));
        Assert(registry.TryGet("discord", out var discordTarget));
        Assert(MainWindow.TryGetTargetLaunchUriForTesting(
            discordTarget,
            out var discordLaunchUri));
        Assert(discordLaunchUri.Scheme == Uri.UriSchemeHttps);
        Assert(discordLaunchUri.Host == "discord.com");
        var insecureDiscordTarget = discordTarget with
        {
            Metadata = new Dictionary<string, string>
            {
                ["launchUrl"] = "http://discord.com/app"
            }
        };
        Assert(MainWindow.TryGetTargetLaunchUriForTesting(
            insecureDiscordTarget,
            out var safeDiscordLaunchUri));
        Assert(safeDiscordLaunchUri.AbsoluteUri == "https://discord.com/");
        var foreignDiscordTarget = discordTarget with
        {
            Metadata = new Dictionary<string, string>
            {
                ["launchUrl"] = "https://example.com/"
            }
        };
        Assert(MainWindow.TryGetTargetLaunchUriForTesting(
            foreignDiscordTarget,
            out var fallbackDiscordLaunchUri));
        Assert(fallbackDiscordLaunchUri.AbsoluteUri == "https://discord.com/");
        var discordHosts = MainWindow.GetTargetTestHostsForTesting(discordTarget);
        Assert(discordHosts.Contains("discord.com", StringComparer.OrdinalIgnoreCase));
        Assert(discordHosts.Contains("gateway.discord.gg", StringComparer.OrdinalIgnoreCase));
        Assert(discordHosts.Contains("cdn.discordapp.com", StringComparer.OrdinalIgnoreCase));
        Assert(!MainWindow.IsSuccessfulTargetProbeApplicationScopeReadyForTesting(discordTarget));
        Assert(MainWindow.IsProfileScopeTargetProbeApplicationScopeReadyForTesting(discordTarget));
        Assert(MainWindow.MaxConcurrentTargetTestProbesForTesting == 8);
        Assert(MainWindow.TargetTestHostTimeoutForTesting <= TimeSpan.FromSeconds(12));
        Assert(MainWindow.TargetTestProxyConnectTimeoutForTesting <= TimeSpan.FromSeconds(10));
        Assert(MainWindow.TargetPulseFrameRateForTesting == 30);
        Assert(MainWindow.ShutdownCleanupTimeout >= TimeSpan.FromSeconds(22));
        Assert(MainWindow.ShutdownCleanupTimeout <= TimeSpan.FromSeconds(24));
        Assert(MainWindow.BackgroundShutdownCleanupTimeout >= TimeSpan.FromSeconds(30));
        Assert(App.ExitControllerDisposeTimeoutForTesting <= TimeSpan.FromSeconds(2));
        Assert(registry.TryGet("azar", out var azarTarget));
        Assert(!MainWindow.GetTargetTestHostsForTesting(azarTarget)
            .Contains("api.azarlive.io", StringComparer.OrdinalIgnoreCase));
        Assert(registry.TryGet("livu", out var livuTarget));
        Assert(!MainWindow.GetTargetTestHostsForTesting(livuTarget)
            .Contains("api.livu.me", StringComparer.OrdinalIgnoreCase));
        Assert(!MainWindow.GetTargetTestHostsForTesting(azarTarget)
            .Contains("api.azarlive.com", StringComparer.OrdinalIgnoreCase));

        var visibleTargetCardTexts = targetToggles
            .SelectMany(toggle => FindVisualChildren<TextBlock>(toggle))
            .Select(block => block.Text)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToArray();
        foreach (var expectedTarget in new[]
                 {
                     "Discord",
                     "Bigo Live",
                     "Azar",
                     "LiVU",
                     "Radio Garden",
                     "Pastebin",
                     "Wattpad",
                     "Roblox",
                     "Pixiv",
                     "4chan"
                 })
        {
            Assert(visibleTargetCardTexts.Contains(expectedTarget));
        }
        Assert(!visibleTargetCardTexts.Any(value => value is "Seçili"));
        Assert(!visibleTargetCardTexts.Any(value => value is "Hazır"));
        Assert(!visibleTargetCardTexts.Any(value => value is "Kapsam hazır" or "Kapsam aktif"));

        foreach (var targetToggle in targetToggles)
        {
            var cardTexts = FindVisualChildren<TextBlock>(targetToggle)
                .Select(block => block.Text)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToArray();
            Assert(!cardTexts.Any(cardText => cardText is "Uygulama + Web" or "Web"));
            Assert(targetToggle.ToolTip is ToolTip);
        }

        Assert(targetToggles.Any(toggle =>
            toggle.Name == "TargetToggle_discord"
            && toggle.IsChecked == true));
        Assert(targetToggles.Any(toggle =>
            toggle.Name == "TargetToggle_roblox"));
        Assert(targetToggles.Any(toggle => toggle.Name == "TargetToggle_pastebin"));
        Assert(targetToggles.All(toggle =>
            !toggle.Name.Contains("custom", StringComparison.OrdinalIgnoreCase)));
        var targetOpenButtons = FindVisualChildren<Button>(window)
            .Where(button => button.Name.StartsWith(
                "TargetOpen_",
                StringComparison.Ordinal))
            .ToArray();
        Assert(targetOpenButtons.Length == 10);
        foreach (var expectedTarget in new[]
                 {
                     "Discord",
                     "Bigo Live",
                     "Azar",
                     "LiVU",
                     "Radio Garden",
                     "Pastebin",
                     "Wattpad",
                     "Roblox",
                     "Pixiv",
                     "4chan"
                 })
        {
            var openButton = targetOpenButtons.Single(button =>
                string.Equals(
                    AutomationProperties.GetName(button),
                    expectedTarget + " sayfasını aç",
                    StringComparison.Ordinal));
            Assert(openButton.ToolTip?.ToString() == expectedTarget + " sayfasını aç");
            Assert(ToolTipService.GetShowsToolTipOnKeyboardFocus(openButton) == true);
        }

        var runInBackgroundSwitch = switches.Single(toggle =>
            toggle.Name == "RunInBackgroundToggle");
        var startupSwitch = switches.Single(toggle =>
            toggle.Name == "StartupToggle");
        var debugDiagnosticsSwitch = switches.Single(toggle =>
            toggle.Name == "DebugDiagnosticsToggle");
        Assert(runInBackgroundSwitch.IsChecked == false);
        Assert(startupSwitch.IsChecked == false);
        Assert(debugDiagnosticsSwitch.IsChecked == false);
        Assert(
            string.Equals(
                debugDiagnosticsSwitch.ToolTip?.ToString(),
                "Ayrıntılı ağ ve performans verisi ekle",
                StringComparison.Ordinal));
        var stageProgressPercent = FindVisualChildren<TextBlock>(window)
            .Single(block => block.Name == "StageProgressPercent");
        Assert(stageProgressPercent.Text == "0%");
        var stageProgressDetail = FindVisualChildren<TextBlock>(window)
            .Single(block => block.Name == "StageProgressDetail");
        Assert(stageProgressDetail.Text.Contains(
            "adımlar canlı izlenir",
            StringComparison.Ordinal));
        var stageProgressBar = FindVisualChildren<ProgressBar>(window)
            .Single();
        Assert(stageProgressBar.Value == 0);
        Assert(text.Contains("DNS SUNUCUSU", StringComparison.Ordinal));
        Assert(text.Contains("BAĞLANTI DURUMU", StringComparison.Ordinal));
        Assert(text.Contains("KAPSAM", StringComparison.Ordinal));
        Assert(text.Contains("1 hedef seçili", StringComparison.Ordinal));
        Assert(!text.Contains("ÖZEL BAĞLANTI", StringComparison.Ordinal));
        Assert(!text.Contains("Discord bağlantısını yönet", StringComparison.Ordinal));
        Assert(!text.Contains("KAPANIŞ", StringComparison.Ordinal));
        Assert(!text.Contains("Advanced SplitWire", StringComparison.OrdinalIgnoreCase));
        Assert(!text.Contains("Discord-only", StringComparison.OrdinalIgnoreCase));

        SaveWindowPng(window, Path.Combine(
            FindRepositoryRoot(),
            "artifacts",
            "ui-window.png"));

        window.Close();
        window = null;

        Assert(!MainWindow.TryGetBackgroundVideoUriForTesting(out _));

        Directory.CreateDirectory(Path.GetDirectoryName(localBackgroundVideoPath)!);
        File.WriteAllBytes(localBackgroundVideoPath, [0, 0, 0, 0]);
        Assert(MainWindow.TryGetBackgroundVideoUriForTesting(
            out var localBackgroundVideoUri));
        Assert(localBackgroundVideoUri.IsFile);
        Assert(string.Equals(
            localBackgroundVideoUri.LocalPath,
            localBackgroundVideoPath,
            StringComparison.OrdinalIgnoreCase));
    }
    finally
    {
        window?.Close();
        if (File.Exists(localBackgroundVideoPath))
        {
            File.Delete(localBackgroundVideoPath);
        }

        Environment.SetEnvironmentVariable(
            "ASTRAL_DISABLE_BACKGROUND_VIDEO",
            previousVideoSetting);
        Directory.Delete(root, recursive: true);
    }

    Console.WriteLine("GEÇTİ Ana pencere çizildi");
}

static void VerifyBackgroundVideoRespectsReducedMotion()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var previousVideoSetting = Environment.GetEnvironmentVariable(
        "ASTRAL_DISABLE_BACKGROUND_VIDEO");
    try
    {
        Environment.SetEnvironmentVariable(
            "ASTRAL_DISABLE_BACKGROUND_VIDEO",
            null);
        MainWindow.IsReducedMotionPreferredOverrideForTesting = () => true;

        window = CreateMainWindow(root);
        window.Show();
        window.UpdateLayout();

        var backgroundVideo = FindVisualChildren<MediaElement>(window).Single();
        PumpDispatcherUntil(
            () => !window.IsBackgroundVideoStartQueuedForTesting,
            TimeSpan.FromSeconds(3));
        Assert(backgroundVideo.Visibility == Visibility.Collapsed);
        Assert(backgroundVideo.Source is null);
        Assert(!window.IsBackgroundVideoStartQueuedForTesting);
        SaveWindowPng(window, Path.Combine(
            FindRepositoryRoot(),
            "artifacts",
            "ui-main-window-reduced-motion.png"));
    }
    finally
    {
        MainWindow.IsReducedMotionPreferredOverrideForTesting = null;
        ForceCloseWindow(window);
        Environment.SetEnvironmentVariable(
            "ASTRAL_DISABLE_BACKGROUND_VIDEO",
            previousVideoSetting);
        Directory.Delete(root, recursive: true);
    }

    Console.WriteLine("GEÇTİ Arka plan videosu azaltılmış harekette devre dışı kaldı");
}

static void VerifyBackgroundVideoFailureUsesNeutralFallback()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var previousVideoSetting = Environment.GetEnvironmentVariable(
        "ASTRAL_DISABLE_BACKGROUND_VIDEO");
    try
    {
        Environment.SetEnvironmentVariable(
            "ASTRAL_DISABLE_BACKGROUND_VIDEO",
            null);
        MainWindow.IsReducedMotionPreferredOverrideForTesting = () => false;

        window = CreateMainWindow(root);
        window.Show();
        window.UpdateLayout();

        var backgroundVideo = FindVisualChildren<MediaElement>(window).Single();
        backgroundVideo.Source = new Uri(
            MainWindow.GetLocalBackgroundVideoPathForTesting(),
            UriKind.Absolute);
        backgroundVideo.Visibility = Visibility.Visible;

        var mediaFailed = typeof(MainWindow).GetMethod(
            "BackgroundVideo_MediaFailed",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Arka plan video hata işleyicisi bulunamadı.");
        mediaFailed.Invoke(
            window,
            [
                backgroundVideo,
                (ExceptionRoutedEventArgs)System.Runtime.CompilerServices.RuntimeHelpers
                    .GetUninitializedObject(typeof(ExceptionRoutedEventArgs))
            ]);

        Assert(backgroundVideo.Source is null);
        Assert(backgroundVideo.Visibility == Visibility.Collapsed);
    }
    finally
    {
        MainWindow.IsReducedMotionPreferredOverrideForTesting = null;
        ForceCloseWindow(window);
        Environment.SetEnvironmentVariable(
            "ASTRAL_DISABLE_BACKGROUND_VIDEO",
            previousVideoSetting);
        Directory.Delete(root, recursive: true);
    }

    Console.WriteLine("GEÇTİ Bozuk yerel arka plan videosu nötr fallback kullandı");
}

static void VerifyWindowLifetimeBehavior()
{
    VerifyCloseHidesToTrayWhenRunInBackgroundIsEnabled();
    VerifyTrayExitDisposesActiveConnectionWhenRunInBackgroundIsEnabled();
    VerifyTrayExitDoesNotHangWhenControllerCleanupIsSlow();
    VerifyWindowCloseDoesNotRecoverWhenControllerCleanupIsSlow();
    VerifyWindowCloseRecoversWhenControllerCleanupFailsAndCanRetry();
    VerifyTrayExitRecoversWhenControllerCleanupTimesOutAndCanRetry();

    Console.WriteLine("GEÇTİ Pencere kapanış ve arka plan davranışı doğrulandı");
}

static void ClickToggle(MainWindow window) =>
    FindVisualChildren<Button>(window)
        .Single(button => button.Name == "ToggleButton")
        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

static void VerifyConnectCanBeCancelledFromToggle()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var launcher = new FakeProcessLauncher();
    try
    {
        window = CreateMainWindow(root, launcher, profileProvisioner: new WaitingProfileProvisioner());
        window.Show();
        window.UpdateLayout();
        var toggle = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "ToggleButton");
        PumpDispatcherUntil(() => toggle.IsEnabled, TimeSpan.FromSeconds(5));

        ClickToggle(window);
        PumpDispatcherUntil(
            () => GetController(window).Snapshot.IsBusy && toggle.IsEnabled,
            TimeSpan.FromSeconds(5));
        Assert(toggle.IsEnabled);
        Assert(AutomationProperties.GetName(toggle) == "Bağlantı işlemini iptal et");

        // Çift tıklama iptal sayılmaz.
        ClickToggle(window);
        Assert(GetController(window).Snapshot.IsBusy);

        Thread.Sleep(1050);
        ClickToggle(window);
        PumpDispatcherUntil(
            () => !GetController(window).Snapshot.IsBusy && toggle.IsEnabled,
            TimeSpan.FromSeconds(5));
        Assert(GetController(window).Snapshot.State == TunnelState.Disconnected);
        Assert(toggle.IsEnabled);
        Assert(launcher.LastProcess is null);
        Console.WriteLine("GEÇTİ Bağlanma işlemi ana düğmeden iptal edildi");
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyMaintenanceBlocksCloseAndControls()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    try
    {
        window = CreateMainWindow(root);
        window.Show();
        window.UpdateLayout();
        var closed = false;
        window.Closed += (_, _) => closed = true;
        var setMaintenance = typeof(MainWindow).GetMethod(
            "SetMaintenanceRunning",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var buttons = FindVisualChildren<Button>(window)
            .Where(button => button.Name is "ToggleButton" or "RestartButton" or "CleanProfileButton")
            .ToArray();
        Assert(buttons.Length == 3);

        setMaintenance.Invoke(window, [true]);
        // Arka plandan gelen durum güncellemesi düğmeleri yeniden açmamalı.
        window.OnStatusChangedForTesting(new TunnelSnapshot(
            TunnelState.Disconnected,
            "Astral Bağlı Değil",
            DateTimeOffset.Now));
        Assert(buttons.All(button => !button.IsEnabled));
        window.Close();
        InvokeTrayExit(window);
        PumpDispatcherUntil(() => closed, TimeSpan.FromMilliseconds(300));
        Assert(!closed);

        setMaintenance.Invoke(window, [false]);
        Assert(buttons.All(button => button.IsEnabled));
        window.Close();
        PumpDispatcherUntil(() => closed, TimeSpan.FromSeconds(5));
        Assert(closed);
        window = null;
        Console.WriteLine("GEÇTİ Bakım sırasında kapatma ve komutlar kilitlendi");
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyStartupTaskDefinition()
{
    const string executable = @"C:\Araçlar & Oyun\Astral.exe";
    var xml = WindowsStartupLaunchService.BuildTaskXml(executable, "S-1-5-21-1-2-3-1001");
    Assert(xml.Contains("<RunLevel>HighestAvailable</RunLevel>", StringComparison.Ordinal));
    Assert(xml.Contains("--background-start", StringComparison.Ordinal));
    Assert(xml.Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>", StringComparison.Ordinal));
    Assert(WindowsStartupLaunchService.IsTaskForExecutable(xml, executable));
    Assert(!WindowsStartupLaunchService.IsTaskForExecutable(xml, @"C:\Baska\Astral.exe"));

    // Windows'un kendi şema denetimi; görev kaydedilmez.
    dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
    service.Connect();
    service.GetFolder("\\").RegisterTask("Astral Test", xml.Replace(
        "S-1-5-21-1-2-3-1001",
        System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value,
        StringComparison.Ordinal), 1, null, null, 3, null);
    Console.WriteLine("GEÇTİ Açılış görevi Windows şemasından geçti");
}

static void VerifyWindowScalesToSmallWorkArea()
{
    Assert(MainWindow.CalculateWindowScale(new Size(1920, 1040)) == 1);
    Assert(MainWindow.CalculateWindowScale(new Size(1366, 728)) == 1);
    var scale = MainWindow.CalculateWindowScale(new Size(1093, 582));
    Assert(1280 * scale <= 1093 && 720 * scale <= 582.01);

    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    try
    {
        MainWindow.WorkAreaOverrideForTesting = new Size(1093, 582);
        window = CreateMainWindow(root);
        window.Show();
        window.UpdateLayout();
        Assert(window.ActualWidth <= 1093);
        Assert(window.ActualHeight <= 582);
        SaveWindowPng(window, Path.Combine(
            FindRepositoryRoot(), "artifacts", "ui-scaled-window.png"));
        Console.WriteLine("GEÇTİ Pencere küçük çalışma alanına sığdı");
    }
    finally
    {
        MainWindow.WorkAreaOverrideForTesting = new Size(1920, 1040);
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyWindowCloseRecoversWhenControllerCleanupFailsAndCanRetry()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var launcher = new FakeProcessLauncher(
        firstStopFailure: new InvalidOperationException("stop failed"));

    try
    {
        window = CreateMainWindow(root, launcher);
        window.Show();
        window.UpdateLayout();
        RunDispatcherTask(
            GetController(window).ConnectAsync(CancellationToken.None),
            TimeSpan.FromSeconds(3));
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Close();
        PumpDispatcherUntil(
            () => window.IsEnabled && launcher.LastProcess?.StopCallCount == 1,
            TimeSpan.FromSeconds(3));

        Assert(!closed);
        Assert(window.IsVisible);
        Assert(window.IsEnabled);
        Assert(launcher.LastProcess is { HasExited: false, StopCallCount: 1 });
        Assert(!window.HasCompletedControllerShutdownCleanup);

        window.Close();
        PumpDispatcherUntil(() => closed, TimeSpan.FromSeconds(3));
        Assert(closed);
        Assert(launcher.LastProcess is { HasExited: true, StopCallCount: 2 });
        window = null;
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyTrayExitRecoversWhenControllerCleanupTimesOutAndCanRetry()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var launcher = new FakeProcessLauncher(
        firstStopFailure: new TimeoutException("stop timeout"));

    try
    {
        new AppSettingsStore(new AppPaths(root))
            .SetRunInBackgroundOnCloseEnabled(true);
        window = CreateMainWindow(root, launcher);
        window.Show();
        window.UpdateLayout();
        RunDispatcherTask(
            GetController(window).ConnectAsync(CancellationToken.None),
            TimeSpan.FromSeconds(3));
        var closed = false;
        window.Closed += (_, _) => closed = true;

        InvokeTrayExit(window);
        PumpDispatcherUntil(
            () => window.IsEnabled && launcher.LastProcess?.StopCallCount == 1,
            TimeSpan.FromSeconds(3));
        Assert(!closed);
        Assert(window.IsVisible);
        Assert(window.IsEnabled);
        Assert(launcher.LastProcess is { HasExited: false, StopCallCount: 1 });

        InvokeTrayExit(window);
        PumpDispatcherUntil(() => closed, TimeSpan.FromSeconds(3));
        Assert(closed);
        Assert(launcher.LastProcess is { HasExited: true, StopCallCount: 2 });
        window = null;
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifySingleInstanceMessageIncludesProcessHint()
{
    var message = App.CreateSingleInstanceMessageForTesting(
    [
        new App.RunningAstralInstanceInfo(
            43280,
            new DateTime(2026, 6, 19, 16, 35, 55),
            true,
            false,
            null)
    ]);

    Assert(message.Contains("PID 43280", StringComparison.Ordinal));
    Assert(message.Contains("pencere yok", StringComparison.OrdinalIgnoreCase));
    Assert(message.Contains("Görev Yöneticisi", StringComparison.Ordinal));

    Console.WriteLine("GEÇTİ Tekil örnek blokajı görünmeyen süreç için yönlendirme verdi");
}

static void VerifyConnectedTargetCardsRequireProbeEvidence()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var launcher = new FakeProcessLauncher(
        wireSockLogLines: ["Wireguard tunnel has been started."]);

    try
    {
        window = CreateMainWindow(
            root,
            launcher,
            diagnostics: new AstralDiagnostics(
                new AppPaths(root),
                TimeSpan.Zero));
        window.Show();
        window.UpdateLayout();

        RunDispatcherTask(
            GetController(window).ConnectAsync(CancellationToken.None),
            TimeSpan.FromSeconds(3));
        window.UpdateLayout();

        var discordCard = FindVisualChildren<CheckBox>(window)
            .Single(toggle => toggle.Name == "TargetToggle_discord");
        var cardTexts = FindVisualChildren<TextBlock>(discordCard)
            .Select(block => block.Text)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToArray();

        Assert(!cardTexts.Contains("Kapsamda", StringComparer.Ordinal));
        Assert(!cardTexts.Contains("Kapsam aktif", StringComparer.Ordinal));
        Assert(cardTexts.Contains("Discord", StringComparer.Ordinal));
        var targetTestButton = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "TargetTestButton");
        Assert(GetController(window).Snapshot.State == TunnelState.TargetActionRequired);
        Assert(!GetController(window).Snapshot.IsConnected);
        Assert(GetController(window).Snapshot.IsTunnelActive);
        Assert(targetTestButton.IsEnabled);
        Assert((string)targetTestButton.Content == "Kontrol Et");

        var openedUris = new List<Uri>();
        MainWindow.OpenUriOverrideForTesting = openedUris.Add;
        try
        {
            var openButton = FindVisualChildren<Button>(discordCard)
                .Single(button => button.Name == "TargetOpen_discord");
            var wasChecked = discordCard.IsChecked;
            openButton.Focus();
            openButton.RaiseEvent(new System.Windows.Input.KeyEventArgs(
                System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(openButton)!,
                Environment.TickCount,
                System.Windows.Input.Key.Enter)
            {
                RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent
            });

            Assert(openedUris.Count == 0);
            Assert(discordCard.IsChecked == wasChecked);
            var targetTestSummary = FindVisualChildren<TextBlock>(window)
                .Single(block => block.Name == "TargetTestSummary");
            Assert(targetTestSummary.Text.Contains(
                "tam bağlantı kanıtı",
                StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            MainWindow.OpenUriOverrideForTesting = null;
        }

        Console.WriteLine("GEÇTİ Bağlı hedef kartı kanıt olmadan kapsam aktif göstermedi");
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyQueuedSnapshotsDoNotOverwriteDirectUiState()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();

    try
    {
        window = CreateMainWindow(root);
        window.Show();
        window.UpdateLayout();

        window.QueuePendingSnapshotForTesting(new TunnelSnapshot(
            TunnelState.Error,
            "Eski hata",
            DateTimeOffset.Now));
        Assert(window.HasPendingSnapshotForTesting);

        window.OnStatusChangedForTesting(new TunnelSnapshot(
            TunnelState.Connected,
            "Yeni durum",
            DateTimeOffset.Now));

        Assert(!window.HasPendingSnapshotForTesting);
        Assert(window.LastObservedTunnelStateForTesting == TunnelState.Connected);

        Console.WriteLine("GEÇTİ Kuyrukta kalan eski durum yeni UI durumunu ezmedi");
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyStartupUpdateCheckShowsAvailableUpdate()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();

    try
    {
        window = CreateMainWindow(root, updateService: CreateFakeUpdateService(root));
        window.Show();
        window.UpdateLayout();

        var updateButton = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "AutoUpdateButton");

        PumpDispatcherUntil(
            () => updateButton.Visibility == Visibility.Visible && updateButton.IsEnabled,
            TimeSpan.FromSeconds(3));

        Assert(updateButton.Visibility == Visibility.Visible);
        Assert(updateButton.IsEnabled);
        Assert(AutomationProperties.GetName(updateButton).Contains(
            "9.9.9",
            StringComparison.Ordinal));

        // Neon zeminde beyaz yazı okunmuyordu (kontrast yaklaşık 1,3:1).
        window.UpdateLayout();
        var updateText = FindVisualChildren<TextBlock>(updateButton).Single();
        Assert(((SolidColorBrush)updateText.Foreground).Color == Color.FromRgb(6, 17, 12));
        SaveWindowPng(window, Path.Combine(
            FindRepositoryRoot(), "artifacts", "ui-update-available.png"));

        Console.WriteLine("GEÇTİ Açılış güncelleme denetimi güncelleme butonunu gösterdi");
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyStartupUpdateFailureLeavesRetryAvailable()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();

    try
    {
        var paths = new AppPaths(root);
        var updateService = new AppUpdateService(
            new HttpClient(new FailingUpdateHttpMessageHandler()),
            paths,
            new FakeVerifiedDownloader(),
            requireUpdateAuthenticode: false);
        window = CreateMainWindow(root, updateService: updateService);
        window.Show();
        window.UpdateLayout();

        var updateButton = FindVisualChildren<Button>(window)
            .Single(button => button.Name == "AutoUpdateButton");
        var diagnosticsStatus = FindVisualChildren<TextBlock>(window)
            .Single(block => block.Name == "DiagnosticsStatus");

        PumpDispatcherUntil(
            () => diagnosticsStatus.Text == "Güncelleme denetlenemedi. Tekrar dene.",
            TimeSpan.FromSeconds(10));

        Assert(diagnosticsStatus.Text == "Güncelleme denetlenemedi. Tekrar dene.");
        Assert(updateButton.Visibility == Visibility.Visible);
        Assert(updateButton.Content?.ToString() == "↻ Denetle");
        Assert(AutomationProperties.GetName(updateButton) == "Güncellemeleri denetle");

        Console.WriteLine("GEÇTİ Başlangıç güncelleme hatası elle yeniden denetlemeyi açık bıraktı");
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyTrayExitDoesNotHangWhenControllerCleanupIsSlow()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var launcher = new FakeProcessLauncher(
        TimeSpan.FromSeconds(5),
        ["Wireguard tunnel has been started."]);
    var previousTimeout = MainWindow.ShutdownCleanupTimeout;

    try
    {
        MainWindow.ShutdownCleanupTimeout = TimeSpan.FromMilliseconds(75);
        new AppSettingsStore(new AppPaths(root))
            .SetRunInBackgroundOnCloseEnabled(true);
        window = CreateMainWindow(
            root,
            launcher,
            diagnostics: new AstralDiagnostics(
                new AppPaths(root),
                TimeSpan.Zero));
        var controller = GetController(window);
        window.Show();
        window.UpdateLayout();
        RunDispatcherTask(
            controller.ConnectAsync(CancellationToken.None),
            TimeSpan.FromSeconds(3));
        Assert(launcher.LastProcess is { HasExited: false });
        var closed = false;
        window.Closed += (_, _) => closed = true;

        var exitStartedAt = DateTimeOffset.UtcNow;
        InvokeTrayExit(window);
        PumpDispatcherUntil(() => closed, TimeSpan.FromSeconds(3));
        var exitElapsed = DateTimeOffset.UtcNow - exitStartedAt;

        Assert(closed);
        Assert(exitElapsed < TimeSpan.FromSeconds(2.5));
        var health = File.ReadAllText(new AppPaths(root).HealthReport);
        Assert(health.Contains("tray-exit", StringComparison.Ordinal));
        Assert(health.Contains("timeoutMs", StringComparison.Ordinal));
        var errors = File.ReadAllText(new AppPaths(root).ErrorLog);
        Assert(errors.Contains("\"source\":\"ui.shutdown.timeout\"", StringComparison.Ordinal));
        Assert(!errors.Contains("\"source\":\"ui.shutdown\"", StringComparison.Ordinal));
        Assert(!window.HasCompletedControllerShutdownCleanup);
        PumpDispatcherUntil(
            () => launcher.LastProcess is { HasExited: true }
                && window.HasCompletedControllerShutdownCleanup,
            TimeSpan.FromSeconds(7));
        window = null;
    }
    finally
    {
        MainWindow.ShutdownCleanupTimeout = previousTimeout;
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyWindowCloseDoesNotRecoverWhenControllerCleanupIsSlow()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var launcher = new FakeProcessLauncher(
        TimeSpan.FromSeconds(5),
        ["Wireguard tunnel has been started."]);
    var previousTimeout = MainWindow.ShutdownCleanupTimeout;

    try
    {
        MainWindow.ShutdownCleanupTimeout = TimeSpan.FromMilliseconds(75);
        window = CreateMainWindow(
            root,
            launcher,
            diagnostics: new AstralDiagnostics(
                new AppPaths(root),
                TimeSpan.Zero));
        var controller = GetController(window);
        window.Show();
        window.UpdateLayout();
        RunDispatcherTask(
            controller.ConnectAsync(CancellationToken.None),
            TimeSpan.FromSeconds(3));
        Assert(launcher.LastProcess is { HasExited: false });

        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Close();
        PumpDispatcherUntil(() => closed, TimeSpan.FromSeconds(3));

        Assert(closed);
        var health = File.ReadAllText(new AppPaths(root).HealthReport);
        Assert(health.Contains("window-close", StringComparison.Ordinal));
        Assert(health.Contains("timeoutMs", StringComparison.Ordinal));
        var errors = File.ReadAllText(new AppPaths(root).ErrorLog);
        Assert(errors.Contains("\"source\":\"ui.shutdown.timeout\"", StringComparison.Ordinal));
        Assert(!errors.Contains("\"source\":\"ui.shutdown\"", StringComparison.Ordinal));
        Assert(!window.HasCompletedControllerShutdownCleanup);
        PumpDispatcherUntil(
            () => launcher.LastProcess is { HasExited: true }
                && window.HasCompletedControllerShutdownCleanup,
            TimeSpan.FromSeconds(7));
        window = null;
    }
    finally
    {
        MainWindow.ShutdownCleanupTimeout = previousTimeout;
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyPortableInstallDiagnosticsSanitizesLegacyBrand()
{
    var legacyProductName = string.Concat("Dis", "corder");
    var details = PortableInstallDiagnostics.Capture(
        Path.Combine(
            Path.GetTempPath(),
            legacyProductName + "-2.0.20-win-x64"));

    Assert(details["portableDirectoryLooksLegacyBrand"] == "True");
    Assert(details["portableDirectoryName"] == "Astral-legacy-portable");
    Assert(details["portableDirectoryBrandStatus"] == "legacy-portable-folder");
    Assert(!details.Values
        .OfType<string>()
        .Any(value => value.Contains(legacyProductName, StringComparison.OrdinalIgnoreCase)));

    Console.WriteLine("GEÇTİ Legacy portable klasör tanılaması Astral diliyle kaldı");
}

static void VerifyCloseHidesToTrayWhenRunInBackgroundIsEnabled()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();

    try
    {
        new AppSettingsStore(new AppPaths(root))
            .SetRunInBackgroundOnCloseEnabled(true);
        window = CreateMainWindow(root);
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        window.UpdateLayout();

        window.Close();
        PumpDispatcherUntil(() => !window.IsVisible, TimeSpan.FromSeconds(2));

        Assert(!window.IsVisible);
        Assert(!closed);
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void VerifyTrayExitDisposesActiveConnectionWhenRunInBackgroundIsEnabled()
{
    MainWindow? window = null;
    var root = CreateTemporaryDirectory();
    var launcher = new FakeProcessLauncher(
        wireSockLogLines: ["Wireguard tunnel has been started."]);

    try
    {
        new AppSettingsStore(new AppPaths(root))
            .SetRunInBackgroundOnCloseEnabled(true);
        window = CreateMainWindow(root, launcher);
        var controller = GetController(window);
        window.Show();
        window.UpdateLayout();
        RunDispatcherTask(
            controller.ConnectAsync(CancellationToken.None),
            TimeSpan.FromSeconds(3));
        Assert(launcher.LastProcess is { HasExited: false });
        var closed = false;
        window.Closed += (_, _) => closed = true;

        InvokeTrayExit(window);
        PumpDispatcherUntil(() => closed, TimeSpan.FromSeconds(3));

        Assert(closed);
        Assert(launcher.LastProcess is { HasExited: true });
        window = null;
    }
    finally
    {
        ForceCloseWindow(window);
        Directory.Delete(root, recursive: true);
    }
}

static void PumpDispatcherUntil(Func<bool> condition, TimeSpan timeout)
{
    var deadline = DateTimeOffset.UtcNow + timeout;
    while (!condition() && DateTimeOffset.UtcNow < deadline)
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.SystemIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}

static void RunDispatcherTask(Task task, TimeSpan timeout)
{
    PumpDispatcherUntil(() => task.IsCompleted, timeout);
    task.GetAwaiter().GetResult();
}

static DiscordTunnelController GetController(MainWindow window) =>
    (DiscordTunnelController)typeof(MainWindow)
        .GetField("_controller", BindingFlags.Instance | BindingFlags.NonPublic)!
        .GetValue(window)!;

static void InvokeTrayExit(MainWindow window)
{
    typeof(MainWindow)
        .GetMethod("ExitFromTray", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(window, null);
}

static void ForceCloseWindow(MainWindow? window)
{
    if (window is null)
    {
        return;
    }

    typeof(MainWindow)
        .GetField("_allowClose", BindingFlags.Instance | BindingFlags.NonPublic)!
        .SetValue(window, true);
    window.Close();
}

static MainWindow CreateMainWindow(
    string root,
    FakeProcessLauncher? processLauncher = null,
    AppUpdateService? updateService = null,
    IAstralDiagnostics? diagnostics = null,
    IProfileProvisioner? profileProvisioner = null)
{
    var paths = new AppPaths(root);
    var bootstrapper = new FakeWireSockBootstrapper(
        Path.Combine(root, "wiresock-client.exe"));
    var controller = new DiscordTunnelController(
        paths,
        new DiscordAppScope(root, root, root),
        bootstrapper,
        profileProvisioner ?? new FakeProfileProvisioner(Path.Combine(root, "discord.conf")),
        processLauncher ?? new FakeProcessLauncher(),
        TimeSpan.Zero,
        discordProcessManager: new NullDiscordProcessManager());

    return new MainWindow(
        controller,
        paths,
        bootstrapper,
        new AppSettingsStore(paths),
        new AstralCleanupService(
            paths,
            new NullDiscordAccessLock(),
            allowNonDefaultDataRoots: true),
        new FakeStartupLaunchService(),
        new FakeWireSockUninstaller(),
        updateService ?? new AppUpdateService(
            new HttpClient(new FailingUpdateHttpMessageHandler()),
            paths,
            new FakeVerifiedDownloader(),
            requireUpdateAuthenticode: false),
        diagnostics);
}

static AppUpdateService CreateFakeUpdateService(string root)
{
    var paths = new AppPaths(root);
    return new AppUpdateService(
        new HttpClient(new FakeUpdateHttpMessageHandler()),
        paths,
        new FakeVerifiedDownloader(),
        requireUpdateAuthenticode: false);
}

static void RenderConsentWindow()
{
    WireSockConsentWindow? window = null;

    try
    {
        window = new WireSockConsentWindow(new FakeWireSockBootstrapper());
        window.Show();
        window.UpdateLayout();

        var text = string.Join(
            "\n",
            FindVisualChildren<TextBlock>(window).Select(block => block.Text));
        Assert(text.Contains("İlk kurulum gerekiyor", StringComparison.Ordinal));
        Assert(text.Contains("WireSock VPN Client 1.4.7.1", StringComparison.Ordinal));
        Assert(text.Contains("Cloudflare WARP", StringComparison.Ordinal));

        var buttons = FindVisualChildren<Button>(window)
            .Select(button => button.Content?.ToString())
            .Where(content => !string.IsNullOrWhiteSpace(content))
            .ToArray();
        Assert(buttons.Contains("Lisansı aç"));
        Assert(buttons.Contains("WARP koşulları"));
        Assert(buttons.Contains("Vazgeç"));
        Assert(buttons.Contains("Kabul et ve kur"));

        SaveWindowPng(window, Path.Combine(
            FindRepositoryRoot(),
            "artifacts",
            "ui-consent-window.png"));
    }
    finally
    {
        window?.Close();
    }

    Console.WriteLine("GEÇTİ WireSock kurulum onay penceresi çizildi");
}

static void SaveWindowPng(Window window, string outputPath)
{
    Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
    var width = (int)Math.Ceiling(window.ActualWidth);
    var height = (int)Math.Ceiling(window.ActualHeight);
    Assert(width >= 500);
    Assert(height >= 470);

    var bitmap = new RenderTargetBitmap(
        width,
        height,
        96,
        96,
        PixelFormats.Pbgra32);
    bitmap.Render(window);
    AssertBitmapHasVisibleContent(bitmap);

    var encoder = new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(bitmap));
    using var stream = File.Create(outputPath);
    encoder.Save(stream);
}

static void AssertBitmapHasVisibleContent(BitmapSource bitmap)
{
    var stride = bitmap.PixelWidth * 4;
    var pixels = new byte[stride * bitmap.PixelHeight];
    bitmap.CopyPixels(pixels, stride, 0);

    var firstB = pixels[0];
    var firstG = pixels[1];
    var firstR = pixels[2];
    var firstA = pixels[3];
    var differentPixels = 0;
    var visiblePixels = 0;

    for (var offset = 0; offset < pixels.Length; offset += 4)
    {
        var b = pixels[offset];
        var g = pixels[offset + 1];
        var r = pixels[offset + 2];
        var a = pixels[offset + 3];
        if (a > 8)
        {
            visiblePixels++;
        }

        if (Math.Abs(r - firstR)
            + Math.Abs(g - firstG)
            + Math.Abs(b - firstB)
            + Math.Abs(a - firstA) > 16)
        {
            differentPixels++;
        }
    }

    Assert(visiblePixels > bitmap.PixelWidth * bitmap.PixelHeight / 2);
    Assert(differentPixels > bitmap.PixelWidth * bitmap.PixelHeight / 20);
}

static IEnumerable<T> FindVisualChildren<T>(DependencyObject root)
    where T : DependencyObject
{
    for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
    {
        var child = VisualTreeHelper.GetChild(root, index);

        if (child is T typedChild)
        {
            yield return typedChild;
        }

        foreach (var descendant in FindVisualChildren<T>(child))
        {
            yield return descendant;
        }
    }
}

static string FindRepositoryRoot()
{
    var directory = new DirectoryInfo(Environment.CurrentDirectory);

    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "Astral.sln")))
        {
            return directory.FullName;
        }

        directory = directory.Parent;
    }

    return Environment.CurrentDirectory;
}

static string CreateTemporaryDirectory()
{
    var path = Path.Combine(
        Path.GetTempPath(),
        "Astral.Windows.Tests",
        Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(path);
    return path;
}

static void Assert(bool condition)
{
    if (!condition)
    {
        throw new InvalidOperationException("Doğrulama koşulu başarısız oldu.");
    }
}

file sealed class FakeWireSockBootstrapper(string? executablePath = null) : IWireSockBootstrapper
{
    public string RequiredVersion => WireSockPackage.Version;

    public Uri ProductPage => WireSockPackage.ProductPage;

    public bool IsInstalled => executablePath is not null;

    public bool IsSetupConsentAccepted => executablePath is not null;

    public void AcceptSetupConsent()
    {
    }

    public Task<string> EnsureInstalledAsync(
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (executablePath is null)
        {
            throw new NotSupportedException();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(executablePath)!);
        File.WriteAllText(executablePath, string.Empty);
        return Task.FromResult(executablePath);
    }
}

file sealed class FakeStartupLaunchService : IStartupLaunchService
{
    public bool Enabled { get; private set; }

    public bool IsEnabled() => Enabled;

    public void SetEnabled(bool enabled)
    {
        Enabled = enabled;
    }
}

file sealed class FakeWireSockUninstaller : IWireSockUninstaller
{
    public Task UninstallIfAstralInstalledAsync(
        bool installedByAstral,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}

file sealed class FakeVerifiedDownloader : IVerifiedDownloader
{
    public Task DownloadAsync(
        Uri source,
        string destination,
        string expectedSha256,
        CancellationToken cancellationToken,
        long? maxBytes = null,
        IProgress<DownloadProgress>? progress = null)
    {
        throw new NotSupportedException();
    }
}

file sealed class FakeUpdateHttpMessageHandler : HttpMessageHandler
{
    private const string PackageHash =
        "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
    private const string Version = "9.9.9";
    private const string PackageName = "Astral-9.9.9-win-x64.zip";
    private const string ChecksumName = "Astral-9.9.9-win-x64.sha256.txt";

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.RequestUri == AppUpdateService.DefaultLatestReleaseUri)
        {
            return Task.FromResult(CreateJsonResponse(
                $$"""
                {
                  "tag_name": "v{{Version}}",
                  "html_url": "https://github.com/ucsahinn/astral/releases/tag/v{{Version}}",
                  "assets": [
                    {
                      "name": "{{PackageName}}",
                      "browser_download_url": "https://github.com/ucsahinn/astral/releases/download/v{{Version}}/{{PackageName}}",
                      "state": "uploaded",
                      "size": 1024,
                      "digest": "sha256:{{PackageHash}}"
                    },
                    {
                      "name": "{{ChecksumName}}",
                      "browser_download_url": "https://github.com/ucsahinn/astral/releases/download/v{{Version}}/{{ChecksumName}}",
                      "state": "uploaded",
                      "size": 93,
                      "digest": "sha256:0000000000000000000000000000000000000000000000000000000000000000"
                    }
                  ]
                }
                """));
        }

        if (request.RequestUri?.AbsoluteUri ==
            $"https://github.com/ucsahinn/astral/releases/download/v{Version}/{ChecksumName}")
        {
            return Task.FromResult(CreateTextResponse($"{PackageHash}  {PackageName}"));
        }

        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }

    private static HttpResponseMessage CreateJsonResponse(string content) =>
        new(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(content, Encoding.UTF8, "application/json")
        };

    private static HttpResponseMessage CreateTextResponse(string content) =>
        new(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(content, Encoding.UTF8, "text/plain")
        };
}

file sealed class FailingUpdateHttpMessageHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
}

file sealed class WaitingProfileProvisioner : IProfileProvisioner
{
    public async Task<string> EnsureProfileAsync(
        IReadOnlyList<string> allowedApplications,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException();
    }
}

file sealed class FakeProfileProvisioner(string profilePath) : IProfileProvisioner
{
    public Task<string> EnsureProfileAsync(
        IReadOnlyList<string> allowedApplications,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(profilePath)!);
        File.WriteAllText(
            profilePath,
            """
            [Interface]
            DNS = 1.1.1.1

            [Peer]
            AllowedIPs = 0.0.0.0/0
            Endpoint = 127.0.0.1:2408
            """);
        return Task.FromResult(profilePath);
    }
}

file sealed class FakeCommandRunner : ICommandRunner
{
    public Task<CommandResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(new CommandResult(0, string.Empty, string.Empty));
    }
}

file sealed class FakeProcessLauncher(
    TimeSpan? stopDelay = null,
    string[]? wireSockLogLines = null,
    Exception? firstStopFailure = null) : IProcessLauncher
{
    public FakeManagedProcess? LastProcess { get; private set; }

    public IManagedProcess Start(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        string logPath)
    {
        if (wireSockLogLines is { Length: > 0 })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            File.AppendAllLines(logPath, wireSockLogLines);
        }

        LastProcess = new FakeManagedProcess(stopDelay, firstStopFailure);
        return LastProcess;
    }
}

file sealed class FakeManagedProcess(
    TimeSpan? stopDelay = null,
    Exception? firstStopFailure = null) : IManagedProcess
{
    public int ProcessId { get; } = 1;

    public DateTimeOffset? StartTime { get; } = DateTimeOffset.Now;

    public event EventHandler? Exited;

    public bool HasExited { get; private set; }

    public bool ExitConfirmed => HasExited;

    public int StopCallCount { get; private set; }

    public int? ExitCode => HasExited ? 0 : null;

    public async Task StopAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        StopCallCount++;
        if (StopCallCount == 1 && firstStopFailure is not null)
        {
            throw firstStopFailure;
        }

        if (stopDelay is { } delay && delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, cancellationToken);
        }

        HasExited = true;
        Exited?.Invoke(this, EventArgs.Empty);
    }

    public ValueTask DisposeAsync()
    {
        HasExited = true;
        return ValueTask.CompletedTask;
    }
}
