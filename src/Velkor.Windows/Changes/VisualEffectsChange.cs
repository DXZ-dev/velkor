using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

/// <summary>Máximo rendimiento: quita animaciones y transparencias mientras juegas.</summary>
public sealed partial class VisualEffectsChange : IChange
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const uint SpiGetAnimation = 0x0048, SpiSetAnimation = 0x0049;
    private const uint SpiGetClientAreaAnimation = 0x1042, SpiSetClientAreaAnimation = 0x1043;
    private const uint SpifUpdateIniFile = 0x01, SpifSendChange = 0x02;

    private sealed record State(bool WindowAnimation, bool ClientAnimation, int? Transparency);

    public string Kind => "visual";
    public string Params => "";
    public string Group => "Energía";
    public string Description => "Sin animaciones ni transparencias";

    public ChangeState Capture()
    {
        var info = new AnimationInfo { Size = (uint)Marshal.SizeOf<AnimationInfo>() };
        SystemParametersInfo(SpiGetAnimation, info.Size, ref info, 0);
        int client = 1;
        SystemParametersInfoBool(SpiGetClientAreaAnimation, 0, ref client, 0);
        using var k = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        int? transp = k?.GetValue("EnableTransparency") as int?;
        return new ChangeState(JsonSerializer.Serialize(new State(info.MinAnimate != 0, client != 0, transp)));
    }

    public void Apply() => Set(new State(false, false, 0));

    public void Revert(ChangeState before) =>
        Set(JsonSerializer.Deserialize<State>(before.Json) ?? new State(true, true, 1));

    private static void Set(State s)
    {
        var info = new AnimationInfo { Size = (uint)Marshal.SizeOf<AnimationInfo>(), MinAnimate = s.WindowAnimation ? 1 : 0 };
        SystemParametersInfo(SpiSetAnimation, info.Size, ref info, SpifUpdateIniFile | SpifSendChange);
        nint client = s.ClientAnimation ? 1 : 0;
        SystemParametersInfoPtr(SpiSetClientAreaAnimation, 0, client, SpifUpdateIniFile | SpifSendChange);
        using (var k = Registry.CurrentUser.CreateSubKey(PersonalizeKey))
        {
            if (s.Transparency is { } t) k.SetValue("EnableTransparency", t, RegistryValueKind.DWord);
            else k.DeleteValue("EnableTransparency", throwOnMissingValue: false);
        }
        SendMessageTimeout(0xffff, 0x001A, 0, "ImmersiveColorSet", 0x0002, 1000, out _);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AnimationInfo { public uint Size; public int MinAnimate; }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint param, ref AnimationInfo info, uint winIni);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoBool(uint action, uint param, ref int value, uint winIni);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoPtr(uint action, uint param, nint value, uint winIni);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint SendMessageTimeout(nint hWnd, uint msg, nint wParam, string lParam, uint flags, uint timeout, out nint result);
}
