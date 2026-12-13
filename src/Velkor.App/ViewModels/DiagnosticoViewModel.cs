using System.Collections.ObjectModel;
using System.Net;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.Core.Diagnostics;
using Velkor.Windows;
using Velkor.Windows.Changes;
using Velkor.Windows.Diagnostics;

namespace Velkor.App.ViewModels;

public sealed record RouteNode(string Name, string Value, string Loss, string Detail, bool Problem, bool HasData, bool Last);

public sealed partial class FixRow(Fix fix, string state) : ObservableObject
{
    public Fix Fix { get; } = fix;
    public string Title => Fix.Title;
    public string Detail => Fix.Detail;
    /// <summary>"auto" (se puede aplicar), "active" (ya está puesto) o "manual".</summary>
    [ObservableProperty] public partial string State { get; set; } = state;
}

public sealed record DiagEntry(DateTimeOffset When, string Target, string Verdict, int? ServerMs);

public sealed partial class DiagnosticoViewModel : ObservableObject
{
    private static readonly string HistoryFile = Path.Combine(AppPaths.Sessions, "diagnosticos.json");
    private readonly MainViewModel _main;

    public DiagnosticoViewModel(MainViewModel main)
    {
        _main = main;
        LoadHistory();
    }

    public ObservableCollection<RouteNode> Nodes { get; } = [];
    public ObservableCollection<FixRow> Fixes { get; } = [];
    public ObservableCollection<DiagEntry> History { get; } = [];

    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool HasResult { get; set; }
    [ObservableProperty] public partial bool HasProblem { get; set; }
    [ObservableProperty] public partial string Progress { get; set; } = "";
    [ObservableProperty] public partial string Verdict { get; set; } = "";
    [ObservableProperty] public partial string TargetText { get; set; } = "";
    [ObservableProperty] public partial string Technical { get; set; } = "";
    [ObservableProperty] public partial bool ShowTechnical { get; set; }
    [ObservableProperty] public partial string ApplyText { get; set; } = "";
    [ObservableProperty] public partial bool CanApply { get; set; }

    [RelayCommand] private void ToggleTechnical() => ShowTechnical = !ShowTechnical;

    [RelayCommand]
    private async Task RunAsync()
    {
        if (IsBusy) return;
        IsBusy = true; HasResult = false; ShowTechnical = false;
        var svc = _main.Services;
        IPAddress target = svc.Monitor.Target ?? IPAddress.Parse("1.1.1.1");
        string label = svc.PingTargetLabel;
        TargetText = $"Hasta: {label} ({target})";
        try
        {
            var (kind, _) = ActivationProbe.ActiveConnection();
            var progress = new Progress<string>(p => Progress = p);
            var wifiTask = kind == "Wi-Fi" ? Task.Run(RouteTracer.Wifi) : Task.FromResult<WifiInfo?>(null);
            var hops = await RouteTracer.TraceAsync(target, TimeSpan.FromSeconds(30), progress, CancellationToken.None);
            var report = RouteAnalyzer.Analyze(hops, kind, await wifiTask);
            Show(report, kind, label);
            Save(new DiagEntry(DateTimeOffset.Now, label, report.Verdict, report.Segments.LastOrDefault()?.MedianMs));
        }
        catch (Exception e)
        {
            Verdict = "No se pudo terminar el diagnóstico: " + e.Message;
            HasResult = true; HasProblem = false;
        }
        finally { IsBusy = false; Progress = ""; }
    }

    private void Show(RouteReport r, string kind, string label)
    {
        Nodes.Clear();
        Nodes.Add(new RouteNode("Tu PC", kind, "", "", false, false, false));
        for (int i = 0; i < r.Segments.Count; i++)
        {
            var s = r.Segments[i];
            string name = i == 0 ? (kind == "Wi-Fi" ? "Wi-Fi / Router" : "Router") : i == r.Segments.Count - 1 ? label : s.Name;
            string value = s.MedianMs is { } m ? $"{m} ms" : "—";
            string loss = s.MedianMs is null ? "" : $"{s.LossPct} % pérdida";
            Nodes.Add(new RouteNode(name, value, loss, s.Detail, s.Problem, s.MedianMs is not null, i == r.Segments.Count - 1));
        }
        Verdict = r.Verdict;
        HasProblem = r.Fixes.Count > 0;
        Technical = r.Technical;
        Fixes.Clear();
        foreach (var f in r.Fixes) Fixes.Add(new FixRow(f, !f.Automatic ? "manual" : IsActive(f.Id) ? "active" : "auto"));
        UpdateApply();
        HasResult = true;
    }

    private void UpdateApply()
    {
        int n = Fixes.Count(f => f.State == "auto");
        CanApply = n > 0;
        ApplyText = n == 1 ? "Aplicar 1 arreglo y repetir prueba" : $"Aplicar {n} arreglos y repetir prueba";
    }

    private bool IsActive(string id)
    {
        var s = _main.Services.Settings.GameMode;
        return id switch
        {
            "wifiscan" => s.OptimizeNetwork,
            "downloads" => s.PauseDownloads,
            "nicpower" => _main.Services.Journal.ActiveIn(RedViewModel.Session).Any(r => r.Kind == "nic" && r.Params.StartsWith(NicPropertyChange.PowerSaving + "|")),
            _ => false,
        };
    }

    [RelayCommand]
    private async Task ApplyOneAsync(FixRow row)
    {
        if (row.State != "auto") return;
        await Task.Run(() => Apply(row.Fix.Id)); // PowerShell por adaptador: fuera de la ventana
        row.State = IsActive(row.Fix.Id) ? "active" : "auto";
        UpdateApply();
    }

    [RelayCommand]
    private async Task ApplyAllAsync()
    {
        foreach (var row in Fixes.Where(f => f.State == "auto").ToList())
        {
            await Task.Run(() => Apply(row.Fix.Id));
            row.State = IsActive(row.Fix.Id) ? "active" : "auto";
        }
        UpdateApply();
        await RunAsync();
    }

    private void Apply(string id)
    {
        var svc = _main.Services;
        switch (id)
        {
            case "wifiscan": svc.SaveGameMode(svc.Settings.GameMode with { OptimizeNetwork = true }); break;
            case "downloads": svc.SaveGameMode(svc.Settings.GameMode with { PauseDownloads = true }); break;
            case "nicpower":
                foreach (var a in Velkor.Windows.Dns.DnsService.ActiveAdapters())
                    svc.Journal.Apply(new NicPropertyChange(a.Name, NicPropertyChange.PowerSaving), RedViewModel.Session);
                break;
        }
    }

    private void LoadHistory()
    {
        try
        {
            if (!File.Exists(HistoryFile)) return;
            foreach (var e in JsonSerializer.Deserialize<List<DiagEntry>>(File.ReadAllText(HistoryFile)) ?? []) History.Add(e);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    private void Save(DiagEntry e)
    {
        History.Insert(0, e);
        while (History.Count > 8) History.RemoveAt(History.Count - 1);
        try { AppPaths.WriteAtomic(HistoryFile, JsonSerializer.Serialize(History.ToList())); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
}
