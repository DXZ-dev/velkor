namespace Velkor.Core.Journal;

public sealed record BackupResult(bool Created, string Method, string? Message);

public interface IBackupService
{
    Task<BackupResult> CreateAsync(string label, CancellationToken ct = default);
}
