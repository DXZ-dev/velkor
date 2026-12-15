using Velkor.Core.Network;

namespace Velkor.Tests;

public class BufferbloatTests
{
    private static int?[] Many(int ms, int n = 20) => Enumerable.Repeat<int?>(ms, n).ToArray();

    [Theory]
    [InlineData(3, "A+")]
    [InlineData(20, "A")]
    [InlineData(45, "B")]
    [InlineData(150, "C")]
    [InlineData(300, "D")]
    [InlineData(500, "F")]
    public void Grade_ByAddedLatency(int added, string grade) => Assert.Equal(grade, Bufferbloat.Grade(added));

    [Fact]
    public void Analyze_UsesMedians_AndWorstDirection()
    {
        var r = Bufferbloat.Analyze(Many(20), new(Many(60), 300), new(Many(180), 20));
        Assert.Equal(20, r.IdleMs);
        Assert.Equal(40, r.DownAddedMs);
        Assert.Equal(160, r.UpAddedMs);
        Assert.Equal("C", r.Grade);            // la peor de las dos
        Assert.True(r.NeedsFix);
    }

    [Fact]
    public void Analyze_OneSpikeDoesNotDecide()
    {
        var down = Many(22).ToList(); down[3] = 900;
        var r = Bufferbloat.Analyze(Many(20), new(down, 300), new(Many(24), 20));
        Assert.Equal("A+", r.Grade);
        Assert.False(r.NeedsFix);
    }

    [Fact]
    public void Recommendation_LimitsAre90PercentOfMeasured()
    {
        var r = Bufferbloat.Analyze(Many(20), new(Many(200), 312.4), new(Many(150), 21.7));
        Assert.Equal(281, r.SuggestedDownMbps);
        Assert.Equal(19, r.SuggestedUpMbps);
    }

    [Fact]
    public void LossUnderLoad_IsCounted()
    {
        var down = Many(30).ToList(); for (int i = 0; i < 5; i++) down[i] = null;   // 5 de 20 sin respuesta
        var r = Bufferbloat.Analyze(Many(20), new(down, 300), new(Many(25), 20));
        Assert.Equal(25, r.DownLossPercent);
        Assert.True(r.NeedsFix); // perder paquetes con carga también es un problema
    }

    [Fact]
    public void NoIdleData_NoInventedGrade()
    {
        var r = Bufferbloat.Analyze([null, null, null], new(Many(60), 300), new(Many(60), 20));
        Assert.Null(r.IdleMs);
        Assert.Equal("—", r.Grade);
        Assert.False(r.NeedsFix);
    }
}

public class BufferbloatLossGradeTests
{
    private static int?[] WithLoss(int ms, int lost, int n = 50) =>
        Enumerable.Range(0, n).Select(i => i < lost ? (int?)null : ms).ToArray();

    [Theory]
    [InlineData(0, "A+")]
    [InlineData(1, "A+")]   // 2 %: aún aceptable
    [InlineData(2, "B")]    // 4 %
    [InlineData(5, "D")]    // 10 %
    [InlineData(15, "F")]   // 30 %
    public void LossUnderLoad_LowersGrade(int lost, string grade)
    {
        var r = Bufferbloat.Analyze(WithLoss(20, 0), new(WithLoss(22, lost), 30), new(WithLoss(22, 0), 18));
        Assert.Equal(grade, r.Grade);
    }
}
