namespace Velkor.Core.Hardware;

public sealed record HardwareInfo(string Cpu, int Threads, double RamGb, string Gpu, bool DedicatedGpu, bool HasSsd);

public enum PcProfile { Basico, Equilibrado, Potente }

/// <summary>Valores null = no hay sensor / no se pudo medir: la UI lo oculta.</summary>
public sealed record SystemSnapshot(double CpuPercent, double RamUsedGb, double RamTotalGb, double? GpuPercent, double? CpuTempC, double DiskFreeGb);

public interface IHardwareReader
{
    HardwareInfo Read();
}

public interface ISystemMeters
{
    SystemSnapshot Read();
}
