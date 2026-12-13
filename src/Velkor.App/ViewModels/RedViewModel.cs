using System.Net;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.Core.Capabilities;
using Velkor.Core.Journal;
using Velkor.Core.Tweaks;
using Velkor.Windows;
using Velkor.Windows.Changes;
using Velkor.Windows.Dns;

namespace Velkor.App.ViewModels;

public sealed partial class RedViewModel : ObservableObject
{
    public const string Session = ChangeJournal.PersistentPrefix + "red";
    private readonly MainViewModel _main;
    private bool _loading;

    public RedViewModel(MainViewModel main)
    {
        _main = main;
        QosAvailable = CapabilityRules.Check(Capability.QosPerAppPolicy, main.Services.Os).Available;
        Load();
        _ = MeasureAsync();
    }

    public bool QosAvailable { get; }

    [ObservableProperty] public partial bool OptimizeNetwork { get; set; }
    [ObservableProperty] public partial bool PauseDownloads { get; set; }
    [ObservableProperty] public partial bool NicPower { get; set; }
    [ObservableProperty] public partial bool NicIrq { get; set; }
    [ObservableProperty] public partial bool Tcp { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool IsWifi { get; set; }
    [ObservableProperty] public partial string ConnText { get; set; } = "—";
    [ObservableProperty] public partial string ConnSub { get; set; } = "";
    [ObservableProperty] public partial string RouterText { get; set; } = "…";
    [ObservableProperty] public partial string RouterSub { get; set; } = "midiendo";
    [ObservableProperty] public partial string LinkText { get; set; } = "—";
    [ObservableProperty] public partial string DnsText { get; set; } = "—";
    [ObservableProperty] public partial string DnsSub { get; set; } = "";
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial bool HasChanges { get; set; }

    private void Load()
    {
        _loading = true;
        var g = _main.Services.Settings.GameMode;
        OptimizeNetwork = g.OptimizeNetwork;
        PauseDownloads = g.PauseDownloads;
        var active = _main.Services.Journal.ActiveIn(Session);
        NicPower = active.Any(r => r.Kind == "nic" && r.Params.StartsWith(NicPropertyChange.PowerSaving + "|"));
        NicIrq = active.Any(r => r.Kind == "nic" && r.Params.StartsWith(NicPropertyChange.InterruptModeration + "|"));
        Tcp = active.Any(r => r.Kind == "reg" && r.Params == "nagle");
        HasChanges = active.Count > 0;

        var a = DnsService.ActiveAdapters().FirstOrDefault();
        IsWifi = a?.Kind == "Wi-Fi";
        ConnText = a?.Kind ?? "Sin conexión";
        ConnSub = a?.Description ?? "";
        LinkText = a is null ? "—" : a.SpeedBps >= 1_000_000_000 ? $"{a.SpeedBps / 1_000_000_000.0:0.#} Gbps" : $"{a.SpeedBps / 1_000_000} Mbps";
        var dns = DnsService.Current();
        DnsText = dns.Name;
        DnsSub = dns.Primary;
        _loading = false;
    }

    private async Task MeasureAsync()
    {
        var (_, gw) = ActivationProbe.ActiveConnection();
        if (gw is null) { RouterText = "—"; RouterSub = "sin router"; return; }
        var pings = new List<int?>();
        var pinger = new Velkor.Windows.Network.IcmpTcpPinger();
        for (int i = 0; i < 10; i++) { pings.Add(await pinger.PingAsync(gw, CancellationToken.None)); await Task.Delay(100); }
        var ok = pings.Where(p => p is not null).Select(p => p!.Value).Order().ToList();
        if (ok.Count == 0) { RouterText = "—"; RouterSub = "el router no responde al ping"; return; }
        RouterText = $"{ok[ok.Count / 2]} ms";
        int loss = 100 * (pings.Count - ok.Count) / pings.Count;
        RouterSub = loss == 0 ? $"sin pérdida · máx {ok.Max()} ms" : $"{loss} % de pérdida";
    }

    partial void OnOptimizeNetworkChanged(bool value)
    {
        if (_loading) return;
        _main.Services.SaveGameMode(_main.Services.Settings.GameMode with { OptimizeNetwork = value });
    }

    partial void OnPauseDownloadsChanged(bool value)
    {
        if (_loading) return;
        _main.Services.SaveGameMode(_main.Services.Settings.GameMode with { PauseDownloads = value });
    }

    partial void OnNicPowerChanged(bool value) { if (!_loading) _ = ToggleAsync(NicPropertyChange.PowerSaving, value); }
    partial void OnNicIrqChanged(bool value) { if (!_loading) _ = ToggleAsync(NicPropertyChange.InterruptModeration, value); }
    partial void OnTcpChanged(bool value) { if (!_loading) _ = ToggleAsync("tcp", value); }

    private async Task ToggleAsync(string what, bool on)
    {
        IsBusy = true;
        Message = on ? "Aplicando… la red puede cortarse 1-2 segundos." : "Volviendo a como estaba…";
        var journal = _main.Services.Journal;
        var adapters = DnsService.ActiveAdapters();
        string result = await Task.Run(() =>
        {
            var errors = new List<string>();
            if (what == "tcp")
            {
                foreach (var id in new[] { "nagle", "net-throttling" })
                {
                    if (on) { var r = journal.Apply(new RegistryTweakChange(id), Session); if (r.Error is { } e) errors.Add(e); }
                    else errors.AddRange(journal.RevertKind(Session, "reg", id));
                }
            }
            else if (on)
            {
                foreach (var a in adapters)
                {
                    var r = journal.Apply(new NicPropertyChange(a.Name, what), Session);
                    if (r.Error is { } e) errors.Add($"{a.Name}: {e}");
                }
            }
            else
            {
                foreach (var rec in journal.ActiveIn(Session).Where(r => r.Kind == "nic" && r.Params.StartsWith(what + "|")))
                    errors.AddRange(journal.RevertKind(Session, "nic", rec.Params));
            }
            return errors.Count == 0
                ? (journal.DryRun ? "Modo prueba: no se cambió nada de verdad." : "Listo. Se guardó cómo estaba para poder deshacerlo.")
                : string.Join(" · ", errors);
        });
        Message = result;
        IsBusy = false;
        Load();
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        IsBusy = true;
        var errors = await Task.Run(() => _main.Services.Journal.RevertSession(Session));
        Message = errors.Count == 0 ? "Listo: la red volvió a como estaba." : "No se pudo deshacer todo: " + string.Join("; ", errors);
        IsBusy = false;
        Load();
    }
}
