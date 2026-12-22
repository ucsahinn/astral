using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Astral.Core.Updates;

var tests = new (string Name, Action Run)[]
{
    ("Rollback silme hatasinda diger dosyalari geri yukler ve fail-closed davranir", RollbackDeleteFailureIsFailClosed),
    ("Rollback geri tasima hatasinda karisik durum uyarisi verir", RollbackMoveFailureReportsMixedState),
    ("Apply sonrasi yeniden baslatma hatasi eski surum korundu demez", RelaunchFailureReportsAppliedState),
    ("Guncelleme dosyalari yerinde degistirir ve eskileri kaldirir", ApplyReplacesFilesInPlace),
    ("Yarida kalan guncelleme eski surumu eksiksiz geri getirir", FailedApplyRestoresEveryFile),
    ("Calisan exe guncellemeyi durdurmaz", RunningExecutableIsReplaced),
    ("Gunluk yazilamazsa geri alma yine calisir", RollbackWorksWithoutLog)
};

var failures = new List<string>();
foreach (var test in tests)
{
    try
    {
        test.Run();
        Console.WriteLine("PASS " + test.Name);
    }
    catch (Exception exception)
    {
        failures.Add(test.Name + ": " + exception.Message);
        Console.Error.WriteLine("FAIL " + test.Name + ": " + exception);
    }
}

if (failures.Count > 0)
{
    Console.Error.WriteLine($"{failures.Count} updater testi basarisiz.");
    return 1;
}

Console.WriteLine($"{tests.Length} updater testi basarili.");
return 0;

static void RollbackDeleteFailureIsFailClosed()
{
    using var fixture = new RollbackFixture();
    var lockedPartial = fixture.CreateFile("target/new-file.dll", "partial");
    var restoredDestination = Path.Combine(fixture.Root, "target", "old-file.dll");
    var backup = fixture.CreateFile("backup/old-file.dll", "old-version");

    using var lockStream = new FileStream(
        lockedPartial,
        FileMode.Open,
        FileAccess.Read,
        FileShare.Read);

    var exception = InvokeRestoreBackup(
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [restoredDestination] = backup
        },
        [lockedPartial],
        fixture.LogPath);

    Assert(exception is not null, "Rollback silme hatasini yuttu.");
    Assert(
        File.ReadAllText(restoredDestination) == "old-version",
        "Bir dosya silinemeyince diger yedek geri yuklenmedi.");
    Assert(
        !exception!.Message.Contains("Mevcut sürüm korundu", StringComparison.OrdinalIgnoreCase),
        "Rollback hatasi mevcut surumun korundugunu iddia etti.");
}

static void RollbackMoveFailureReportsMixedState()
{
    using var fixture = new RollbackFixture();
    var destination = fixture.CreateFile("target/locked.dll", "partial-version");
    var backup = fixture.CreateFile("backup/locked.dll", "old-version");

    using var lockStream = new FileStream(
        destination,
        FileMode.Open,
        FileAccess.Read,
        FileShare.Read);

    var exception = InvokeRestoreBackup(
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [destination] = backup
        },
        [],
        fixture.LogPath);

    Assert(exception is not null, "Rollback geri tasima hatasini yuttu.");
    var detail = InvokeFormatFailureDetail(exception!);
    Assert(
        detail.Contains("karışık durumda", StringComparison.OrdinalIgnoreCase),
        "Kullaniciya kurulumun karisik durumda olabilecegi soylenmedi.");
    Assert(
        !detail.Contains("Mevcut sürüm korundu", StringComparison.OrdinalIgnoreCase),
        "Karisik durumda mevcut surumun korundugu iddia edildi.");
}

