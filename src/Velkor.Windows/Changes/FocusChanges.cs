using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

/// <summary>Mientras juegas: navegadores, OneDrive, launchers… bajan a prioridad baja. Discord no se toca. Al salir vuelven.</summary>
public sealed class BackgroundPriorityChange : IChange
{
    public static readonly string[] Targets =
        ["chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "Spotify", "OneDrive", "steamwebhelper", "EpicWebHelper", "ms-teams", "Teams", "msedgewebview2"];

    private sealed record Saved(int Pid, long Start, ProcessPriorityClass Priority);

    public string Kind => "bgpriority";
    public string Params => "";
    public string Group => "Rendimiento";
    public string Description => "Los demás programas con prioridad baja";

    public ChangeState Capture()
    {
        var list = new List<Saved>();
        foreach (var name in Targets)
            foreach (var p in Process.GetProcessesByName(name))
                using (p)
                {
                    try { list.Add(new Saved(p.Id, p.StartTime.Ticks, p.PriorityClass)); }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                }
        return new ChangeState(JsonSerializer.Serialize(list));
    }

    public void Apply()
    {
        foreach (var s in JsonSerializer.Deserialize<List<Saved>>(Capture().Json) ?? [])
            Set(s, ProcessPriorityClass.BelowNormal);
    }

    public void Revert(ChangeState before)
    {
        foreach (var s in JsonSerializer.Deserialize<List<Saved>>(before.Json) ?? []) Set(s, s.Priority);
    }

    /// <summary>Solo si sigue siendo el mismo proceso (mismo pid y misma hora de inicio).</summary>
    private static void Set(Saved s, ProcessPriorityClass prio)
    {
        try
        {
            using var p = Process.GetProcessById(s.Pid);
            if (p.StartTime.Ticks == s.Start && p.PriorityClass != ProcessPriorityClass.Idle) p.PriorityClass = prio;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}

/// <summary>PC con poca RAM: vacía la memoria en espera al abrir el juego (lo mismo que hace RAMMap de Microsoft). No hay nada que deshacer.</summary>
public sealed partial class StandbyPurgeChange : IChange
{
    public string Kind => "standby";
    public string Params => "";
    public string Group => "Rendimiento";
    public string Description => "Memoria en espera liberada";

    public ChangeState Capture() => new("");
    public void Revert(ChangeState before) { }

    public void Apply()
    {
        if (!EnablePrivilege("SeProfileSingleProcessPrivilege")) throw new ChangeNotSupportedException("Hace falta abrir Velkor como administrador");
        int cmd = 4; // MemoryPurgeStandbyList
        int status = NtSetSystemInformation(80, ref cmd, sizeof(int)); // SystemMemoryListInformation
        if (status != 0) throw new ChangeNotSupportedException($"Windows no dejó liberar la memoria (0x{status:X})");
    }

    private static bool EnablePrivilege(string name)
    {
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x20 | 0x8, out var token)) return false;
        try
        {
            if (!LookupPrivilegeValue(null, name, out long luid)) return false;
            var tp = new TokenPrivileges { Count = 1, Luid = luid, Attributes = 2 };
            return AdjustTokenPrivileges(token, false, ref tp, 0, 0, 0) && Marshal.GetLastWin32Error() == 0;
        }
        finally { CloseHandle(token); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivileges { public int Count; public long Luid; public int Attributes; }

    [LibraryImport("ntdll.dll")] private static partial int NtSetSystemInformation(int infoClass, ref int info, int length);
    [LibraryImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, int access, out nint token);
    [LibraryImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LookupPrivilegeValue(string? system, string name, out long luid);
    [LibraryImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustTokenPrivileges(nint token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref TokenPrivileges state, int len, nint prev, nint retLen);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint h);
}
