using System.Collections.Concurrent;
using Microsoft.Diagnostics.Tracing.Session;

namespace Velkor.Windows.Hardware;

/// <summary>
/// FPS del juego contando los “Present” que Windows registra por ETW (proveedores DXGI y D3D9, como PresentMon y
/// la Xbox Game Bar). No toca el juego ni su memoria. Juegos Vulkan/OpenGL no los registran: ahí no hay FPS.
/// </summary>
public sealed class EtwFpsCounter : IDisposable
{
    private static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    private readonly ConcurrentDictionary<int, int> _presents = new();
    private TraceEventSession? _session;
    private DateTime _lastRead = DateTime.UtcNow;

    public bool Start()
    {
        if (_session is not null) return true;
        try
        {
            var s = new TraceEventSession("VelkorFps") { StopOnDispose = true };
            s.EnableProvider(Dxgi);
            s.EnableProvider(D3D9);
            s.Source.Dynamic.All += e =>
            {
                // DXGI Present_Start = 42; D3D9 Present_Start = 1
                if ((e.ProviderGuid == Dxgi && (int)e.ID == 42) || (e.ProviderGuid == D3D9 && (int)e.ID == 1))
                    _presents.AddOrUpdate(e.ProcessID, 1, (_, n) => n + 1);
            };
            new Thread(() => { try { s.Source.Process(); } catch (Exception) { } }) { IsBackground = true, Name = "Velkor FPS" }.Start();
            _session = s;
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>FPS de ese proceso desde la última lectura (null si no presentó nada: Vulkan, OpenGL o en pausa).</summary>
    public int? Read(int pid)
    {
        var now = DateTime.UtcNow;
        double secs = Math.Max(0.25, (now - _lastRead).TotalSeconds);
        _lastRead = now;
        _presents.TryGetValue(pid, out int n);
        _presents.Clear();
        return n == 0 ? null : (int)Math.Round(n / secs);
    }

    public void Stop()
    {
        _session?.Dispose();
        _session = null;
        _presents.Clear();
    }

    public void Dispose() => Stop();
}
