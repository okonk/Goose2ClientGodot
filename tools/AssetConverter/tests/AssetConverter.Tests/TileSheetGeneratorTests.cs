using Goose2.AssetConverter;
using Goose2.AssetConverter.Adf;
using Goose2.AssetConverter.Tiles;
using Xunit;

namespace AssetConverter.Tests;

public class TileSheetGeneratorTests : IDisposable
{
    private readonly string _dir;

    public TileSheetGeneratorTests()
    {
        _dir = Directory.CreateTempSubdirectory("tilegen").FullName;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch
        {
        }
    }

    [Fact]
    public void Generate_AppliesStaticNonPartNonIconRulePlusMapReferences()
    {
        WriteAdf(10, AdfType.Graphic, frameCount: 2, animCount: 0);
        WriteAdf(11, AdfType.Graphic, frameCount: 2, animCount: 2);
        WriteAdf(12, AdfType.Graphic, frameCount: 1, animCount: 0);
        WriteAdf(13, AdfType.Graphic, frameCount: 1, animCount: 0);
        WriteAdf(14, AdfType.Sound, frameCount: 0, animCount: 0);

        WriteEnc((type: 1, id: 1, files: new[] { 12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));

        string icons = Path.Combine(_dir, "sheets.json");
        File.WriteAllText(icons, """{ "atlasWidth": 2048, "iconSheets": [13] }""");

        string mapsDir = Path.Combine(_dir, "maps");
        Directory.CreateDirectory(mapsDir);
        WriteMap(mapsDir, "Map1.map", sheetsByLayer: new[] { 13, 0, 0, 0, 0 });

        IReadOnlyList<int> tiles = TileSheetGenerator.Generate(_dir, icons, mapsDir);

        Assert.Equal(new[] { 10, 13, 30001, 30002, 30003, 30004, 30005, 30006, 30007, 30008, 30009, 30010, 30011, 30012, 30013, 30014, 30015, 30018, 30019, 30020, 30021, 30024, 30028, 30029, 30030, 30031, 30033, 30034, 30035, 30041, 30049, 30055, 30056, 30057, 30058 }, tiles);
    }

    [Fact]
    public void Generate_MapReferencedSheet_IsIncludedEvenWhenAnimated()
    {
        WriteAdf(11, AdfType.Graphic, frameCount: 2, animCount: 2);
        WriteEnc();

        string icons = Path.Combine(_dir, "sheets.json");
        File.WriteAllText(icons, """{ "atlasWidth": 2048, "iconSheets": [] }""");

        string mapsDir = Path.Combine(_dir, "maps");
        Directory.CreateDirectory(mapsDir);
        WriteMap(mapsDir, "Map1.map", sheetsByLayer: new[] { 11, 0, 0, 0, 0 });

        IReadOnlyList<int> tiles = TileSheetGenerator.Generate(_dir, icons, mapsDir);

        Assert.Equal(new[] { 11, 30001, 30002, 30003, 30004, 30005, 30006, 30007, 30008, 30009, 30010, 30011, 30012, 30013, 30014, 30015, 30018, 30019, 30020, 30021, 30024, 30028, 30029, 30030, 30031, 30033, 30034, 30035, 30041, 30049, 30055, 30056, 30057, 30058 }, tiles);
    }

    [Fact]
    public void Write_EmitsJsonArrayNextToManifest()
    {
        TileSheetGenerator.Write(_dir, new[] { 1, 5 });

        Assert.Equal("[1,5]", File.ReadAllText(Path.Combine(_dir, TileSheetGenerator.OutputFileName)).Trim());
    }

    private void WriteAdf(int fileNumber, AdfType type, int frameCount, int animCount)
    {
        const int offset = 7;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((byte)type);
        w.Write((byte)0);
        w.Write(0);
        w.Write((byte)offset);
        int firstFrame = fileNumber * 100;
        w.Write(firstFrame + offset);
        w.Write(frameCount + offset);
        w.Write(firstFrame + 1000 + offset);
        w.Write(animCount + offset);
        for (int i = 0; i < frameCount; i++)
        {
            w.Write(i + offset);
            w.Write(i + offset);
            w.Write(4 + offset);
            w.Write(4 + offset);
        }

        for (int a = 0; a < animCount; a++)
        {
            w.Write((byte)((1 + offset) & 0xFF));
            w.Write(0 + offset);
        }

        w.Write(0 + offset);
        w.Write(new byte[] { 1, 2, 3 });
        File.WriteAllBytes(Path.Combine(_dir, $"{fileNumber}.adf"), ms.ToArray());
    }

    private void WriteMap(string mapsDir, string name, int[] sheetsByLayer)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(1);
        w.Write(1);
        w.Write(0);
        foreach (int sheet in sheetsByLayer)
        {
            w.Write(7);
            w.Write((short)sheet);
        }

        File.WriteAllBytes(Path.Combine(mapsDir, name), ms.ToArray());
    }

    private void WriteEnc(params (int type, int id, int[] files)[] entries)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        foreach ((int type, int id, int[] files) in entries)
        {
            w.Write((short)(type + 1));
            w.Write(id);
            for (int i = 0; i < 44; i++)
            {
                w.Write(0);
            }

            foreach (int fileNumber in files)
            {
                w.Write(fileNumber);
            }
        }

        File.WriteAllBytes(Path.Combine(_dir, "compiled.enc"), ms.ToArray());
    }
}
