namespace Velkor.Core.Journal;

public interface IJournalStore
{
    /// <summary>Guarda o actualiza el registro (por Id).</summary>
    void Save(ChangeRecord record);
    IReadOnlyList<ChangeRecord> LoadAll();
}
