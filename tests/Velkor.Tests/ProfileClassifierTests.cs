using Velkor.Core.Hardware;

namespace Velkor.Tests;

public class ProfileClassifierTests
{
    private static HardwareInfo Hw(int threads, double ram, bool dedicated) =>
        new("CPU", threads, ram, "GPU", dedicated, true);

    [Fact] public void I3_8GB_Integrated_IsBasico() => Assert.Equal(PcProfile.Basico, ProfileClassifier.Classify(Hw(4, 8, false)));
    [Fact] public void Ryzen_32GB_Dedicated_IsPotente() => Assert.Equal(PcProfile.Potente, ProfileClassifier.Classify(Hw(16, 32, true)));
    [Fact] public void Ram16GB_Integrated_IsBasico() => Assert.Equal(PcProfile.Basico, ProfileClassifier.Classify(Hw(8, 16, false)));
    [Fact] public void Threads4_IsBasico() => Assert.Equal(PcProfile.Basico, ProfileClassifier.Classify(Hw(4, 32, true)));
    [Fact] public void Ram12_Dedicated_IsEquilibrado() => Assert.Equal(PcProfile.Equilibrado, ProfileClassifier.Classify(Hw(8, 12, true)));
    [Fact] public void Ram7_9_RoundsAsEight_IsBasico() => Assert.Equal(PcProfile.Basico, ProfileClassifier.Classify(Hw(8, 7.9, true)));
}
