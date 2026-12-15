using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Velkor.App.Services;

namespace Velkor.App.ViewModels;

public sealed record GuidePage(string Glyph, string Title, string Text, string[] Points);

/// <summary>Guía de bienvenida: 5 pasos cortos que explican qué hace Velkor y cómo usarlo. Se puede volver a ver en Ajustes.</summary>
public sealed partial class GuideViewModel : ObservableObject
{
    private readonly AppServices _services;

    public static readonly GuidePage[] Pages =
    [
        new("", "Bienvenido a Velkor",
            "Velkor prepara Windows para jugar online: menos picos de lag, la DNS más rápida y sin anuncios. Tiene tres promesas:",
            ["Nunca toca la memoria ni los archivos de tus juegos: cero riesgo de baneo.",
             "Todo lo que cambia se puede deshacer, y se deshace solo al cerrar el juego.",
             "Nunca inventa números: cada cifra es una medición real."]),
        new("", "El Modo Juego se activa solo",
            "Abre cualquier juego (Steam, Epic, Battle.net, EA…) y Velkor lo detecta. Mientras juegas:",
            ["Da prioridad al juego y a su tráfico de red.",
             "Pausa descargas de Steam, Epic, OneDrive y Windows Update.",
             "Sube la energía de la PC. Al cerrar el juego, todo vuelve como estaba.",
             "Pulsa Ctrl+Shift+L en el juego para ver el ping, la pérdida y los FPS."]),
        new("", "Tu conexión, en vivo",
            "En Inicio ves el ping al servidor de tu juego, los picos y la pérdida de los últimos 60 segundos.",
            ["Si el número no coincide con el del juego, elige la misma región que usas en el juego.",
             "¿Lag raro? Diagnóstico revisa en 30 s tu PC, el router y tu proveedor y te dice dónde está el problema.",
             "Ojo: ningún programa baja el ping hasta el servidor; Velkor quita los picos que causa tu PC o tu red."]),
        new("", "DNS rápida y sin anuncios",
            "Dos secciones que se encienden con un clic:",
            ["DNS: mide qué DNS responde más rápido desde tu casa y la pone. En automático cambia sola, nunca jugando.",
             "Bloqueador: quita anuncios y rastreadores en toda la PC mientras Velkor está abierto. Elige listas o bloquea lo que quieras.",
             "Si una página falla, en Bloqueador pulsa Permitir o Pausar 5 min."]),
        new("", "Siempre puedes volver atrás",
            "Antes de cambiar algo, Velkor guarda una copia y crea un punto de restauración.",
            ["Ajustes → Deshacer todo devuelve Windows a como estaba.",
             "Modo prueba: Velkor enseña lo que haría sin cambiar nada.",
             "Actualizaciones te avisa cuando hay una versión nueva y la instala con un clic."]),
    ];

    public GuideViewModel(AppServices services)
    {
        _services = services;
        TryDryRun = false;
        Show();
    }

    public event Action? CloseRequested;

    [ObservableProperty] public partial int Index { get; set; }
    [ObservableProperty] public partial GuidePage Page { get; set; } = Pages[0];
    [ObservableProperty] public partial string NextText { get; set; } = "Siguiente";
    [ObservableProperty] public partial bool CanBack { get; set; }
    [ObservableProperty] public partial bool IsLast { get; set; }
    [ObservableProperty] public partial string StepText { get; set; } = "";
    [ObservableProperty] public partial bool TryDryRun { get; set; }

    private void Show()
    {
        Page = Pages[Index];
        CanBack = Index > 0;
        IsLast = Index == Pages.Length - 1;
        NextText = IsLast ? "Empezar" : "Siguiente";
        StepText = $"{Index + 1} de {Pages.Length}";
    }

    [RelayCommand] private void Back() { if (Index > 0) { Index--; Show(); } }

    [RelayCommand]
    private void Next()
    {
        if (!IsLast) { Index++; Show(); return; }
        Finish();
    }

    [RelayCommand] private void Skip() => Finish();

    private void Finish()
    {
        var s = _services.Settings;
        _services.SaveSettings(s with { DryRun = TryDryRun || s.DryRun, Prefs = s.P with { GuideSeen = true } });
        CloseRequested?.Invoke();
    }
}
