using System.Runtime.InteropServices;
using Velkor.Core.Capabilities;

namespace Velkor.Tests;

public class CapabilityRulesTests
{
    private static OsInfo Os(int build = 26200, string edition = "Professional", bool wifi = true,
        bool battery = false, bool restore = true, bool wmiTrace = true, bool dosvc = true) =>
        new(build, edition, Architecture.X64, wifi, battery, true, restore, wmiTrace, dosvc, false);

    [Fact]
    public void Recall_RequiresBuild26100()
    {
        Assert.True(CapabilityRules.Check(Capability.Recall, Os(26200)).Available);
        var old = CapabilityRules.Check(Capability.Recall, Os(22631));
        Assert.False(old.Available);
        Assert.Equal("Solo en Windows 11 24H2 o posterior", old.Reason);
    }

    [Fact]
    public void WifiTweaks_HiddenWithoutWifi()
    {
        Assert.False(CapabilityRules.Check(Capability.WifiTweaks, Os(wifi: false)).Available);
        Assert.True(CapabilityRules.Check(Capability.WifiTweaks, Os(wifi: true)).Available);
    }

    [Fact]
    public void QosPerApp_Home_UsesFallback()
    {
        var s = CapabilityRules.Check(Capability.QosPerAppPolicy, Os(edition: "Core"));
        Assert.False(s.Available);
        Assert.Equal("No disponible en Windows Home", s.Reason);
    }

    [Fact]
    public void Build14393_IsSupported()
    {
        Assert.True(CapabilityRules.IsSupportedOs(Os(14393)));
        Assert.False(CapabilityRules.IsSupportedOs(Os(10586)));
    }

    [Fact]
    public void ModifiedWindows_WithoutSystemRestore_ReportsReason()
    {
        var s = CapabilityRules.Check(Capability.SystemRestore, Os(restore: false));
        Assert.False(s.Available);
        Assert.Equal("Restaurar sistema no está en tu Windows", s.Reason);
    }

    [Fact]
    public void BatteryWarning_OnlyWithBattery()
    {
        Assert.False(CapabilityRules.Check(Capability.BatteryWarning, Os(battery: false)).Available);
        Assert.True(CapabilityRules.Check(Capability.BatteryWarning, Os(battery: true)).Available);
    }
}
