using System.Net;
using Velkor.Core.AdBlock;
using Velkor.Core.Dns;
using Velkor.Core.Journal;
using Velkor.Windows.AdBlock;
using Velkor.Windows.Changes;
using Velkor.Windows.Dns;

namespace Velkor.App.Services;

/// <summary>
/// Bloqueador de anuncios por DNS mientras Velkor está abierto. Es el único dueño de la DNS de los adaptadores mientras
/// está encendido: la DNS elegida en la sección DNS pasa a ser la "de subida" y vuelve a ponerse al apagarlo o al salir.
/// </summary>
public sealed class AdBlocker(AppServices app) : IDisposable
{
    /// <summary>Sesión normal (no persistente): si Velkor se cierra de golpe, al arrancar se deshace sola.</summary>
    public const string Session = "bloqueador";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly DnsClientWatcher _who = new();
    private LocalDnsServer? _server;
    private DomainFilter _filter = new([], [], []);
    private ParsedList? _lists;
    private IPAddress[] _original = [];
    private Timer? _refresh;

    public AdBlockStats Stats { get; } = new();
    public bool Active { get; private set; }
    public bool Simulated { get; private set; }
    public DateTime? ListsUpdatedUtc { get; private set; }
    public int ListCount => _filter.Count;
    public bool WhoAvailable { get; private set; }
    public DateTime PausedUntilUtc => _server?.PausedUntilUtc ?? DateTime.MinValue;
    public event Action? Changed;

    /// <summary>Nombre de la DNS de subida (la elegida en DNS o "Tu proveedor").</summary>
    public string UpstreamName => app.Settings.P.AdBlockUpstream ?? "tu proveedor";
    public DnsProvider? UpstreamProvider =>
        app.Settings.P.AdBlockUpstream is { } n ? DnsProviders.Known.FirstOrDefault(p => p.Name == n)
        : _original.Length > 0 ? new DnsProvider("Tu proveedor", _original[0].ToString(), _original.ElementAtOrDefault(1)?.ToString(), DnsKind.Current) : null;

    /// <summary>Enciende el bloqueador. Devuelve null si fue bien o el motivo si no.</summary>
    public async Task<string?> EnableAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (Active) return null;
            var loaded = await BlockListStore.LoadAsync(Sources, false, ct);
            if (loaded is null) return "No se pudo descargar ninguna lista de bloqueo (¿sin internet?). Inténtalo de nuevo en un momento.";
            SetLists(loaded);

            if (app.Settings.DryRun)
            {
                var sim = app.Journal.Apply(new AdBlockDnsChange(""), Session);
                Simulated = Active = sim.Simulated;
                Save(true);
                return null;
            }

