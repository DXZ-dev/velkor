using Velkor.Core.Capabilities;
using Velkor.Core.GameMode;
using Velkor.Core.Hardware;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

public sealed class ChangeFactory(HardwareInfo hardware) : IChangeFactory
{
    public IReadOnlyList<PlannedChange> Build(GameModeContext ctx)
    {
        var s = ctx.Settings;
        var list = new List<PlannedChange>();

        if (s.Power != PowerLevel.Normal)
        {
            if (!ctx.OwnsPower)
                list.Add(PlannedChange.Skip("Plan de energía", "ya está activo desde Energía"));
            else if (s.Power == PowerLevel.Maximo && !CapabilityRules.Check(Capability.UltimatePowerPlan, ctx.Os).Available)
                list.Add(PlannedChange.Of(new PowerPlanChange(PowerLevel.Alto), "Alto rendimiento (Máximo no existe en tu Windows)"));
            else
                list.Add(PlannedChange.Of(new PowerPlanChange(s.Power), s.Power == PowerLevel.Maximo ? "Máximo rendimiento" : "Alto rendimiento"));

            if (s.Power == PowerLevel.Maximo)
                list.Add(PlannedChange.Of(new VisualEffectsChange(), "Sin animaciones ni transparencias"));
        }

        if (s.FocusPc)
        {
            string game = ctx.Game?.Name ?? "el juego";
            if (ctx.Pid is { } pid)
            {
                if (s.FocusOn("priority")) list.Add(PlannedChange.Of(new ProcessPriorityChange(pid), $"Prioridad alta para {game}"));
                if (!s.FocusOn("gpu")) { }
                else if (!hardware.DedicatedGpu)
                    list.Add(PlannedChange.Skip("Gráfica dedicada", "tu PC usa gráficos integrados"));
                else if (GpuPreferenceChange.ExePathOf(pid) is { } exe)
                {
                    // Windows lee esta preferencia al arrancar el juego: con el juego ya abierto solo sirve
                    // para la próxima vez. Por eso se guarda de forma permanente y se dice así.
                    if (GpuPreferenceChange.IsDedicated(exe))
                        list.Add(PlannedChange.Skip("Gráfica dedicada", "ya estaba elegida para este juego"));
                    else
                        list.Add(PlannedChange.Of(new GpuPreferenceChange(exe),
                            "Gráfica dedicada guardada: Windows la usa desde la próxima vez que abras el juego"));
                }
            }
            else if (s.FocusOn("priority"))
            {
                list.Add(PlannedChange.Skip("Prioridad alta", "se aplica al abrir el juego"));
            }
            if (s.FocusOn("win-gamemode")) list.Add(PlannedChange.Of(new RegistryTweakChange("win-gamemode"), "Modo Juego de Windows encendido"));
            if (s.FocusOn("game-dvr")) list.Add(PlannedChange.Of(new RegistryTweakChange("game-dvr"), "Grabación de Xbox Game Bar apagada"));
            if (s.FocusOn("others")) list.Add(PlannedChange.Of(new BackgroundPriorityChange(), "Los demás programas con prioridad baja"));
            if (s.FocusOn("standby") && ctx.Profile == PcProfile.Basico)
                list.Add(PlannedChange.Of(new StandbyPurgeChange(), "Memoria en espera liberada"));
        }

        if (s.PauseDownloads)
        {
            bool qos = CapabilityRules.Check(Capability.QosPerAppPolicy, ctx.Os).Available;
            list.Add(PlannedChange.Of(new DownloadThrottleChange(qos),
                qos ? "Descargas de Steam, Epic y OneDrive en pausa" : "Optimización de entrega en pausa"));
            if (!qos) list.Add(PlannedChange.Skip("Limitar descargas por programa", "no disponible en Windows Home"));
        }

        if (s.CloseBackgroundApps)
            list.Add(PlannedChange.Of(new BackgroundAppsChange(), "Apps en segundo plano cerradas"));

        if (s.OptimizeNetwork)
        {
            list.Add(PlannedChange.Of(new FlushDnsChange(), "Caché DNS vaciada"));
            string? exe = ctx.Pid is { } gp ? GpuPreferenceChange.ExePathOf(gp) : null;
            if (exe is null)
                list.Add(PlannedChange.Skip("Prioridad de red para el juego", "se aplica al abrir el juego"));
            else if (!CapabilityRules.Check(Capability.QosPerAppPolicy, ctx.Os).Available)
                list.Add(PlannedChange.Skip("Prioridad de red para el juego", "no disponible en Windows Home"));
            else
                list.Add(PlannedChange.Of(new GameQosChange(Path.GetFileName(exe)), "Paquetes del juego con prioridad (QoS)"));
            if (WifiScanChange.WifiAdapter() is { } wifi)
                list.Add(PlannedChange.Of(new WifiScanChange(wifi), "Búsqueda de redes Wi-Fi en pausa"));
        }
        if (s.AutoDns) list.Add(PlannedChange.Skip("DNS automática", "se cambia sola en la sección DNS, nunca con el juego abierto"));
        if (s.Overlay) list.Add(PlannedChange.Of(new OverlayChange(), "Indicador de ping y FPS encima del juego (Ctrl+Shift+L lo oculta)"));
        return list;
    }

    /// <summary>Recrea un cambio guardado para poder deshacerlo tras un cierre inesperado.</summary>
    public static IChange? Rehydrate(string kind, string p) => kind switch
    {
        "priority" when int.TryParse(p, out var pid) => new ProcessPriorityChange(pid),
        "power" when Enum.TryParse<PowerLevel>(p, out var lvl) => new PowerPlanChange(lvl),
        "visual" => new VisualEffectsChange(),
        "downloads" => new DownloadThrottleChange(p == "qos"),
        "closeapps" => new BackgroundAppsChange(),
        "gpu" => new GpuPreferenceChange(p),
        "dns" => DnsChange.FromParams(p),
        "reg" => new RegistryTweakChange(p),
        "nic" => NicPropertyChange.FromParams(p),
        "qos" => new GameQosChange(p),
        "wifiscan" => new WifiScanChange(p),
        "flushdns" => new FlushDnsChange(),
        "appx" => new AppxRemoveChange(p),
        "startup" => StartupDisableChange.FromParams(p),
        "service" => new ServiceManualChange(p),
        "hibernate" => new HibernateChange(),
        "bgpriority" => new BackgroundPriorityChange(),
        "standby" => new StandbyPurgeChange(),
        "overlay" => new OverlayChange(),
        "adblock" => new AdBlockDnsChange(p),
        _ => null,
    };
}
