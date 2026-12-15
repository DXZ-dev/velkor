using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Velkor.Core.Updates;
using Velkor.Windows;

namespace Velkor.App.Services;

/// <summary>
/// Busca versiones nuevas en GitHub (Releases), las descarga comprobando tamaño y SHA-256 y cambia el .exe:
/// Velkor se cierra (deshaciendo el Modo Juego como siempre), se copia el nuevo encima y se abre solo.
/// </summary>
public sealed class Updater
{
    public static Version Current { get; } =
        ReleaseFeed.Normalize(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0));

    // Después de Current: MakeClient la usa (los estáticos se inician en orden).
    private static readonly HttpClient Http = MakeClient();

    public IReadOnlyList<ReleaseInfo> Releases { get; private set; } = [];
    public ReleaseInfo? Available { get; private set; }
    public DateTime? LastCheck { get; private set; }
    public string? LastError { get; private set; }
    public event Action? Changed;

    private static string Folder => Path.Combine(AppPaths.Root, "updates");

    /// <summary>Consulta GitHub. Sin internet o con GitHub caído no pasa nada: se dice y se reintenta luego.</summary>
    public async Task CheckAsync(CancellationToken ct = default)
    {
        try
        {
            string json = await Http.GetStringAsync(ReleaseFeed.ApiUrl, ct);
            Releases = ReleaseFeed.Parse(json);
            Available = ReleaseFeed.NewerThan(Releases, Current);
            LastError = null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            LastError = "No se pudo consultar GitHub (¿sin internet?).";
        }
        LastCheck = DateTime.Now;
        Changed?.Invoke();
    }

    /// <summary>Descarga la versión nueva. Devuelve la ruta del .exe comprobado o lanza con un mensaje claro.</summary>
    public async Task<string> DownloadAsync(ReleaseInfo r, IProgress<double> progress, CancellationToken ct)
    {
        var asset = ReleaseFeed.PickAsset(r, RuntimeInformation.ProcessArchitecture)
            ?? throw new InvalidOperationException("Esta versión no trae archivo para tu tipo de PC.");
        Directory.CreateDirectory(Folder);
        string target = Path.Combine(Folder, $"Velkor-{r.Version.ToString(3)}.exe");
        string part = target + ".part";

        using (var resp = await Http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(part);
            var buf = new byte[81920];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (asset.Size > 0) progress.Report((double)done / asset.Size);
            }
        }

        if (asset.Size > 0 && new FileInfo(part).Length != asset.Size)
        {
            File.Delete(part);
            throw new InvalidOperationException("La descarga llegó incompleta. Inténtalo de nuevo.");
        }
        if (asset.Sha256 is { } expected)
        {
            await using var f = File.OpenRead(part);
            string got = Convert.ToHexString(await SHA256.HashDataAsync(f, ct));
            if (!got.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                f.Close();
                File.Delete(part);
                throw new InvalidOperationException("El archivo descargado no coincide con el publicado. No se instaló nada.");
            }
        }
        File.Move(part, target, overwrite: true);
        return target;
    }

    /// <summary>Deja preparado el cambio de .exe y cierra Velkor. Guarda una copia de la versión actual por si acaso.</summary>
    public static void InstallAndRestart(string newExe, Action exitApp)
    {
        string current = Environment.ProcessPath ?? throw new InvalidOperationException("No se encontró el .exe de Velkor.");
        string backup = Path.Combine(Folder, "Velkor-anterior.exe");
        string script = Path.Combine(Folder, "actualizar.cmd");
        int pid = Environment.ProcessId;
        File.WriteAllText(script, $"""
            @echo off
            rem Espera a que Velkor termine de cerrarse (deshace el Modo Juego) antes de cambiar el archivo.
            :espera
            tasklist /FI "PID eq {pid}" 2>nul | find "{pid}" >nul && (timeout /t 1 /nobreak >nul & goto espera)
            copy /y "{current}" "{backup}" >nul
            copy /y "{newExe}" "{current}" >nul || copy /y "{backup}" "{current}" >nul
            start "" "{current}"
            """);
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/c \"{script}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden,
        });
        exitApp();
    }

    private static HttpClient MakeClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"Velkor/{Current.ToString(3)}");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }
}
