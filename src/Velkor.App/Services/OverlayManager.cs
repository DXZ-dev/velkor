using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Velkor.App.Views;
using Velkor.Core.Network;
using Velkor.Windows.Hardware;

namespace Velkor.App.Services;

/// <summary>
/// Muestra el indicador de ping, pérdida y FPS solo mientras juegas (si está encendido en Ajustes) y avisa de picos de lag.
/// Ctrl+Shift+L lo oculta o lo vuelve a mostrar.
/// </summary>
public sealed partial class OverlayManager : IDisposable
{
    private const int HotkeyId = 0x5EC0;
    private readonly AppServices _svc;
    private readonly Action<string, string> _notify;
    private readonly EtwFpsCounter _fps = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private OverlayWindow? _window;
    private HwndSource? _hotkeySource;
    private PingStats _last = PingStats.Empty;
    private int _lastSpikes;
    private DateTime _lastNotice = DateTime.MinValue;
    private bool _hiddenByUser;

    public OverlayManager(AppServices svc, Action<string, string> notify)
    {
        _svc = svc; _notify = notify;
        svc.StateChanged += () => Application.Current?.Dispatcher.BeginInvoke(Refresh);
        svc.PingUpdated += s => Application.Current?.Dispatcher.BeginInvoke(() => OnPing(s));
        _timer.Tick += (_, _) => Tick();
    }

    private bool ShouldShow => _svc.Settings.GameMode.Overlay && _svc.Running.Current is not null && !_hiddenByUser;

    /// <summary>Ctrl+Shift+L solo se reserva mientras juegas con el indicador encendido (si no, Excel, VS Code… lo usan).</summary>
    private bool WantsHotkey => _svc.Settings.GameMode.Overlay && _svc.Running.Current is not null;

    public void Refresh()
    {
        if (WantsHotkey) RegisterHotkey(); else UnregisterHotkey();
        if (ShouldShow)
        {
            _window ??= new OverlayWindow();
            if (!_window.IsVisible) { _window.Show(); _fps.Start(); _timer.Start(); }
            _window.Place(_svc.Settings.P.OverlayPosition);
            Tick();
        }
        else if (_window is { IsVisible: true })
        {
            _window.Hide(); _timer.Stop(); _fps.Stop();
        }
        if (_svc.Running.Current is null) _hiddenByUser = false;
    }

    private void Tick()
    {
        if (_window is null || _svc.Running.Current is not { } g) return;
        // Ping: el último de verdad (si se perdió, “—”); pérdida solo con datos.
        _window.Update(_last.HasData ? _last.CurrentMs : null, _last.HasData ? _last.LossPercent : null, _fps.Read(g.Pid));
    }

    private void OnPing(PingStats s)
    {
        _last = s;
        if (_svc.Running.Current is not { } g || !_svc.Settings.P.NotifySpikes) { _lastSpikes = s.Spikes; return; }
        if (s.Spikes > _lastSpikes && DateTime.UtcNow - _lastNotice > TimeSpan.FromMinutes(2))
        {
            _lastNotice = DateTime.UtcNow;
            _notify("Pico de lag", $"{g.Game.Name}: el ping subió a {s.CurrentMs} ms (normal {s.MedianMs} ms). Velkor sigue midiendo.");
        }
        _lastSpikes = s.Spikes;
    }

    private bool _hotkeyOn;

    private void UnregisterHotkey()
    {
        if (!_hotkeyOn || _hotkeySource is null) return;
        UnregisterHotKey(_hotkeySource.Handle, HotkeyId);
        _hotkeyOn = false;
    }

    private void RegisterHotkey()
    {
        if (_hotkeyOn) return;
        if (_hotkeySource is not null) { _hotkeyOn = RegisterHotKey(_hotkeySource.Handle, HotkeyId, 0x0002 | 0x0004 | 0x4000, 0x4C); return; }
        var p = new HwndSourceParameters("VelkorHotkey") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) }; // HWND_MESSAGE
        _hotkeySource = new HwndSource(p);
        _hotkeySource.AddHook((nint hwnd, int msg, nint w, nint l, ref bool handled) =>
        {
            if (msg == 0x0312 && w == HotkeyId) { _hiddenByUser = !_hiddenByUser; Refresh(); handled = true; }
            return 0;
        });
        _hotkeyOn = RegisterHotKey(_hotkeySource.Handle, HotkeyId, 0x0002 | 0x0004 | 0x4000, 0x4C); // Ctrl+Shift+L, sin repetir
    }

    public void Dispose()
    {
        UnregisterHotkey();
        _hotkeySource?.Dispose();
        _timer.Stop();
        _fps.Dispose();
        _window?.Close();
    }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool RegisterHotKey(nint h, int id, uint mods, uint vk);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool UnregisterHotKey(nint h, int id);
}
