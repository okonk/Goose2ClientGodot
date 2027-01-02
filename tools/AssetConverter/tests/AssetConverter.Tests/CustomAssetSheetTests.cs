using System.Text.Json;
using Goose2.AssetConverter.Manifest;
using SkiaSharp;

namespace AssetConverter.Tests;

public class CustomAssetSheetTests
{
    private static void WriteIcon(string path, params (int X, int Y, SKColor Color)[] pixels)
    {
        using SKBitmap image = new(new SKImageInfo(32, 32, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        image.Erase(SKColors.Transparent);
        foreach ((int x, int y, SKColor color) in pixels)
        {
            image.SetPixel(x, y, color);
        }

        using SKData encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        using FileStream output = File.Create(path);
        encoded.SaveTo(output);
    }

    [Fact]
    public void Write_PacksCustomIconsIntoReservedSheet()
    {
        string root = Path.Combine(Path.GetTempPath(), $"custom-assets-{Guid.NewGuid():N}");
        string source = Path.Combine(root, "source");
        string output = Path.Combine(root, "output");
        Directory.CreateDirectory(source);

        try
        {
            SKColor translucentRed = new(255, 0, 0, 128);
            WriteIcon(
                Path.Combine(source, "exclamation.png"),
                (0, 0, SKColors.Yellow),
                (31, 0, translucentRed),
                (0, 31, SKColors.Blue),
                (31, 31, SKColors.Green));
            WriteIcon(
                Path.Combine(source, "question.png"),
                (0, 0, SKColors.Magenta),
                (31, 0, SKColors.Cyan),
                (0, 31, SKColors.Black),
                (31, 31, SKColors.White));
            WriteIcon(
                Path.Combine(source, "experience.png"),
                (0, 0, SKColors.Green),
                (31, 31, SKColors.Red));
            WriteIcon(
                Path.Combine(source, "arena-coin.png"),
                (0, 0, SKColors.Orange),
                (31, 31, SKColors.Purple));
            WriteIcon(
                Path.Combine(source, "credit-coin.png"),
                (0, 0, SKColors.Cyan),
                (31, 31, SKColors.Magenta));
            WriteIcon(
                Path.Combine(source, "spirit-coin.png"),
                (0, 0, SKColors.Lime),
                (31, 31, SKColors.Navy));
            WriteIcon(
                Path.Combine(source, "gold-coin.png"),
                (0, 0, SKColors.Gold),
                (31, 31, SKColors.Brown));

            CustomAssetSheet.Icons.Write(source, output);

            using SKBitmap sheet = SKBitmap.Decode(Path.Combine(output, "30000.png"))!;
            Assert.Equal(224, sheet.Width);
            Assert.Equal(32, sheet.Height);
            Assert.Equal(SKColors.Yellow, sheet.GetPixel(0, 0));
            Assert.Equal(translucentRed, sheet.GetPixel(31, 0));
            Assert.Equal(SKColors.Blue, sheet.GetPixel(0, 31));
            Assert.Equal(SKColors.Green, sheet.GetPixel(31, 31));
            Assert.Equal(SKColors.Magenta, sheet.GetPixel(32, 0));
            Assert.Equal(SKColors.Cyan, sheet.GetPixel(63, 0));
            Assert.Equal(SKColors.Black, sheet.GetPixel(32, 31));
            Assert.Equal(SKColors.White, sheet.GetPixel(63, 31));
            Assert.Equal(SKColors.Green, sheet.GetPixel(64, 0));
            Assert.Equal(SKColors.Red, sheet.GetPixel(95, 31));
            Assert.Equal(SKColors.Orange, sheet.GetPixel(96, 0));
            Assert.Equal(SKColors.Purple, sheet.GetPixel(127, 31));
            Assert.Equal(SKColors.Cyan, sheet.GetPixel(128, 0));
            Assert.Equal(SKColors.Magenta, sheet.GetPixel(159, 31));
            Assert.Equal(SKColors.Lime, sheet.GetPixel(160, 0));
            Assert.Equal(SKColors.Navy, sheet.GetPixel(191, 31));
            Assert.Equal(SKColors.Gold, sheet.GetPixel(192, 0));
            Assert.Equal(SKColors.Brown, sheet.GetPixel(223, 31));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Write_ClearsHiddenColorOfFullyTransparentPixels()
    {
        string output = Path.Combine(Path.GetTempPath(), $"custom-assets-{Guid.NewGuid():N}");

        try
        {
            CustomAssetSheet.WriteAll(Goose2.AssetConverter.Paths.CustomAssetsDir, output);

            foreach ((string file, int width, int height) in new[] { ("30000.png", 224, 32), ("30001.png", 32, 64), ("30002.png", 224, 40), ("30003.png", 384, 32), ("30004.png", 736, 32), ("30005.png", 640, 32), ("30006.png", 736, 64), ("30007.png", 6912, 32), ("30008.png", 288, 32), ("30009.png", 512, 32), ("30010.png", 544, 32), ("30015.png", 2688, 32), ("30011.png", 768, 32), ("30014.png", 11776, 32), ("30013.png", 15008, 32), ("30012.png", 5472, 32), ("30016.png", 512, 48), ("30017.png", 160, 32), ("30018.png", 160, 50), ("30019.png", 64, 80), ("30020.png", 320, 224), ("30021.png", 256, 160), ("30022.png", 768, 64), ("30023.png", 1024, 80), ("30024.png", 320, 288), ("30025.png", 768, 64), ("30026.png", 160, 32), ("30027.png", 504, 288), ("30028.png", 64, 32), ("30029.png", 320, 288), ("30030.png", 320, 256), ("30031.png", 480, 1440), ("30032.png", 192, 48), ("30047.png", 192, 96), ("30048.png", 576, 256), ("30049.png", 128, 64), ("30050.png", 1728, 352), ("30051.png", 1320, 256), ("30052.png", 616, 352), ("30053.png", 504, 368), ("30054.png", 616, 288), ("30055.png", 320, 448), ("30056.png", 320, 320), ("30057.png", 320, 384), ("30058.png", 320, 96), ("30059.png", 192, 256) })
            {
                SKImageInfo unpremul = new(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
                using SKBitmap sheet = SKBitmap.Decode(Path.Combine(output, file), unpremul)!;
                Assert.Equal(width, sheet.Width);
                Assert.Equal(height, sheet.Height);
                ReadOnlySpan<byte> pixels = sheet.GetPixelSpan();
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    if (pixels[i + 3] == 0)
                    {
                        Assert.Equal(0, pixels[i] | pixels[i + 1] | pixels[i + 2]);
                    }
                }
            }
        }
        finally
        {
            Directory.Delete(output, true);
        }
    }

    [Fact]
    public void Write_RejectsTileOfWrongSize()
    {
        string root = Path.Combine(Path.GetTempPath(), $"custom-assets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        try
        {
            WriteIcon(Path.Combine(root, "grandfather-clock.png"));

            var ex = Assert.Throws<InvalidDataException>(() => CustomAssetSheet.Tiles.Write(root, root));
            Assert.Contains("32x64", ex.Message);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void CreateFrames_GridSheetKeepsCellPositionsAndBlankCells()
    {
        Dictionary<string, int[]> frames = CustomAssetSheet.CaveStone.CreateFrames();

        Assert.Equal(70, frames.Count);
        Assert.Equal(new[] { 0, 0, 32, 32 }, frames["1"]);
        Assert.Equal(new[] { 32, 0, 32, 32 }, frames["2"]);
        Assert.Equal(new[] { 0, 32, 32, 32 }, frames["11"]);
        Assert.Equal(new[] { 288, 192, 32, 32 }, frames["70"]);
    }

    [Fact]
    public void TileSheetNumbers_ExcludeIcons()
    {
        Assert.Equal(new[] { 30001, 30002, 30003, 30004, 30005, 30006, 30007, 30008, 30009, 30010, 30011, 30012, 30013, 30014, 30015, 30018, 30019, 30020, 30021, 30024, 30028, 30029, 30030, 30031, 30033, 30034, 30035, 30041, 30049, 30055, 30056, 30057, 30058 }, CustomAssetSheet.TileSheetNumbers);
        Assert.False(CustomAssetSheet.Icons.IsTileSheet);
    }

    [Fact]
    public void FrameManifest_ContainsCustomAssetRects()
    {
        string root = Path.Combine(Path.GetTempPath(), $"custom-manifest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        try
        {
            using var json = JsonDocument.Parse(FrameManifestBuilder.Build(root));
            var sheet = json.RootElement.GetProperty("sheets").GetProperty("30000");
            Assert.Equal(new[] { 0, 0, 32, 32 }, sheet.GetProperty("1").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 32, 0, 32, 32 }, sheet.GetProperty("2").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 64, 0, 32, 32 }, sheet.GetProperty("3").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 96, 0, 32, 32 }, sheet.GetProperty("4").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 128, 0, 32, 32 }, sheet.GetProperty("5").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 160, 0, 32, 32 }, sheet.GetProperty("6").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 192, 0, 32, 32 }, sheet.GetProperty("7").EnumerateArray().Select(x => x.GetInt32()));
            var tiles = json.RootElement.GetProperty("sheets").GetProperty("30001");
            Assert.Equal(new[] { 0, 0, 32, 64 }, tiles.GetProperty("1").EnumerateArray().Select(x => x.GetInt32()));
            var portraits = json.RootElement.GetProperty("sheets").GetProperty("30002");
            Assert.Equal(new[] { 0, 0, 32, 40 }, portraits.GetProperty("1").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 32, 0, 32, 40 }, portraits.GetProperty("2").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 64, 0, 32, 40 }, portraits.GetProperty("3").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 96, 0, 32, 40 }, portraits.GetProperty("4").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 128, 0, 32, 40 }, portraits.GetProperty("5").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 160, 0, 32, 40 }, portraits.GetProperty("6").EnumerateArray().Select(x => x.GetInt32()));
            Assert.Equal(new[] { 192, 0, 32, 40 }, portraits.GetProperty("7").EnumerateArray().Select(x => x.GetInt32()));
            var blood = json.RootElement.GetProperty("sheets").GetProperty("30003");
            Assert.Equal(new[] { 352, 0, 32, 32 }, blood.GetProperty("12").EnumerateArray().Select(x => x.GetInt32()));
            var wallLines = json.RootElement.GetProperty("sheets").GetProperty("30004");
            Assert.Equal(new[] { 704, 0, 32, 32 }, wallLines.GetProperty("23").EnumerateArray().Select(x => x.GetInt32()));
            var wallCaps = json.RootElement.GetProperty("sheets").GetProperty("30005");
            Assert.Equal(new[] { 608, 0, 32, 32 }, wallCaps.GetProperty("20").EnumerateArray().Select(x => x.GetInt32()));
            var banners = json.RootElement.GetProperty("sheets").GetProperty("30006");
            Assert.Equal(new[] { 704, 0, 32, 64 }, banners.GetProperty("23").EnumerateArray().Select(x => x.GetInt32()));
            var arena = json.RootElement.GetProperty("sheets").GetProperty("30007");
            Assert.Equal(new[] { 6880, 0, 32, 32 }, arena.GetProperty("216").EnumerateArray().Select(x => x.GetInt32()));
            var arenaSand = json.RootElement.GetProperty("sheets").GetProperty("30008");
            Assert.Equal(new[] { 256, 0, 32, 32 }, arenaSand.GetProperty("9").EnumerateArray().Select(x => x.GetInt32()));
            var arenaWear = json.RootElement.GetProperty("sheets").GetProperty("30010");
            Assert.Equal(new[] { 512, 0, 32, 32 }, arenaWear.GetProperty("17").EnumerateArray().Select(x => x.GetInt32()));
            var corpses = json.RootElement.GetProperty("sheets").GetProperty("30011");
            Assert.Equal(new[] { 704, 0, 64, 32 }, corpses.GetProperty("12").EnumerateArray().Select(x => x.GetInt32()));
            var arenaStands = json.RootElement.GetProperty("sheets").GetProperty("30012");
            Assert.Equal(new[] { 5440, 0, 32, 32 }, arenaStands.GetProperty("171").EnumerateArray().Select(x => x.GetInt32()));
            var arenaFacade = json.RootElement.GetProperty("sheets").GetProperty("30013");
            Assert.Equal(new[] { 14976, 0, 32, 32 }, arenaFacade.GetProperty("469").EnumerateArray().Select(x => x.GetInt32()));
            var arenaFacadeNorth = json.RootElement.GetProperty("sheets").GetProperty("30014");
            Assert.Equal(new[] { 11744, 0, 32, 32 }, arenaFacadeNorth.GetProperty("368").EnumerateArray().Select(x => x.GetInt32()));
            var battleGear = json.RootElement.GetProperty("sheets").GetProperty("30015");
            Assert.Equal(new[] { 2656, 0, 32, 32 }, battleGear.GetProperty("84").EnumerateArray().Select(x => x.GetInt32()));
            var battleProps = json.RootElement.GetProperty("sheets").GetProperty("30009");
            Assert.Equal(new[] { 480, 0, 32, 32 }, battleProps.GetProperty("16").EnumerateArray().Select(x => x.GetInt32()));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