            // 1) La DNS que Velkor tuviera puesta se quita: el bloqueador pasa a ser el único que toca los adaptadores.
            string? chosen = app.DnsMgr.AppliedName;
            if (chosen is not null)
            {
                var errors = app.Journal.RevertSession(DnsManager.Session);
                if (errors.Count > 0) return "No se pudo quitar la DNS anterior: " + string.Join("; ", errors);
                if (DnsProviders.Known.Any(p => p.Name == chosen))
                    app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { AdBlockUpstream = chosen } });
            }

            // 2) La DNS original de cada adaptador (router o fija) es la de subida si no hay una elegida.
            _original = DnsService.ActiveAdapters().SelectMany(a => a.DnsServers)
                .Select(s => IPAddress.TryParse(s, out var ip) ? ip : null).OfType<IPAddress>()
                .Where(ip => !IPAddress.IsLoopback(ip) && !ip.IsIPv6LinkLocal && !ip.IsIPv6SiteLocal).Distinct().ToArray();
            var upstream = Upstream();
            if (upstream.Length == 0) return "No hay una conexión de red activa.";

            // 3) Servidor y después los adaptadores. Si algo falla, todo vuelve como estaba.
            WhoAvailable = _who.Start();
            _server = new LocalDnsServer(() => _filter, Stats, WhoAvailable ? _who.WhoAsked : null) { Upstreams = upstream };
            if (_server.Start() is { } err) { _server = null; RestoreChosen(); return err; }
            string fallback = AdBlockFallback.Pick(_original.Select(a => a.ToString())) ?? await RouterDns.FindAsync(ct) ?? "";
            var r = app.Journal.Apply(new AdBlockDnsChange(fallback), Session);
            if (!r.Applied)
            {
                _server.Stop(); _server = null; RestoreChosen();
                return "No se pudo cambiar la DNS de los adaptadores: " + r.Error;
            }
            Active = true;
            Save(true);
            _refresh = new Timer(_ => _ = RefreshListsAsync(false), null, TimeSpan.FromHours(6), TimeSpan.FromHours(6));
            return null;
        }
        finally { _gate.Release(); Changed?.Invoke(); }
    }

    /// <summary>Apaga el bloqueador. <paramref name="remember"/>=false al salir de Velkor (se enciende solo la próxima vez).</summary>
    public IReadOnlyList<string> Disable(bool remember = true)
    {
        _gate.Wait();
        try
        {
            if (!Active) { if (remember) Save(false); return []; }
            var errors = app.Journal.RevertSession(Session);
            _server?.Stop(); _server = null;
            _refresh?.Dispose(); _refresh = null;
            Active = Simulated = false;
            if (remember) Save(false);
            if (errors.Count == 0) RestoreChosen();
            return errors;
        }
        finally { _gate.Release(); Changed?.Invoke(); }
    }

    /// <summary>Vuelve a poner la DNS elegida en la sección DNS (si había una).</summary>
    private void RestoreChosen()
    {
        if (app.Settings.DryRun) return;
        if (app.Settings.P.AdBlockUpstream is { } n && DnsProviders.Known.FirstOrDefault(p => p.Name == n) is { } p)
            app.DnsMgr.Apply(p);
    }

    private IPAddress[] Upstream()
    {
        if (app.Settings.P.AdBlockUpstream is { } n && DnsProviders.Known.FirstOrDefault(p => p.Name == n) is { } p)
            return new[] { p.Primary, p.Secondary }.OfType<string>().Select(IPAddress.Parse).ToArray();
        return _original;
    }

    /// <summary>La sección DNS eligió otra (a mano o en automático): pasa a ser la de subida, sin tocar los adaptadores.</summary>
    public void SetUpstream(DnsProvider? p)
    {
        app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { AdBlockUpstream = p?.Name } });
        if (_server is not null) _server.Upstreams = Upstream();
        Changed?.Invoke();
    }

    public void Pause(TimeSpan t)
    {
        if (_server is null) return;
        _server.PausedUntilUtc = t <= TimeSpan.Zero ? DateTime.MinValue : DateTime.UtcNow + t;
        FlushWindowsCache();
        Changed?.Invoke();
    }

    public void Allow(string domain)
    {
        var list = (app.Settings.P.AdBlockAllowed ?? []).Where(d => d != domain).Append(domain).ToList();
        app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { AdBlockAllowed = list } });
        var blockedMine = (app.Settings.P.AdBlockBlocked ?? []).Where(d => d != domain).ToList();
        app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { AdBlockBlocked = blockedMine } });
        RebuildFilter();
        _server?.ClearCache();
        Stats.Forget(domain);
        FlushWindowsCache(); // Windows guarda la respuesta bloqueada un minuto
        Changed?.Invoke();
    }

    public void Disallow(string domain)
    {
        var list = (app.Settings.P.AdBlockAllowed ?? []).Where(d => d != domain).ToList();
        app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { AdBlockAllowed = list } });
        RebuildFilter();
        _server?.ClearCache();
        FlushWindowsCache();
        Changed?.Invoke();
    }

    public IReadOnlyList<BlockListSource> Sources => BlockListCatalog.Enabled(app.Settings.P.AdBlockLists);

    /// <summary>Enciende o apaga una lista (de las conocidas o una dirección https tuya) y vuelve a cargar.</summary>
    public async Task<string?> SetListAsync(string idOrUrl, bool on)
    {
        var chosen = (app.Settings.P.AdBlockLists ?? BlockListCatalog.Enabled(null).Select(s => s.Id).ToList())
            .Where(x => x != idOrUrl).ToList();
        if (on) chosen.Add(idOrUrl);
        app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { AdBlockLists = chosen } });
        if (chosen.Count == 0) { _lists = new ParsedList(new HashSet<string>(), new HashSet<string>()); RebuildFilter(); Changed?.Invoke(); return null; }
        return await RefreshListsAsync(false);
    }

    public void Block(string domain)
    {
        var list = (app.Settings.P.AdBlockBlocked ?? []).Where(d => d != domain).Append(domain).ToList();
        var allowed = (app.Settings.P.AdBlockAllowed ?? []).Where(d => d != domain).ToList();
        app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { AdBlockBlocked = list, AdBlockAllowed = allowed } });
        RebuildFilter();
        _server?.ClearCache();
        FlushWindowsCache();
        Changed?.Invoke();
    }

    public void Unblock(string domain)
    {
        var list = (app.Settings.P.AdBlockBlocked ?? []).Where(d => d != domain).ToList();
        app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { AdBlockBlocked = list } });
        RebuildFilter();
        _server?.ClearCache();
        FlushWindowsCache();
        Changed?.Invoke();
    }

    public async Task<string?> RefreshListsAsync(bool force)
    {
        var loaded = await BlockListStore.LoadAsync(Sources, force, CancellationToken.None);
        if (loaded is null) return "No se pudo descargar la lista.";
        SetLists(loaded);
        Changed?.Invoke();
        return loaded.FromCache ? "Sin conexión: se usa la lista guardada." : null;
    }

    private void SetLists(LoadedLists loaded)
    {
        _lists = loaded.Lists;
        ListsUpdatedUtc = loaded.UpdatedUtc;
        RebuildFilter();
    }

    private void RebuildFilter()
    {
        _lists ??= new ParsedList(new HashSet<string>(), new HashSet<string>());
        _filter = new DomainFilter(_lists.Blocked, _lists.Allowed, app.Settings.P.AdBlockAllowed ?? [], app.Settings.P.AdBlockBlocked ?? []);
    }

    private void Save(bool on)
    {
        if (app.Settings.P.AdBlock != on) app.SaveSettings(app.Settings with { Prefs = app.Settings.P with { AdBlock = on } });
    }

    private static void FlushWindowsCache() =>
        _ = Task.Run(() => CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), ["/flushdns"]));

    public void Dispose()
    {
        _refresh?.Dispose();
        _server?.Dispose();
        _who.Dispose();
    }
}
