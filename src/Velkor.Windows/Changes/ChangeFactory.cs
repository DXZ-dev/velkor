using Velkor.Core.Capabilities;
using Velkor.Core.GameMode;
using Velkor.Core.Hardware;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

public sealed class ChangeFactory(HardwareInfo hardware) : IChangeFactory
{
    public const string NextVersion = "llega en la próxima versión de Velkor";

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
                list.Add(PlannedChange.Of(new ProcessPriorityChange(pid), $"Prioridad alta para {game}"));
                if (!hardware.DedicatedGpu)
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
            else
            {
                list.Add(PlannedChange.Skip("Prioridad alta", "se aplica al abrir el juego"));
            }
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

        if (s.OptimizeNetwork) list.Add(PlannedChange.Skip("Red optimizada", NextVersion));
        if (s.AutoDns) list.Add(PlannedChange.Skip("DNS automática", NextVersion));
        if (s.Overlay) list.Add(PlannedChange.Skip("Indicador de ping y FPS", NextVersion));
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
        _ => null,
    };
}
