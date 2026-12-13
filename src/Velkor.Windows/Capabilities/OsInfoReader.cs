using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;
using Velkor.Core.Capabilities;

namespace Velkor.Windows.Capabilities;

/// <summary>
/// Detecta cada pieza de Windows en vez de suponerla: sirve también en Windows modificados
/// (Tiny11, AtlasOS, ReviOS, Ghost Spectre…) donde faltan componentes.
/// </summary>
public sealed class OsInfoReader : IOsInfoReader
{
    private const string NtKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    public OsInfo Read()
    {
        using var nt = Registry.LocalMachine.OpenSubKey(NtKey);
        int build = int.TryParse(nt?.GetValue("CurrentBuildNumber") as string, out var b) ? b : Environment.OSVersion.Version.Build;
        string edition = nt?.GetValue("EditionID") as string ?? "Unknown";

        bool hasRestore = WmiClassExists(@"root\default", "SystemRestore");
        bool hasTrace = WmiClassExists(@"root\cimv2", "Win32_ProcessStartTrace");
        bool hasDoSvc = ServiceExists("DoSvc");

        return new OsInfo(
            build,
            edition,
            RuntimeInformation.OSArchitecture,
            HasWifi(),
            HasBattery(),
            IsAdmin(),
            hasRestore,
            hasTrace,
            hasDoSvc,
            IsModified(nt, hasRestore, hasDoSvc));
    }

    private static bool HasWifi()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
        }
        catch (NetworkInformationException) { return false; }
    }

    private static bool HasBattery()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT DeviceID FROM Win32_Battery");
            using var r = s.Get();
            return r.Count > 0;
        }
        catch (ManagementException) { return false; }
        catch (COMException) { return false; }
    }

    private static bool IsAdmin()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    internal static bool WmiClassExists(string ns, string className)
    {
        try
        {
            using var c = new ManagementClass(ns, className, null);
            c.Get();
            return true;
        }
        catch (ManagementException) { return false; }
        catch (COMException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    internal static bool ServiceExists(string name)
    {
        try
        {
            return ServiceController.GetServices()
                .Any(s => string.Equals(s.ServiceName, name, StringComparison.OrdinalIgnoreCase));
        }
        catch (InvalidOperationException) { return false; }
    }

    private static bool IsModified(RegistryKey? nt, bool hasRestore, bool hasDoSvc)
    {
        string[] markerKeys = [@"SOFTWARE\AtlasOS", @"SOFTWARE\Revision", @"SOFTWARE\ReviOS"];
        if (markerKeys.Any(k => Registry.LocalMachine.OpenSubKey(k) is { } key && Dispose(key)))
            return true;

        string owner = $"{nt?.GetValue("RegisteredOrganization")} {nt?.GetValue("RegisteredOwner")} {nt?.GetValue("ProductName")}";
        string[] names = ["tiny11", "tiny10", "ghost spectre", "ghostspectre", "atlas", "revi", "xlite", "superlite"];
        if (names.Any(n => owner.Contains(n, StringComparison.OrdinalIgnoreCase)))
            return true;

        // Un Windows normal siempre tiene Restaurar sistema y Optimización de entrega.
        return !hasRestore && !hasDoSvc;
    }

    private static bool Dispose(RegistryKey k) { k.Dispose(); return true; }
}
