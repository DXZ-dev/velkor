using Velkor.Core.GameMode;

namespace Velkor.Tests;

public class SettingsResolverTests
{
    private static AppSettings App(GameModeSettings? general = null, PowerLevel? persistent = null) =>
        AppSettings.Default with { GameMode = general ?? GameModeSettings.Default, PersistentPower = persistent };

    [Fact]
    public void PerGame_OverridesGeneral()
    {
        var s = App();
        s.PerGame["warzone"] = GameModeSettings.Default with { Power = PowerLevel.Alto };
        Assert.Equal(PowerLevel.Alto, SettingsResolver.For(s, "warzone").Power);
        Assert.Equal(PowerLevel.Maximo, SettingsResolver.For(s, "fortnite").Power);
        Assert.Equal(PowerLevel.Maximo, SettingsResolver.For(s, null).Power);
    }

    [Fact]
    public void Automatic_NeverShowsDialog() =>
        Assert.False(SettingsResolver.ShouldShowDialog(App(GameModeSettings.Default with { SkipDialog = false }), ActivationSource.Automatic));

    [Fact]
    public void Button_ShowsDialogUnlessSkip()
    {
        Assert.True(SettingsResolver.ShouldShowDialog(App(), ActivationSource.Button));
        Assert.False(SettingsResolver.ShouldShowDialog(App(GameModeSettings.Default with { SkipDialog = true }), ActivationSource.Button));
        Assert.True(SettingsResolver.ShouldShowDialog(App(GameModeSettings.Default with { SkipDialog = true }), ActivationSource.OptionsButton));
    }

    [Fact]
    public void PersistentEnergy_IsNotRevertedOnGameExit()
    {
        Assert.False(SettingsResolver.GameModeOwnsPower(App(persistent: PowerLevel.Alto)));
        Assert.True(SettingsResolver.GameModeOwnsPower(App(persistent: null)));
    }

    [Fact]
    public void Defaults_MatchSpec()
    {
        var d = GameModeSettings.Default;
        Assert.Equal(PowerLevel.Maximo, d.Power);
        Assert.True(d.FocusPc && d.OptimizeNetwork && d.AutoDns && d.PauseDownloads && d.Overlay && d.AutoActivate);
        Assert.False(d.CloseBackgroundApps);
        Assert.False(d.SkipDialog);
    }

    [Fact]
    public void MissingFile_LoadsDefaults()
    {
        var dir = Directory.CreateTempSubdirectory();
        var store = new JsonSettingsStore(Path.Combine(dir.FullName, "settings.json"));
        Assert.Equal(GameModeSettings.Default, store.Load().GameMode);
    }

    [Fact]
    public void CorruptFile_LoadsDefaultsAndKeepsBackup()
    {
        var dir = Directory.CreateTempSubdirectory();
        var path = Path.Combine(dir.FullName, "settings.json");
        File.WriteAllText(path, "{ esto no es json");
        var s = new JsonSettingsStore(path).Load();
        Assert.Equal(GameModeSettings.Default, s.GameMode);
        Assert.True(File.Exists(Path.Combine(dir.FullName, "settings.bad.json")));
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var dir = Directory.CreateTempSubdirectory();
        var store = new JsonSettingsStore(Path.Combine(dir.FullName, "settings.json"));
        var s = App(GameModeSettings.Default with { SkipDialog = true }, PowerLevel.Alto);
        s.PerGame["warzone"] = GameModeSettings.Default with { Power = PowerLevel.Normal };
        store.Save(s);
        var back = store.Load();
        Assert.True(back.GameMode.SkipDialog);
        Assert.Equal(PowerLevel.Alto, back.PersistentPower);
        Assert.Equal(PowerLevel.Normal, back.PerGame["warzone"].Power);
    }
}
