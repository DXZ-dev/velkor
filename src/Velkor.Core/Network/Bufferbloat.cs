namespace Velkor.Core.Network;

/// <summary>Pings tomados mientras la conexión estaba llena (bajando o subiendo) y la velocidad medida en ese rato.</summary>
public sealed record LoadedPhase(IReadOnlyList<int?> Pings, double? Mbps);

public sealed record BufferbloatResult(
    int? IdleMs, int? DownMs, int? UpMs, int? DownAddedMs, int? UpAddedMs,
    double DownLossPercent, double UpLossPercent, double? DownMbps, double? UpMbps,
    string Grade, bool NeedsFix, int? SuggestedDownMbps, int? SuggestedUpMbps);

/// <summary>
/// Bufferbloat: cuánto sube el ping cuando la conexión se llena (alguien descarga, sube un video, una actualización…).
/// Se compara la mediana en reposo con la mediana con carga; un pico suelto no decide. Nota como las pruebas conocidas:
/// A+ menos de 5 ms añadidos, A &lt;30, B &lt;60, C &lt;200, D &lt;400, F el resto.
/// </summary>
public static class Bufferbloat
{
    /// <summary>Límite recomendado para el QoS/SQM del router: el 90 % de lo medido.</summary>
    public const double LimitFactor = 0.9;
    public const double LossProblemPercent = 2;

    public static string Grade(int addedMs) => addedMs switch
    {
        < 5 => "A+",
        < 30 => "A",
        < 60 => "B",
        < 200 => "C",
        < 400 => "D",
        _ => "F",
    };

    public static BufferbloatResult Analyze(IReadOnlyList<int?> idle, LoadedPhase download, LoadedPhase upload)
    {
        int? idleMs = Median(idle), downMs = Median(download.Pings), upMs = Median(upload.Pings);
        int? downAdded = idleMs is { } i && downMs is { } d ? Math.Max(0, d - i) : null;
        int? upAdded = idleMs is { } i2 && upMs is { } u ? Math.Max(0, u - i2) : null;
        double downLoss = Loss(download.Pings), upLoss = Loss(upload.Pings);

        int? worst = downAdded is null && upAdded is null ? null : Math.Max(downAdded ?? 0, upAdded ?? 0);
        // Algunos proveedores no retrasan: tiran paquetes cuando la línea se llena. Para jugar es igual de malo.
        string grade = worst is { } w ? Worse(Grade(w), LossGrade(Math.Max(downLoss, upLoss))) : "—";
        bool needsFix = worst is { } w2 && (w2 >= 30 || downLoss >= LossProblemPercent || upLoss >= LossProblemPercent);

        return new BufferbloatResult(idleMs, downMs, upMs, downAdded, upAdded, downLoss, upLoss, download.Mbps, upload.Mbps,
            grade, needsFix,
            download.Mbps is { } dm ? (int)Math.Floor(dm * LimitFactor) : null,
            upload.Mbps is { } um ? (int)Math.Floor(um * LimitFactor) : null);
    }

    private static readonly string[] Order = ["A+", "A", "B", "C", "D", "F"];

    public static string LossGrade(double lossPercent) => lossPercent switch
    {
        < 3 => "A+",
        < 5 => "B",
        < 10 => "C",
        < 20 => "D",
        _ => "F",
    };

    private static string Worse(string a, string b) => Array.IndexOf(Order, a) >= Array.IndexOf(Order, b) ? a : b;

    private static int? Median(IReadOnlyList<int?> s)
    {
        var ok = s.Where(x => x is not null).Select(x => x!.Value).Order().ToList();
        return ok.Count == 0 ? null : ok[ok.Count / 2];
    }

    private static double Loss(IReadOnlyList<int?> s) => s.Count == 0 ? 0 : Math.Round(100.0 * s.Count(x => x is null) / s.Count, 1);
}
