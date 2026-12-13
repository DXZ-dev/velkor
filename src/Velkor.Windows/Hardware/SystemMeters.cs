using System.Diagnostics;
using Velkor.Core.Hardware;

namespace Velkor.Windows.Hardware;

/// <summary>CPU, RAM, GPU y disco. Lo que no exista en este Windows se devuelve como null.</summary>
public sealed class SystemMeters : ISystemMeters, IDisposable
{
    private long _idle, _kernel, _user;
    private PerformanceCounterCategory? _gpuCategory;
    private bool _gpuChecked;
    private readonly Dictionary<string, PerformanceCounter> _gpuCounters = new();

    public SystemMeters() => Native.GetSystemTimes(out _idle, out _kernel, out _user);

    public SystemSnapshot Read()
    {
        var m = Native.Memory();
        double total = m.TotalPhys / (1024.0 * 1024 * 1024);
        double used = (m.TotalPhys - m.AvailPhys) / (1024.0 * 1024 * 1024);
        string sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        double free = new DriveInfo(sysDrive).AvailableFreeSpace / (1024.0 * 1024 * 1024);
        return new SystemSnapshot(Math.Round(Cpu(), 0), Math.Round(used, 1), Math.Round(total, 1), Gpu(), null, Math.Round(free, 0));
    }

    private double Cpu()
    {
        if (!Native.GetSystemTimes(out long idle, out long kernel, out long user)) return 0;
        long di = idle - _idle, dk = kernel - _kernel, du = user - _user;
        _idle = idle; _kernel = kernel; _user = user;
        long total = dk + du; // kernel incluye idle
        return total <= 0 ? 0 : Math.Clamp(100.0 * (total - di) / total, 0, 100);
    }

    private double? Gpu()
    {
        try
        {
            if (!_gpuChecked)
            {
                _gpuChecked = true;
                if (PerformanceCounterCategory.Exists("GPU Engine")) _gpuCategory = new PerformanceCounterCategory("GPU Engine");
            }
            if (_gpuCategory is null) return null;
            double sum = 0;
            var names = _gpuCategory.GetInstanceNames().Where(n => n.EndsWith("engtype_3D", StringComparison.Ordinal)).ToHashSet();
            foreach (var gone in _gpuCounters.Keys.Where(k => !names.Contains(k)).ToList())
            {
                _gpuCounters[gone].Dispose();
                _gpuCounters.Remove(gone);
            }
            foreach (var inst in names)
            {
                // El primer NextValue de un contador siempre es 0: se guardan entre lecturas.
                if (!_gpuCounters.TryGetValue(inst, out var c))
                    _gpuCounters[inst] = c = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, readOnly: true);
                sum += c.NextValue();
            }
            return Math.Round(Math.Clamp(sum, 0, 100), 0);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _gpuCategory = null;
            return null;
        }
    }

    public void Dispose()
    {
        foreach (var c in _gpuCounters.Values) c.Dispose();
        _gpuCounters.Clear();
    }
}
