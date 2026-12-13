using System.Runtime.InteropServices;
using Microsoft.Win32;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

/// <summary>Le pide a Windows usar la gráfica dedicada para el juego (Configuración de gráficos).</summary>
public sealed partial class GpuPreferenceChange(string exePath) : IChange
{
    private const string Key = @"Software\Microsoft\DirectX\UserGpuPreferences";

    public string Kind => "gpu";
    public string Params => exePath;
    public string Group => "Modo Juego";
    public string Description => "Gráfica dedicada para el juego";

    public ChangeState Capture()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return new ChangeState(k?.GetValue(exePath) as string ?? "");
    }

    public void Apply()
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        k.SetValue(exePath, "GpuPreference=2;", RegistryValueKind.String);
    }

    public void Revert(ChangeState before)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (before.Json.Length == 0) k.DeleteValue(exePath, throwOnMissingValue: false);
        else k.SetValue(exePath, before.Json, RegistryValueKind.String);
    }

    /// <summary>Ruta del exe con el permiso mínimo (no lee la memoria ni los módulos del juego).</summary>
    public static unsafe string? ExePathOf(int pid)
    {
        nint h = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == 0) return null;
        try
        {
            char* buffer = stackalloc char[1024];
            int size = 1024;
            return QueryFullProcessImageName(h, 0, buffer, ref size) ? new string(buffer, 0, size) : null;
        }
        finally { CloseHandle(h); }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageName(nint process, uint flags, char* buffer, ref int size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint h);
}
