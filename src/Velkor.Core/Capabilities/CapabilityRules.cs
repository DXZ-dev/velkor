namespace Velkor.Core.Capabilities;

public static class CapabilityRules
{
    /// <summary>Windows 10 1607 (compilación 14393) es el mínimo.</summary>
    public const int MinimumBuild = 14393;

    public static bool IsSupportedOs(OsInfo os) => os.Build >= MinimumBuild;

    public static CapabilityStatus Check(Capability capability, OsInfo os) => capability switch
    {
        Capability.Recall => os.Build >= 26100
            ? CapabilityStatus.Yes
            : CapabilityStatus.No("Solo en Windows 11 24H2 o posterior"),
        Capability.WifiTweaks => os.HasWifi
            ? CapabilityStatus.Yes
            : CapabilityStatus.No("Tu PC no tiene Wi-Fi"),
        Capability.BatteryWarning => os.HasBattery
            ? CapabilityStatus.Yes
            : CapabilityStatus.No("Tu PC no tiene batería"),
        Capability.QosPerAppPolicy => os.IsHome
            ? CapabilityStatus.No("No disponible en Windows Home")
            : CapabilityStatus.Yes,
        Capability.SystemRestore => os.HasSystemRestore
            ? CapabilityStatus.Yes
            : CapabilityStatus.No("Restaurar sistema no está en tu Windows"),
        Capability.WmiProcessTrace => os.HasWmiProcessTrace
            ? CapabilityStatus.Yes
            : CapabilityStatus.No("Tu Windows no avisa al abrir programas; se revisa cada 3 segundos"),
        Capability.DeliveryOptimization => os.HasDeliveryOptimization
            ? CapabilityStatus.Yes
            : CapabilityStatus.No("Optimización de entrega no está en tu Windows"),
        // El plan Máximo rendimiento existe oculto desde 1803 (17134); antes no.
        Capability.UltimatePowerPlan => os.Build >= 17134
            ? CapabilityStatus.Yes
            : CapabilityStatus.No("Requiere Windows 10 1803 o posterior"),
        _ => CapabilityStatus.No("Desconocido"),
    };
}
