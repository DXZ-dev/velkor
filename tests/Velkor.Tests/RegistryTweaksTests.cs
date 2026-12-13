using Velkor.Core.Tweaks;

namespace Velkor.Tests;

public class RegistryTweaksTests
{
    [Fact]
    public void Ids_AreUnique_AndOnlyTouchSafeRoots()
    {
        Assert.Equal(RegistryTweaks.All.Count, RegistryTweaks.All.Select(t => t.Id).Distinct().Count());
        foreach (var v in RegistryTweaks.All.SelectMany(t => t.Values))
        {
            Assert.Contains(v.Hive, new[] { "HKLM", "HKCU" });
            Assert.True(v.Path.StartsWith("SOFTWARE", StringComparison.OrdinalIgnoreCase) || v.Path.StartsWith(@"SYSTEM\CurrentControlSet\Services\Tcpip", StringComparison.OrdinalIgnoreCase)
                        || (v.Hive == "HKCU" && v.Path == @"System\GameConfigStore"),
                $"ruta no permitida: {v.Path}");
        }
    }

    [Fact]
    public void Telemetry_IsMinimumAllowedOnHomeAndPro_NotZero()
    {
        var t = RegistryTweaks.ById("telemetry")!;
        Assert.Equal("1", t.Values.Single().Data); // 0 solo existe en Enterprise/Education; en Home/Pro rompe Windows Update
    }

    [Fact]
    public void Recall_OnlyOn24H2AndLater()
    {
        Assert.Equal(26100, RegistryTweaks.ById("recall")!.MinBuild);
    }

    [Fact]
    public void Nagle_IsPerInterface()
    {
        Assert.All(RegistryTweaks.ById("nagle")!.Values, v => Assert.Contains("{iface}", v.Path));
    }
}

public class FocusOptionsTests
{
    [Fact]
    public void FocusOn_RespectsMasterAndPerOption()
    {
        var g = Velkor.Core.GameMode.GameModeSettings.Default;
        Assert.True(g.FocusOn("game-dvr"));
        Assert.False((g with { FocusOff = ["game-dvr"] }).FocusOn("game-dvr"));
        Assert.True((g with { FocusOff = ["game-dvr"] }).FocusOn("priority"));
        Assert.False((g with { FocusPc = false }).FocusOn("priority"));
    }
}
