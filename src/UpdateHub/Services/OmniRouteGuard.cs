using System.Diagnostics;
using System.Net.NetworkInformation;
using UpdateHub.Models;

namespace UpdateHub.Services;

/// <summary>
/// npm ile global kurulu omniroute çalışırken Windows dosyaları kilitler (EBUSY). Güncellemeden önce
/// sunucuyu durdurur, sonra (önceden çalışıyorsa) yeniden başlatır.
/// </summary>
public sealed class OmniRouteGuard
{
    public const int Port = 20128;
    private const string Command = "omniroute";

    private readonly Func<bool> _isRunning;
    private readonly Func<Action<string>, CancellationToken, Task> _stop;
    private readonly Action _start;

    public OmniRouteGuard(ProcessRunner runner) : this(PortInUse, (log, ct) => RunStopAsync(runner, log, ct), Launch)
    {
    }

    /// <summary>Testler için: gerçek port ve süreç yerine verilen işlevler kullanılır.</summary>
    public OmniRouteGuard(Func<bool> isRunning, Func<Action<string>, CancellationToken, Task> stop, Action start)
    {
        _isRunning = isRunning;
        _stop = stop;
        _start = start;
    }

    /// <summary>"omniroute stop"un kapanmasını bekleme süresi.</summary>
    public TimeSpan StopTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public static bool Applies(PackageUpdate p) =>
        p.Source == SourceKind.Npm && p.Id.Equals(Command, StringComparison.OrdinalIgnoreCase);

    public bool IsRunning() => _isRunning();

    /// <summary>
    /// "omniroute stop"u çalıştırır. Çalışmıyorken de 0 döndürdüğü için çıkış koduna bakılmaz; port boşalana kadar beklenir.
    /// </summary>
    /// <returns>Sunucu kapandıysa true.</returns>
    public async Task<bool> StopAsync(Action<string> log, CancellationToken ct)
    {
        await _stop(log, ct);
        var deadline = DateTime.UtcNow + StopTimeout;
        while (_isRunning())
        {
            if (DateTime.UtcNow >= deadline)
                return false;
            await Task.Delay(100, ct);
        }
        return true;
    }

    /// <summary>Arka planda başlatır; beklemez, çıktı borusu açmaz.</summary>
    public void Start() => _start();

    private static bool PortInUse() =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == Port);

    private static async Task RunStopAsync(ProcessRunner runner, Action<string> log, CancellationToken ct)
    {
        if (ExecutableLocator.Find(Command) is not { } exe)
            throw new FileNotFoundException("omniroute PATH'te bulunamadı.");
        await runner.RunAsync(exe, ["stop"], (l, _) => log(l), ct);
    }

    private static void Launch()
    {
        // ProcessRunner çıktıyı borudan okur ve boru kapanana kadar bekler; arka plandaki sunucu boruyu
        // devralırsa UpdateHub takılır. Bu yüzden boru açmadan doğrudan başlatılır.
        if (ExecutableLocator.Find(Command) is not { } exe)
            throw new FileNotFoundException("omniroute PATH'te bulunamadı.");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in (string[])["serve", "--daemon", "--no-open", "--no-tray"])
            info.ArgumentList.Add(a);
        Process.Start(info)?.Dispose();
    }
}
