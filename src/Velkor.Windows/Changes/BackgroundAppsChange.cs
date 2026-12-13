using System.Diagnostics;
using System.Text.Json;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

/// <summary>Cierra navegadores y similares (como si pulsaras la X). Discord nunca se cierra. No se reabren solos.</summary>
public sealed class BackgroundAppsChange : IChange
{
    public static readonly string[] Targets = ["chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "Spotify"];
    public static readonly string[] Never = ["Discord", "DiscordPTB", "DiscordCanary"];

    public string Kind => "closeapps";
    public string Params => "";
    public string Group => "Rendimiento";
    public string Description => "Apps en segundo plano cerradas";

    public ChangeState Capture() =>
        new(JsonSerializer.Serialize(Targets.Where(t => Process.GetProcessesByName(t).Length > 0).ToArray()));

    public void Apply()
    {
        foreach (var name in Targets.Except(Never, StringComparer.OrdinalIgnoreCase))
            foreach (var p in Process.GetProcessesByName(name))
                using (p)
                {
                    try { if (p.MainWindowHandle != 0) p.CloseMainWindow(); }
                    catch (InvalidOperationException) { }
                }
    }

    public void Revert(ChangeState before) { } // no se reabren programas del usuario
}