static void RelaunchFailureReportsAppliedState()
{
    var detail = InvokeFormatFailureDetail(
        new InvalidOperationException("Process start failed."),
        payloadApplied: true);
    Assert(
        detail.Contains("dosyaları uygulandı", StringComparison.OrdinalIgnoreCase),
        "Apply sonrasi hata yeni dosyalarin uygulandigini soylemedi.");
    Assert(
        detail.Contains("elle açın", StringComparison.OrdinalIgnoreCase),
        "Apply sonrasi hata elle yeniden acma yonlendirmesi vermedi.");
    Assert(
        !detail.Contains("Mevcut sürüm korundu", StringComparison.OrdinalIgnoreCase),
        "Apply sonrasi hata yanlislikla eski surumun korundugunu iddia etti.");
}

static void ApplyReplacesFilesInPlace()
{
    using var fixture = new RollbackFixture();
    var (payload, target, manifest) = CreateApplyFixture(fixture);
    var error = InvokeApplyPayload(payload, target, manifest, fixture.LogPath);
    Assert(error is null, "Guncelleme uygulanamadi: " + error);
    Assert(File.ReadAllText(Path.Combine(target, "Astral.exe")) == "yeni-exe", "Exe yenilenmedi.");
    Assert(File.ReadAllText(Path.Combine(target, "yeni.dll")) == "yeni-dll", "Yeni dosya kopyalanmadi.");
    Assert(!File.Exists(Path.Combine(target, "eski.dll")), "Eski surum dosyasi kaldi.");
    Assert(File.ReadAllText(Path.Combine(target, "kullanici.txt")) == "bana-ait", "Kullanici dosyasi degisti.");
    AssertNoStagedFiles(target);
}

static void FailedApplyRestoresEveryFile()
{
    using var fixture = new RollbackFixture();
    var (payload, target, manifest) = CreateApplyFixture(fixture);
    Exception? error;
    // Okunabilir ama degistirilemez dosya: exe degistikten sonra uygulama yarida kalir.
    using (new FileStream(
        fixture.CreateFile("target/yeni.dll", "onceki-dll"),
        FileMode.Open,
        FileAccess.Read,
        FileShare.Read))
    {
        error = InvokeApplyPayload(payload, target, manifest, fixture.LogPath);
    }

    Assert(error is not null, "Kilitli dosya hatasi yutuldu.");
    Assert(
        error!.GetType().Name != "UpdateRollbackException",
        "Hic degismeyen kilitli dosya yuzunden karisik kurulum uyarisi verildi.");
    Assert(File.ReadAllText(Path.Combine(target, "Astral.exe")) == "eski-exe", "Exe geri gelmedi.");
    Assert(File.ReadAllText(Path.Combine(target, "yeni.dll")) == "onceki-dll", "Kilitli dosya bozuldu.");
    Assert(File.ReadAllText(Path.Combine(target, "eski.dll")) == "eski-dll", "Eski dosya kayboldu.");
    AssertNoStagedFiles(target);
}

static void RunningExecutableIsReplaced()
{
    using var fixture = new RollbackFixture();
    var (payload, target, manifest) = CreateApplyFixture(fixture);
    var running = Path.Combine(target, "yeni.dll");
    File.Copy(
        Path.Combine(Environment.SystemDirectory, "ping.exe"),
        running,
        overwrite: true);
    using var process = Process.Start(new ProcessStartInfo(running, "-n 30 127.0.0.1")
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true
    })!;
    try
    {
        var error = InvokeApplyPayload(payload, target, manifest, fixture.LogPath);
        Assert(error is null, "Calisan dosya guncellemeyi durdurdu: " + error);
        Assert(File.ReadAllText(running) == "yeni-dll", "Calisan dosya yenilenmedi.");
        AssertNoStagedFiles(target);
    }
    finally
    {
        process.Kill();
        process.WaitForExit();
    }
}

static void RollbackWorksWithoutLog()
{
    using var fixture = new RollbackFixture();
    var destination = fixture.CreateFile("target/a.dll", "yarim");
    var backup = fixture.CreateFile("backup/a.dll", "eski");
    // Gunluk yolu bir klasor: her yazma denemesi basarisiz olur.
    var error = InvokeRestoreBackup(
        new Dictionary<string, string> { [destination] = backup },
        [Path.Combine(fixture.Root, "target")],
        fixture.Root);
    Assert(error is null, "Gunluk hatasi geri almayi bozdu: " + error);
    Assert(File.ReadAllText(destination) == "eski", "Yedek geri yuklenmedi.");
}

