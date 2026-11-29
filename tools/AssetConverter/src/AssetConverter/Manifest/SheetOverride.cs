using System.Globalization;
using Goose2.AssetConverter.Png;

namespace Goose2.AssetConverter.Manifest;

public static class SheetOverride
{
    public const string DirectoryName = "sheet-overrides";

    public static int WriteAll(string sourceDir, string outputDir)
    {
        if (!Directory.Exists(sourceDir))
        {
            return 0;
        }

        int written = 0;
        foreach (string source in Directory.EnumerateFiles(sourceDir, "*.png").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(source);
            if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                throw new InvalidDataException($"{source} must be named <sheet number>.png.");
            }

            string target = Path.Combine(outputDir, $"{name}.png");
            if (File.Exists(target))
            {
                EnsureSameSize(source, target);
            }

            Directory.CreateDirectory(outputDir);
            File.Copy(source, target, overwrite: true);
            written++;
        }

        return written;
    }

    // Frame rectangles come from the original data, so an override must keep the generated sheet's layout.
    private static void EnsureSameSize(string source, string target)
    {
        SkiaImageCodec.DecodeRgba(File.ReadAllBytes(source), out int width, out int height);
        SkiaImageCodec.DecodeRgba(File.ReadAllBytes(target), out int expectedWidth, out int expectedHeight);
        if (width != expectedWidth || height != expectedHeight)
        {
            throw new InvalidDataException(
                $"{source} is {width}x{height} but the generated sheet is {expectedWidth}x{expectedHeight}.");
        }
    }
}
