namespace Velkor.Core.Capabilities;

public enum Capability
{
    UltimatePowerPlan,
    QosPerAppPolicy,
    Recall,
    WifiTweaks,
    BatteryWarning,
    SystemRestore,
    WmiProcessTrace,
    DeliveryOptimization,
}

public sealed record CapabilityStatus(bool Available, string? Reason)
{
    public static readonly CapabilityStatus Yes = new(true, null);
    public static CapabilityStatus No(string reason) => new(false, reason);
}
