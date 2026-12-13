using Velkor.Core.Games;

namespace Velkor.Tests;

public class GameCatalogTests
{
    [Fact]
    public void Catalog_Has39Games() => Assert.Equal(39, GameCatalog.LoadEmbedded().Games.Count);

    [Fact]
    public void Match_IsCaseInsensitive_AndIgnoresPath()
    {
        var c = GameCatalog.LoadEmbedded();
        Assert.Equal("fortnite", c.Match(@"C:\Games\fortniteclient-win64-shipping.EXE")?.Id);
        Assert.Equal("warzone", c.Match("cod.exe")?.Id);
        Assert.Null(c.Match("notepad.exe"));
    }

    [Fact]
    public void ExesAreUniqueAcrossGames()
    {
        var all = GameCatalog.LoadEmbedded().Games.SelectMany(g => g.Exes.Select(e => e.ToLowerInvariant())).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void AddCustom_MatchesNewExe()
    {
        var c = GameCatalog.LoadEmbedded();
        c.AddCustom(new GameEntry("custom-x", "Mi juego", ["MiJuego.exe"], "Manual"));
        Assert.Equal("custom-x", c.Match("mijuego.exe")?.Id);
    }
}

public class RunningGamesTests
{
    private static readonly GameEntry Fn = new("fortnite", "Fortnite", ["a.exe"], "Epic");

    [Fact]
    public void Deactivates_OnlyAfterLastGameExits()
    {
        var r = new RunningGames();
        int started = 0, ended = 0;
        r.FirstGameStarted += (_, _) => started++;
        r.LastGameExited += () => ended++;
        r.OnStarted(1, Fn); r.OnStarted(2, Fn);
        r.OnExited(1);
        Assert.Equal(0, ended);
        r.OnExited(2);
        Assert.Equal(1, started);
        Assert.Equal(1, ended);
    }

    [Fact]
    public void SamePidExitTwice_DoesNotFireTwice()
    {
        var r = new RunningGames();
        int ended = 0;
        r.LastGameExited += () => ended++;
        r.OnStarted(1, Fn);
        r.OnExited(1); r.OnExited(1);
        Assert.Equal(1, ended);
    }

    [Fact]
    public void UnknownPidExit_IsIgnored()
    {
        var r = new RunningGames();
        int ended = 0;
        r.LastGameExited += () => ended++;
        r.OnExited(42);
        Assert.Equal(0, ended);
        Assert.Null(r.Current);
    }
}

public class InstalledNameMatchTests
{
    private static readonly GameCatalog Catalog = GameCatalog.LoadEmbedded();

    [Theory]
    [InlineData("Call of Duty", "warzone")]
    [InlineData("Call of Duty®", "warzone")]
    [InlineData("VALORANT", "valorant")]
    [InlineData("Battlefield™ 2042", "battlefield")]
    [InlineData("EA SPORTS FC™ 25", "eafc")]
    [InlineData("Overwatch", "overwatch")]
    [InlineData("Tom Clancy's Rainbow Six® Siege X", "r6")]
    [InlineData("Grand Theft Auto V Enhanced", "gta")]
    [InlineData("Rust", "rust")]
    [InlineData("Fortnite", "fortnite")]
    [InlineData("Call of Duty®: Black Ops Cold War", "coldwar")]
    public void Matches_LauncherDisplayNames(string displayName, string id) =>
        Assert.Equal(id, Catalog.MatchInstalledName(displayName)?.Id);

    [Theory]
    [InlineData("RustDesk")]
    [InlineData("Notepad++")]
    [InlineData("Call of Duty Companion App")]
    [InlineData("Halo")]
    [InlineData("")]
    public void DoesNotMatch_UnrelatedPrograms(string displayName) =>
        Assert.Null(Catalog.MatchInstalledName(displayName));
}