static void AssertNoStagedFiles(string target) =>
    Assert(
        !Directory.EnumerateFiles(target, "*.astral-new", SearchOption.AllDirectories).Any(),
        "Hazirlik dosyasi kaldi.");

static (string Payload, string Target, UpdateManifest Manifest) CreateApplyFixture(
    RollbackFixture fixture)
{
    var target = Path.GetDirectoryName(fixture.CreateFile("target/Astral.exe", "eski-exe"))!;
    fixture.CreateFile("target/eski.dll", "eski-dll");
    UpdatePackageValidator.WriteManifest(target, "1.0.0");
    fixture.CreateFile("target/kullanici.txt", "bana-ait");
    var payload = Path.GetDirectoryName(
        fixture.CreateFile("staging/payload/Astral.exe", "yeni-exe"))!;
    fixture.CreateFile("staging/payload/yeni.dll", "yeni-dll");
    UpdatePackageValidator.WriteManifest(payload, "1.0.1");
    return (payload, target, UpdatePackageValidator.TryReadManifest(payload)!);
}

static Exception? InvokeApplyPayload(
    string payload,
    string target,
    UpdateManifest manifest,
    string logPath)
{
    const BindingFlags Any =
        BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    var assembly = LoadUpdaterAssembly();
    var log = Activator.CreateInstance(
        assembly.GetType("UpdateLog", throwOnError: true)!, Any, null, [logPath], null)!;
    // Pencere acmayan, kapatilmis ilerleme gostergesi.
    var presenterType = assembly.GetType("UpdateProgressPresenter", throwOnError: true)!;
    var presenter = RuntimeHelpers.GetUninitializedObject(presenterType);
    presenterType.GetField("_disposed", Any)!.SetValue(presenter, true);
    try
    {
        assembly.GetType("AstralUpdater", throwOnError: true)!
            .GetMethod("ApplyPayload", Any)!
            .Invoke(null, [payload, target, manifest, "Astral.exe", "1.0.1", null, log, presenter]);
        return null;
    }
    catch (TargetInvocationException exception)
    {
        return exception.InnerException ?? exception;
    }
}

static Exception? InvokeRestoreBackup(
    IReadOnlyDictionary<string, string> backups,
    IEnumerable<string> copiedWithoutBackup,
    string logPath)
{
    var assembly = LoadUpdaterAssembly();
    var updaterType = assembly.GetType("AstralUpdater", throwOnError: true)!;
    var logType = assembly.GetType("UpdateLog", throwOnError: true)!;
    var log = Activator.CreateInstance(
        logType,
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
        binder: null,
        args: [logPath],
        culture: null)!;
    var method = updaterType.GetMethod(
        "RestoreBackup",
        BindingFlags.Static | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("RestoreBackup bulunamadi.");

    try
    {
        method.Invoke(null, [backups, copiedWithoutBackup, log]);
        return null;
    }
    catch (TargetInvocationException exception)
    {
        return exception.InnerException ?? exception;
    }
}

static string InvokeFormatFailureDetail(
    Exception exception,
    bool payloadApplied = false)
{
    var updaterType = LoadUpdaterAssembly().GetType("AstralUpdater", throwOnError: true)!;
    var method = updaterType.GetMethod(
        "FormatFailureDetail",
        BindingFlags.Static | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("FormatFailureDetail bulunamadi.");
    return (string)method.Invoke(null, [exception, payloadApplied])!;
}

static Assembly LoadUpdaterAssembly()
{
    var path = Path.Combine(AppContext.BaseDirectory, "Astral.Updater.dll");
    return Assembly.LoadFrom(path);
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

internal sealed class RollbackFixture : IDisposable
{
    public RollbackFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "astral-updater-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        LogPath = Path.Combine(Root, "logs", "updater.log");
    }

    public string Root { get; }

    public string LogPath { get; }

    public string CreateFile(string relativePath, string content)
    {
        var path = Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
