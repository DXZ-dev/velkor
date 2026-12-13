namespace Velkor.Core.Journal;

/// <summary>Estado anterior de un cambio, guardado antes de aplicarlo.</summary>
public sealed record ChangeState(string Json);

/// <summary>
/// Un cambio reversible al sistema. <see cref="Kind"/> + <see cref="Params"/> permiten
/// recrearlo tras un cierre inesperado para poder deshacerlo.
/// </summary>
public interface IChange
{
    string Kind { get; }
    string Params { get; }
    string Group { get; }
    string Description { get; }
    ChangeState Capture();
    void Apply();
    void Revert(ChangeState before);
}
