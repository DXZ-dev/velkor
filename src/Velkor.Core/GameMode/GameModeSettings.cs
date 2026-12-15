using System.Text.Json.Serialization;

namespace Velkor.Core.GameMode;

[JsonConverter(typeof(JsonStringEnumConverter<PowerLevel>))]
public enum PowerLevel { Normal, Alto, Maximo }

public enum ActivationSource { Button, OptionsButton, Automatic }

/// <summary>Configuración del Modo Juego. La ventana del botón y la pantalla Modo Juego editan la misma.</summary>
public sealed record GameModeSettings(
    PowerLevel Power,
    bool FocusPc,
    bool OptimizeNetwork,
    bool AutoDns,
    bool PauseDownloads,
    bool CloseBackgroundApps,
    bool Overlay,
    bool SkipDialog,
    bool AutoActivate,
    IReadOnlyList<string>? FocusOff = null)
{
    /// <summary>Opciones de “Enfocar la PC” que el usuario apagó en Rendimiento.</summary>
    public bool FocusOn(string id) => FocusPc && !(FocusOff ?? []).Contains(id);

    public static readonly GameModeSettings Default =
        new(PowerLevel.Maximo, true, true, true, true, false, true, false, true);
}

public sealed record AppSettings(
    GameModeSettings GameMode,
    Dictionary<string, GameModeSettings> PerGame,
    PowerLevel? PersistentPower,
    bool DryRun,
    List<CustomGame> CustomGames,
    AppPrefs? Prefs = null)
{
    public static AppSettings Default => new(GameModeSettings.Default, new(), null,
#if DEBUG
        true,
#else
        false,
#endif
        new(), AppPrefs.Default);

    /// <summary>Nunca null (un settings.json viejo no lo trae).</summary>
    public AppPrefs P => Prefs ?? AppPrefs.Default;
}

/// <summary>Preferencias de las demás pantallas (DNS, Red, Rendimiento, Ajustes).</summary>
public sealed record AppPrefs(
    string? DnsLastChange = null,
    string OverlayPosition = "ArribaDer",
    bool StartWithWindows = false,
    bool CloseToTray = true,
    bool NotifySpikes = true,
    string? ProfileOverride = null,
    Dictionary<string, string>? PingRegion = null,
    bool AdBlock = false,
    string? AdBlockUpstream = null,
    List<string>? AdBlockAllowed = null,
    List<string>? AdBlockLists = null,
    List<string>? AdBlockBlocked = null,
    bool GuideSeen = false)
{
    public static readonly AppPrefs Default = new();
}

public sealed record CustomGame(string Id, string Name, string ExePath);

public interface ISettingsStore
{
    AppSettings Load();
    void Save(AppSettings settings);
}
