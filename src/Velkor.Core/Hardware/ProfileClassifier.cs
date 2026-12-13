namespace Velkor.Core.Hardware;

public static class ProfileClassifier
{
    /// <summary>
    /// Básico: RAM ≤ 8 GB, gráficos integrados o ≤ 4 hilos.
    /// Potente: RAM ≥ 16 GB y gráfica dedicada. Equilibrado: el resto.
    /// </summary>
    public static PcProfile Classify(HardwareInfo h)
    {
        double ram = Math.Round(h.RamGb); // 7.9 GB visibles = módulo de 8 GB
        if (ram <= 8 || !h.DedicatedGpu || h.Threads <= 4) return PcProfile.Basico;
        if (ram >= 16) return PcProfile.Potente;
        return PcProfile.Equilibrado;
    }
}
