namespace Velkor.Core.Journal;

/// <summary>Dónde se guarda la hora del último punto de restauración de Velkor.</summary>
public interface IBackupStamp
{
    DateTimeOffset? Last { get; set; }
}

/// <summary>
/// Un punto de restauración como mucho cada 24 h: crearlo tarda y hace trabajar el disco justo cuando
/// el juego carga, y llenaría el espacio de copias. El registro de cambios de Velkor sigue deshaciendo cada sesión.
/// </summary>
public sealed class ThrottledBackup(IBackupService inner, IBackupStamp stamp, TimeProvider time) : IBackupService
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromHours(24);

    public async Task<BackupResult> CreateAsync(string label, CancellationToken ct = default)
    {
        var now = time.GetUtcNow();
        if (stamp.Last is { } last && now - last < MinInterval)
            return new BackupResult(true, "Copia de hoy",
                "Ya hay una copia de seguridad de hoy; cada cambio queda además anotado para deshacerlo");
        var r = await inner.CreateAsync(label, ct).ConfigureAwait(false);
        if (r.Created) stamp.Last = now;
        return r;
    }
}
