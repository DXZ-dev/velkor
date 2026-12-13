using Velkor.Core.Tweaks;

namespace Velkor.Tests;

public class WindowsOptimizerTests
{
    [Theory]
    [InlineData("Microsoft.WindowsStore")]
    [InlineData("Microsoft.Windows.Photos")]
    [InlineData("Microsoft.WindowsCalculator")]
    [InlineData("Microsoft.MicrosoftEdge.Stable")]
    [InlineData("Microsoft.Xbox.TCUI")]
    [InlineData("Microsoft.XboxIdentityProvider")]
    [InlineData("Microsoft.XboxGamingOverlay")]
    [InlineData("MSTeams")]
    [InlineData("NVIDIACorp.NVIDIAControlPanel")]
    [InlineData("RealtekSemiconductorCorp.RealtekAudioControl")]
    public void Bloat_NeverMatchesProtectedApps(string package) => Assert.Null(BloatCatalog.Match(package));

    [Theory]
    [InlineData("king.com.CandyCrushSaga", "games")]
    [InlineData("Microsoft.BingNews", "news")]
    [InlineData("Microsoft.BingWeather", "news")]
    [InlineData("Clipchamp.Clipchamp", "clipchamp")]
    [InlineData("Microsoft.MicrosoftSolitaireCollection", "solitaire")]
    [InlineData("Microsoft.GetHelp", "tips")]
    [InlineData("MicrosoftTeams", "teams")]
    [InlineData("Microsoft.GamingApp", "xbox")]
    public void Bloat_MatchesKnownJunk(string package, string id) => Assert.Equal(id, BloatCatalog.Match(package)?.Id);

    [Fact]
    public void Bloat_XboxIsOffByDefault() => Assert.False(BloatCatalog.Items.Single(i => i.Id == "xbox").DefaultOn);

    [Theory]
    [InlineData("Spotify", true)]
    [InlineData("MicrosoftEdgeAutoLaunch_6B2C3F", true)]
    [InlineData("com.squirrel.Teams.Teams", true)]
    [InlineData("EpicGamesLauncher", true)]
    [InlineData("Discord", false)]
    [InlineData("SecurityHealth", false)]
    [InlineData("RtkAudUService", false)]
    [InlineData("OneDrive", false)]
    [InlineData("TeamViewer", false)]
    public void Startup_OnlyNonEssential(string name, bool removable) => Assert.Equal(removable, StartupCatalog.IsNonEssential(name));

    [Fact]
    public void Services_ClosedList_NoCriticalOnes()
    {
        string[] critical = ["wuauserv", "WinDefend", "BITS", "Audiosrv", "Dhcp", "Dnscache", "XblAuthManager", "XboxNetApiSvc", "SysMain", "WSearch"];
        Assert.DoesNotContain(ServicesCatalog.ToManual, s => critical.Contains(s, StringComparer.OrdinalIgnoreCase));
        Assert.Contains("Fax", ServicesCatalog.ToManual);
    }
}
