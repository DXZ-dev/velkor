using Velkor.Core.Cleanup;

namespace Velkor.Tests;

public class CleanupTests
{
    [Fact]
    public void Catalog_SafeItemsOnByDefault_RiskyOff()
    {
        var all = CleanupCatalog.Items;
        Assert.All(all.Where(i => i.Safety == CleanSafety.Seguro), i => Assert.True(i.DefaultOn));
        Assert.All(all.Where(i => i.Safety != CleanSafety.Seguro), i => Assert.False(i.DefaultOn));
        Assert.False(CleanupCatalog.ById("windows-old")!.DefaultOn);
        Assert.Equal(CleanSafety.NoRecomendado, CleanupCatalog.ById("prefetch")!.Safety);
    }

    [Fact]
    public void Catalog_NeverTouchesUserFolders()
    {
        string[] banned = ["Documents", "Desktop", "Pictures", "Downloads", "Videos", "Music", "steamapps", "Epic Games", "Program Files"];
        foreach (var p in CleanupCatalog.Items.SelectMany(i => i.Paths))
            Assert.DoesNotContain(banned, b => p.Contains(b, StringComparison.OrdinalIgnoreCase));
    }

    private const string Pnp = """
        Microsoft PnP Utility

        Published Name:     oem5.inf
        Original Name:      nv_dispsig.inf
        Provider Name:      NVIDIA
        Class Name:         Display adapters
        Class GUID:         {4d36e968-e325-11ce-bfc1-08002be10318}
        Driver Version:     08/14/2024 32.0.15.6094
        Signer Name:        Microsoft Windows Hardware Compatibility Publisher

        Nombre publicado:   oem9.inf
        Nombre original:    nv_dispsig.inf
        Nombre del proveedor: NVIDIA
        Nombre de clase:    Adaptadores de pantalla
        GUID de clase:      {4d36e968-e325-11ce-bfc1-08002be10318}
        Versión del controlador: 11/02/2024 32.0.15.6614
        Nombre del firmante: Microsoft Windows Hardware Compatibility Publisher

        Published Name:     oem12.inf
        Original Name:      rt640x64.inf
        Provider Name:      Realtek
        Class Name:         Net
        Class GUID:         {4d36e972-e325-11ce-bfc1-08002be10318}
        Driver Version:     01/10/2023 10.63.1014.2022
        Signer Name:        Microsoft Windows Hardware Compatibility Publisher
        """;

    [Fact]
    public void Pnputil_ParsesBlocksInAnyLanguage()
    {
        var d = DriverPackages.Parse(Pnp);
        Assert.Equal(3, d.Count);
        Assert.Equal("oem9.inf", d[1].Published);
        Assert.Equal("nv_dispsig.inf", d[1].Original);
        Assert.Equal(new Version(32, 0, 15, 6614), d[1].Version);
        Assert.Equal("NVIDIA", d[1].Provider);
    }

    [Fact]
    public void OldVersions_KeepsNewestOfEachDriver()
    {
        var old = DriverPackages.OldVersions(DriverPackages.Parse(Pnp));
        Assert.Equal(["oem5.inf"], old.Select(o => o.Published));
    }

    [Fact]
    public void InfDriverVer_IsRead()
    {
        Assert.Equal(new Version(32, 0, 15, 6094),
            DriverPackages.InfVersion("[Version]\r\nSignature=\"$Windows NT$\"\r\nDriverVer = 08/14/2024, 32.0.15.6094 ; comentario\r\n"));
        Assert.Null(DriverPackages.InfVersion("[Version]\r\n"));
    }

    [Theory]
    [InlineData(0, "0 MB")]
    [InlineData(950L * 1024 * 1024, "950 MB")]
    [InlineData(3_758_096_384L, "3.5 GB")]
    public void Size_IsHuman(long bytes, string text) => Assert.Equal(text, CleanupCatalog.Human(bytes));
}
