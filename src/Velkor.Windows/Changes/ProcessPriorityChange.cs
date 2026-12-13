using System.ComponentModel;
using System.Diagnostics;
using Velkor.Core.Journal;

namespace Velkor.Windows.Changes;

/// <summary>Prioridad Alta para el juego (nunca Tiempo real). Solo pide permiso de cambiar la prioridad.</summary>
public sealed class ProcessPriorityChange(int pid) : IChange
{
    public string Kind => "priority";
    public string Params => pid.ToString();
    public string Group => "Modo Juego";
    public string Description => "Prioridad alta para el juego";

    public ChangeState Capture()
    {
        try { using var p = Process.GetProcessById(pid); return new ChangeState(p.PriorityClass.ToString()); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return new ChangeState(nameof(ProcessPriorityClass.Normal)); }
        catch (Win32Exception) { return new ChangeState(nameof(ProcessPriorityClass.Normal)); }
    }

    public void Apply() => Set(ProcessPriorityClass.High);

    public void Revert(ChangeState before)
    {
        if (!Enum.TryParse<ProcessPriorityClass>(before.Json, out var prio)) prio = ProcessPriorityClass.Normal;
        try { Set(prio); }
        catch (ChangeNotSupportedException) { } // el juego ya se cerró: no hay nada que deshacer
    }

    private void Set(ProcessPriorityClass prio)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            p.PriorityClass = prio;
        }
        catch (ArgumentException) { throw new ChangeNotSupportedException("El juego ya no está abierto"); }
        catch (Win32Exception) { throw new ChangeNotSupportedException("El anticheat del juego no permite cambiar su prioridad"); }
        catch (InvalidOperationException) { throw new ChangeNotSupportedException("El juego ya no está abierto"); }
    }
}
