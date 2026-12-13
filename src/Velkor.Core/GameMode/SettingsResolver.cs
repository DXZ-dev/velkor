namespace Velkor.Core.GameMode;

public static class SettingsResolver
{
    /// <summary>Configuración que se usa para un juego: la suya propia si la tiene, si no la general.</summary>
    public static GameModeSettings For(AppSettings s, string? gameId) =>
        gameId is not null && s.PerGame.TryGetValue(gameId, out var own) ? own : s.GameMode;

    /// <summary>La activación automática nunca abre la ventana; el botón la abre salvo que se marcara la casilla.</summary>
    public static bool ShouldShowDialog(AppSettings s, ActivationSource source) => source switch
    {
        ActivationSource.Automatic => false,
        ActivationSource.OptionsButton => true,
        _ => !s.GameMode.SkipDialog,
    };

    /// <summary>Si Energía está en “hasta que yo lo detenga”, el Modo Juego no toca la energía.</summary>
    public static bool GameModeOwnsPower(AppSettings s) => s.PersistentPower is null;
}
