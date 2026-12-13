using System.Management;
using System.Runtime.InteropServices;
using Velkor.Core.Hardware;

namespace Velkor.Windows.Hardware;

public sealed class WmiHardwareReader : IHardwareReader
{
    private static readonly string[] IntegratedHints =
        ["Intel(R) UHD", "Intel(R) HD", "Intel(R) Iris", "Intel(R) Arc(TM) Graphics", "Radeon(TM) Graphics",
         "Radeon(TM) Vega", "Microsoft Basic Display", "Qualcomm", "Adreno"];

    public HardwareInfo Read()
    {
        string cpu = Query("SELECT Name FROM Win32_Processor", "Name").FirstOrDefault()?.ToString()?.Trim() ?? "Procesador";
        int threads = Environment.ProcessorCount;
        double ram = Native.TotalRamGb();

        var gpus = QueryRows("SELECT Name, AdapterRAM FROM Win32_VideoController")
            .Select(r => (Name: r["Name"]?.ToString() ?? "", Ram: Convert.ToDouble(r["AdapterRAM"] ?? 0d) / (1024 * 1024 * 1024)))
            .ToList();
        var dedicated = gpus.FirstOrDefault(g => IsDedicated(g.Name, g.Ram));
        var main = dedicated.Name is { Length: > 0 } ? dedicated : gpus.FirstOrDefault();

        bool ssd = QueryRows(@"SELECT MediaType FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage")
            .Any(r => Convert.ToInt32(r["MediaType"] ?? 0) == 4);

        return new HardwareInfo(cpu, threads, ram, main.Name ?? "Gráficos", dedicated.Name is { Length: > 0 }, ssd);
    }

    public static bool IsDedicated(string name, double ramGb)
    {
        if (IntegratedHints.Any(h => name.Contains(h, StringComparison.OrdinalIgnoreCase))) return false;
        // AdapterRAM es de 32 bits y se queda en 4 GB; basta con ≥ 2 GB o una marca dedicada conocida.
        return ramGb >= 2 || name.Contains("GeForce", StringComparison.OrdinalIgnoreCase)
            || name.Contains("RTX", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Arc(TM) A", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<object?> Query(string wql, string prop) => QueryRows(wql).Select(r => r[prop]);

    private static List<ManagementBaseObject> QueryRows(string wql, string scope = @"root\cimv2")
    {
        try
        {
            using var s = new ManagementObjectSearcher(scope, wql);
            return s.Get().Cast<ManagementBaseObject>().ToList();
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
