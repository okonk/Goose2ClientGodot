using Goose2.AssetConverter.Manifest;
using Goose2.AssetConverter.Png;
using SkiaSharp;

namespace AssetConverter.Tests;

public class SheetOverrideTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"sheet-overrides-{Guid.NewGuid():N}");
    private string Source => Path.Combine(_root, "source");
    private string Output => Path.Combine(_root, "output");

    public SheetOverrideTests()
    {
        Directory.CreateDirectory(Source);
        Directory.CreateDirectory(Output);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static void WriteSolid(string path, int width, int height, byte red)
    {
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = red;
            rgba[i + 3] = 255;
        }
        PngWriter.Write(rgba, width, height, path);
    }

    private static byte FirstRed(string path)
    {
        using SKBitmap image = SKBitmap.Decode(path);
        return image.GetPixel(0, 0).Red;
    }

    [Fact]
    public void WriteAll_ReplacesGeneratedSheetWithOverride()
    {
        WriteSolid(Path.Combine(Output, "4609.png"), 144, 384, 10);
        WriteSolid(Path.Combine(Source, "4609.png"), 144, 384, 200);

        int written = SheetOverride.WriteAll(Source, Output);

        Assert.Equal(1, written);
        Assert.Equal(200, FirstRed(Path.Combine(Output, "4609.png")));
    }

    [Fact]
    public void WriteAll_LeavesOtherSheetsAlone()
    {
        WriteSolid(Path.Combine(Output, "4608.png"), 360, 384, 10);
        WriteSolid(Path.Combine(Source, "4609.png"), 144, 384, 200);

        SheetOverride.WriteAll(Source, Output);

        Assert.Equal(10, FirstRed(Path.Combine(Output, "4608.png")));
    }

    [Fact]
    public void WriteAll_RejectsOverrideWithDifferentSize()
    {
        WriteSolid(Path.Combine(Output, "4609.png"), 144, 384, 10);
        WriteSolid(Path.Combine(Source, "4609.png"), 72, 96, 200);

        Assert.Throws<InvalidDataException>(() => SheetOverride.WriteAll(Source, Output));
        Assert.Equal(10, FirstRed(Path.Combine(Output, "4609.png")));
    }

    [Fact]
    public void WriteAll_RejectsFileNotNamedBySheetNumber()
    {
        WriteSolid(Path.Combine(Source, "sword.png"), 72, 96, 200);

        Assert.Throws<InvalidDataException>(() => SheetOverride.WriteAll(Source, Output));
    }

    [Fact]
    public void WriteAll_MissingSourceDirectoryWritesNothing()
    {
        int written = SheetOverride.WriteAll(Path.Combine(_root, "absent"), Output);

        Assert.Equal(0, written);
        Assert.Empty(Directory.GetFiles(Output));
    }
}
