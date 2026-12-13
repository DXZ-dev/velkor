using System.Text.RegularExpressions;
using Velkor.Core.GameMode;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

/// <summary>Cambia el plan de energía con powercfg y vuelve al anterior.</summary>
public sealed partial class PowerPlanChange(PowerLevel level) : IChange
{
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string HighGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string UltimateGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";

    public string Kind => "power";
    public string Params => level.ToString();
    public string Group => "Energía";
    public string Description => level == PowerLevel.Maximo ? "Plan Máximo rendimiento" : "Plan Alto rendimiento";

    public ChangeState Capture() => new(ActiveScheme() ?? BalancedGuid);

    public void Apply()
    {
        string guid = level == PowerLevel.Maximo ? EnsureScheme(UltimateGuid, "Ultimate", "Máximo") : EnsureScheme(HighGuid, "High performance", "Alto rendimiento");
        SetActive(guid);
    }

    public void Revert(ChangeState before) => SetActive(before.Json);

    public static string? ActiveScheme() => Guid().Match(Powercfg("/getactivescheme").Output) is { Success: true } m ? m.Value : null;

    public static void SetActive(string guid)
    {
        var r = Powercfg("/setactive", guid);
        if (r.ExitCode != 0) throw new InvalidOperationException("Windows no aceptó el plan de energía");
    }

    /// <summary>Busca el plan; si está oculto o no existe, lo crea duplicando el de Windows.</summary>
    private static string EnsureScheme(string baseGuid, params string[] names)
    {
        foreach (var line in Powercfg("/list").Output.Split('\n'))
        {
            if (Guid().Match(line) is not { Success: true } m) continue;
            if (m.Value.Equals(baseGuid, StringComparison.OrdinalIgnoreCase) ||
                names.Any(n => line.Contains(n, StringComparison.OrdinalIgnoreCase)))
                return m.Value;
        }
        var dup = Powercfg("/duplicatescheme", baseGuid);
        if (dup.ExitCode == 0 && Guid().Match(dup.Output) is { Success: true } created) return created.Value;
        throw new ChangeNotSupportedException("Este plan de energía no existe en tu Windows");
    }

    private static CommandRunner.Result Powercfg(params string[] args) =>
        CommandRunner.Run(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), args);

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex Guid();
}
