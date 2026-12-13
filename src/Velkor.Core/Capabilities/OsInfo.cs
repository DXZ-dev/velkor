using System.Runtime.InteropServices;

namespace Velkor.Core.Capabilities;

/// <summary>Lo que se sabe del Windows donde corre Velkor. Cada pieza se detecta, nunca se supone.</summary>
public sealed record OsInfo(
    int Build,
    string Edition,
    Architecture Arch,
    bool HasWifi,
    bool HasBattery,
    bool IsAdmin,
    bool HasSystemRestore,
    bool HasWmiProcessTrace,
    bool HasDeliveryOptimization,
    bool IsModifiedWindows)
{
    public bool IsWindows11 => Build >= 22000;
    public bool IsHome => Edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase);
}
