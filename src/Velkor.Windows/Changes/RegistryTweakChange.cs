using System.Text.Json;
using Microsoft.Win32;
using Velkor.Core.Journal;
using Velkor.Core.Tweaks;
using Velkor.Windows.Dns;

namespace Velkor.Windows.Changes;

/// <summary>Pone un ajuste de la lista cerrada <see cref="RegistryTweaks"/> y guarda cada valor anterior para devolverlo.</summary>
public sealed class RegistryTweakChange(string id) : IChange
{
    private sealed record Old(string Hive, string Path, string Name, RegKind Kind, string? Data);

    private RegistryTweak Tweak => RegistryTweaks.ById(id) ?? throw new ChangeNotSupportedException($"Ajuste desconocido: {id}");

    public string Kind => "reg";
    public string Params => id;
    public string Group => "Registro";
    public string Description => Tweak.Title;

    public ChangeState Capture()
    {
        if (Tweak.MinBuild > Environment.OSVersion.Version.Build)
            throw new ChangeNotSupportedException("Tu versión de Windows no lo trae");
        var old = Expand().Select(v => new Old(v.Hive, v.Path, v.Name, v.Kind, Read(v))).ToList();
        if (old.Count == 0) throw new ChangeNotSupportedException("No hay un adaptador de red activo");
        return new ChangeState(JsonSerializer.Serialize(old));
    }

    public void Apply()
    {
        foreach (var v in Expand()) Write(v.Hive, v.Path, v.Name, v.Kind, v.Data);
    }

    public void Revert(ChangeState before)
    {
        foreach (var o in JsonSerializer.Deserialize<List<Old>>(before.Json) ?? [])
            Write(o.Hive, o.Path, o.Name, o.Kind, o.Data);
    }

    /// <summary>¿Está puesto ahora mismo? (todos los valores coinciden)</summary>
    public static bool IsSet(string id) =>
        RegistryTweaks.ById(id) is { } t && new RegistryTweakChange(id).Expand().All(v => Read(v) == v.Data);

    private IEnumerable<RegValue> Expand()
    {
        var ifaces = Tweak.Values.Any(v => v.Path.Contains("{iface}")) ? DnsService.ActiveAdapters().Select(a => a.Id).ToList() : [];
        foreach (var v in Tweak.Values)
        {
            if (!v.Path.Contains("{iface}")) { yield return v; continue; }
            foreach (var i in ifaces) yield return v with { Path = v.Path.Replace("{iface}", i) };
        }
    }

    private static RegistryKey Root(string hive) => hive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;

    private static string? Read(RegValue v)
    {
        using var k = Root(v.Hive).OpenSubKey(v.Path);
        return k?.GetValue(v.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) switch
        {
            int i => unchecked((uint)i).ToString(),
            string s => s,
            null => null,
            var o => o.ToString(),
        };
    }

    private static void Write(string hive, string path, string name, RegKind kind, string? data)
    {
        if (data is null)
        {
            using var k = Root(hive).OpenSubKey(path, writable: true);
            k?.DeleteValue(name, throwOnMissingValue: false);
            return;
        }
        using var w = Root(hive).CreateSubKey(path, writable: true);
        if (kind == RegKind.DWord) w.SetValue(name, unchecked((int)uint.Parse(data)), RegistryValueKind.DWord);
        else w.SetValue(name, data, RegistryValueKind.String);
    }
}
