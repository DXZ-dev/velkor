namespace Velkor.Core.Tweaks;

public enum RegKind { DWord, String }

/// <param name="Hive">"HKLM" o "HKCU".</param>
/// <param name="Path">Puede llevar {iface}: se repite para cada adaptador de red activo.</param>
/// <param name="Data">Valor nuevo; null = borrar el valor.</param>
public sealed record RegValue(string Hive, string Path, string Name, RegKind Kind, string? Data);

/// <param name="MinBuild">Solo en Windows con este build o mayor (p. ej. Recall: 26100).</param>
public sealed record RegistryTweak(string Id, string Title, string Detail, IReadOnlyList<RegValue> Values, int MinBuild = 0);

/// <summary>Lista cerrada de ajustes de registro que Velkor sabe poner y quitar. Nada fuera de esta lista.</summary>
public static class RegistryTweaks
{
    private const string Mm = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";

    private static RegValue D(string hive, string path, string name, uint v) => new(hive, path, name, RegKind.DWord, v.ToString());

    public static readonly IReadOnlyList<RegistryTweak> All =
    [
        // Red
        new("net-throttling", "Red sin freno multimedia", "Windows deja de limitar la red mientras suena audio o video",
            [D("HKLM", Mm, "NetworkThrottlingIndex", 0xFFFFFFFF), D("HKLM", Mm, "SystemResponsiveness", 10)]),
        new("nagle", "Paquetes sin espera (Nagle)", "Envía cada paquete al momento en lugar de juntarlos",
            [D("HKLM", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{iface}", "TcpAckFrequency", 1),
             D("HKLM", @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{iface}", "TCPNoDelay", 1)]),

        // Mientras juegas
        new("win-gamemode", "Modo Juego de Windows", "Windows deja de hacer tareas pesadas en segundo plano",
            [D("HKCU", @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1), D("HKCU", @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1)]),
        new("game-dvr", "Sin grabación de Xbox Game Bar", "Graba en segundo plano y quita FPS",
            [D("HKCU", @"System\GameConfigStore", "GameDVR_Enabled", 0),
             D("HKCU", @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0)]),

        // Privacidad
        new("telemetry", "Telemetría al mínimo", "Envía solo lo obligatorio",
            [D("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 1)]),
        new("adid", "Quitar ID de publicidad", "Sin anuncios personalizados",
            [D("HKCU", @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0)]),
        new("start-ads", "Sin anuncios en Inicio", "Ni apps sugeridas",
            [D("HKCU", Cdm, "SystemPaneSuggestionsEnabled", 0), D("HKCU", Cdm, "SubscribedContent-338388Enabled", 0),
             D("HKCU", Cdm, "SubscribedContent-338389Enabled", 0), D("HKCU", Cdm, "SilentInstalledAppsEnabled", 0)]),
        new("activity", "Historial de actividad", "No guarda lo que haces",
            [D("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0),
             D("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0)]),
        new("recall", "Recall y capturas de IA", "En Windows 11 que lo traen",
            [D("HKCU", @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1)], MinBuild: 26100),
        new("location", "Ubicación para apps", "Algunas apps la necesitan",
            [new("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", RegKind.String, "Deny")]),

        // Sistema
        new("bg-apps", "Apps en segundo plano", "No corren si no las abres",
            [D("HKCU", @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1),
             D("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0)]),
        new("do-p2p", "Compartir actualizaciones", "No sube datos a otras PCs",
            [D("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0)]),
    ];

    public static RegistryTweak? ById(string id) => All.FirstOrDefault(t => t.Id == id);
}
