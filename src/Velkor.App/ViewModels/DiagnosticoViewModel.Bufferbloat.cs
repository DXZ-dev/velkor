using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.App.Controls;
using Velkor.Core.Network;
using Velkor.Windows.Network;

namespace Velkor.App.ViewModels;

/// <summary>Prueba de bufferbloat: ¿sube el ping o se pierden paquetes cuando la conexión se llena?</summary>
public sealed partial class DiagnosticoViewModel
{
    [ObservableProperty] public partial bool BloatBusy { get; set; }
    [ObservableProperty] public partial bool HasBloat { get; set; }
    [ObservableProperty] public partial string BloatStage { get; set; } = "";
    [ObservableProperty] public partial double BloatProgress { get; set; }
    [ObservableProperty] public partial string BloatLive { get; set; } = "";
    [ObservableProperty] public partial string BloatGrade { get; set; } = "";
    [ObservableProperty] public partial ChipTone BloatTone { get; set; }
    [ObservableProperty] public partial string BloatVerdict { get; set; } = "";
    [ObservableProperty] public partial string BloatIdle { get; set; } = "—";
    [ObservableProperty] public partial string BloatDown { get; set; } = "—";
    [ObservableProperty] public partial string BloatUp { get; set; } = "—";
    [ObservableProperty] public partial string BloatDownDetail { get; set; } = "";
    [ObservableProperty] public partial string BloatUpDetail { get; set; } = "";
    [ObservableProperty] public partial string BloatAdvice { get; set; } = "";
    [ObservableProperty] public partial bool BloatNeedsFix { get; set; }

    [RelayCommand]
    private async Task RunBloatAsync()
    {
        if (_main.Services.Running.Current is not null &&
            MessageBox.Show("Tienes un juego abierto. La prueba llena tu conexión unos 25 segundos y te daría lag. ¿Hacerla igualmente?",
                "Prueba de bufferbloat", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        BloatBusy = true;
        HasBloat = false;
        BloatAdvice = "";
        try
        {
            var progress = new Progress<BloatProgress>(p =>
            {
                double baseFraction = p.Stage switch { Windows.Network.BloatStage.Idle => 0, Windows.Network.BloatStage.Download => 0.2, Windows.Network.BloatStage.Upload => 0.6, _ => 1 };
                double span = p.Stage == Windows.Network.BloatStage.Idle ? 0.2 : 0.4;
                BloatProgress = 100 * (p.Stage == Windows.Network.BloatStage.Done ? 1 : baseFraction + span * p.Fraction);
                BloatStage = p.Stage switch
                {
                    Windows.Network.BloatStage.Idle => "1/3 · Midiendo el ping en reposo…",
                    Windows.Network.BloatStage.Download => "2/3 · Llenando la descarga…",
                    Windows.Network.BloatStage.Upload => "3/3 · Llenando la subida…",
                    _ => "Listo",
                };
                BloatLive = (p.LastPingMs is { } ms ? $"{ms} ms" : "sin respuesta") + (p.Mbps is { } m ? $" · {m:0.#} Mbps" : "");
            });
            var r = await Task.Run(() => new BufferbloatTest().RunAsync(progress, CancellationToken.None));
            Show(r);
        }
        catch (Exception e)
        {
            BloatVerdict = e is InvalidOperationException ? e.Message : "La prueba falló: " + e.Message;
            BloatGrade = "—";
            BloatTone = ChipTone.Neutral;
            HasBloat = true;
        }
        finally { BloatBusy = false; }
    }

    private void Show(BufferbloatResult r)
    {
        HasBloat = true;
        BloatNeedsFix = r.NeedsFix;
        BloatGrade = r.Grade;
        BloatTone = r.Grade switch { "A+" or "A" => ChipTone.Good, "B" or "C" => ChipTone.Warn, "—" => ChipTone.Neutral, _ => ChipTone.Bad };
        BloatIdle = r.IdleMs is { } i ? $"{i} ms" : "—";
        BloatDown = r.DownMs is { } d ? $"{d} ms" : "—";
        BloatUp = r.UpMs is { } u ? $"{u} ms" : "—";
        BloatDownDetail = Detail(r.DownAddedMs, r.DownLossPercent, r.DownMbps);
        BloatUpDetail = Detail(r.UpAddedMs, r.UpLossPercent, r.UpMbps);

        double loss = Math.Max(r.DownLossPercent, r.UpLossPercent);
        int added = Math.Max(r.DownAddedMs ?? 0, r.UpAddedMs ?? 0);
        BloatVerdict = r.Grade == "—" ? "No hubo respuesta a los pings: no se puede calificar."
            : !r.NeedsFix ? "Tu conexión aguanta bien cuando está llena. No hace falta tocar el router."
            : added >= 30 && loss >= 3 ? $"Cuando alguien usa internet en casa, tu ping sube {added} ms y se pierden paquetes ({loss:0.#} %)."
            : added >= 30 ? $"Cuando alguien usa internet en casa, tu ping sube {added} ms: eso es el lag que notas."
            : $"Con la conexión llena el ping casi no sube, pero se pierde el {loss:0.#} % de los pings. Si notas tirones cuando alguien descarga algo en casa, es esto.";
        BloatAdvice = !r.NeedsFix ? "" : Advice(r);
    }

    private static string Detail(int? added, double loss, double? mbps) =>
        (added is { } a ? $"+{a} ms" : "—") + $" · {loss:0.#} % perdidos" + (mbps is { } m ? $" · {m:0.#} Mbps" : "");

    private static string Advice(BufferbloatResult r)
    {
        string router = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(System.Net.IPAddress.Any))?.ToString() ?? "192.168.1.1";
        string limits = r.SuggestedDownMbps is { } d && r.SuggestedUpMbps is { } u
            ? $"descarga {d} Mbps y subida {u} Mbps (el 90 % de lo que midió Velkor)"
            : "un poco por debajo de tu velocidad real";
        return $"""
            Cómo arreglarlo (lo hace tu router, no la PC):
            1. Abre http://{router} en el navegador y entra con la clave del router (suele venir en una etiqueta debajo).
            2. Busca “QoS”, “SQM”, “Smart Queue”, “Control de ancho de banda” o “Bandwidth Control”.
            3. Actívalo y pon {limits}.
            4. Guarda y repite esta prueba: la nota debería subir.
            Si tu router no tiene esa opción: el Modo Juego ya pausa las descargas de tu PC mientras juegas; para las demás personas de la casa, pide a tu proveedor un router con QoS.
            """;
    }
}
