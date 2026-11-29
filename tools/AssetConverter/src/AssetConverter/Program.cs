using Goose2.AssetConverter;
using Goose2.AssetConverter.Adf;
using Goose2.AssetConverter.Aspereta;
using Goose2.AssetConverter.Manifest;
using Goose2.AssetConverter.Maps;
using Goose2.AssetConverter.Tiles;
using Goose2.AssetConverter.SpriteFrames;

static int PublishIfChanged(string path, string content)
{
    if (File.Exists(path) && File.ReadAllText(path) == content)
    {
        Console.WriteLine($"  unchanged {path}");
        return 0;
    }

    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, content);
    Console.WriteLine($"  wrote     {path}");
    return 1;
}

static string ResolveAsperetaMappingPath(string? repoRoot = null)
{
    var candidates = new List<string>
    {
        // From tools/AssetConverter/src/AssetConverter (dotnet run CWD)
        Path.GetFullPath(Path.Combine("..", "..", "data", "aspereta-mapping.tsv")),
        // From tools/AssetConverter
        Path.GetFullPath(Path.Combine("data", "aspereta-mapping.tsv")),
    };

    if (!string.IsNullOrEmpty(repoRoot))
    {
        candidates.Add(Path.GetFullPath(Path.Combine(
            repoRoot, "tools", "AssetConverter", "data", "aspereta-mapping.tsv")));
    }

    string? loc = Path.GetDirectoryName(typeof(Program).Assembly.Location);
    if (loc is not null)
    {
        // bin/Debug/netX.Y -> tools/AssetConverter
        candidates.Add(Path.GetFullPath(Path.Combine(
            loc, "..", "..", "..", "..", "..", "data", "aspereta-mapping.tsv")));
    }

    return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
}

if (args.Length >= 1 && args[0] == "aspereta-mapping")
{
    string outPath = args.Length >= 2
        ? args[1]
        : Path.GetFullPath(Path.Combine("..", "..", "data", "aspereta-mapping.tsv"));

    var rows = AsperetaMapping.Build(Paths.IllutiaData, Paths.AsperetaData);
    Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
    File.WriteAllText(outPath, AsperetaMapping.ToTsv(rows));

    int matched = rows.Count(r => r.Status == MappingStatus.Matched);
    int inject = rows.Count(r => r.Status == MappingStatus.Inject);
    Console.WriteLine($"Wrote {rows.Count} rows ({matched} matched, {inject} inject) -> {outPath}");
    return;
}

if (args.Length >= 1 && args[0] == "aspereta")
{
    string repoRoot = args.Length >= 2
        ? args[1]
        : Path.GetFullPath(Path.Combine("..", ".."));

    string mappingPath = ResolveAsperetaMappingPath(repoRoot);
    var mapping = AsperetaMapping.FromTsv(mappingPath);

    var sheets = AsperetaBatchConverter.Convert(
        Paths.AsperetaData, Path.Combine(repoRoot, "Assets", "Sprites", "sheets"));
    var maps = AsperetaMapConverter.Convert(
        Paths.AsperetaMaps, Path.Combine(repoRoot, "Assets", "Maps"), mapping);
    var asp = AsperetaConversionPipeline.Convert(Paths.AsperetaData, Paths.AsperetaCompiledEnc, repoRoot);
    CustomBody.WriteAll(repoRoot);
    CustomEffect.WriteAll(repoRoot);
    WriteAsperetaManifests(repoRoot, asp);

    Console.WriteLine($"Aspereta sheets: {sheets.Succeeded} ok, {sheets.Failed} failed");
    Console.WriteLine($"Aspereta maps: {maps.Converted} converted, {maps.Failures.Count} failed, {maps.Warnings.Count} warnings");
    Console.WriteLine($"Aspereta animations: {asp.ResourcesWritten} resources, {asp.EffectsWritten} effects, {asp.Failed} failed, {asp.Diagnostics.Count} diagnostics");
    foreach (var w in maps.Warnings) Console.WriteLine($"  WARN {w}");
    foreach (var d in asp.Diagnostics) Console.WriteLine($"  ASPERETA {d}");
    foreach (var f in sheets.Failures.Concat(maps.Failures).Concat(asp.Failures))
        Console.WriteLine($"  FAIL {f}");
    Console.WriteLine($"Manifest: {Path.Combine(repoRoot, "Assets", "Sprites", "manifest.json")}");
    Console.WriteLine($"Animation manifest: {Path.Combine(repoRoot, "Assets", "Sprites", ManifestFileStore.AnimationFileName)}");
    Console.WriteLine($"Appearance manifest: {Path.Combine(repoRoot, AppearanceManifestFileStore.RelativePath)}");
    return;
}

static void WriteAsperetaManifests(string repoRoot, AsperetaConversionResult asp)
{
    AppearanceManifestFileStore.Write(repoRoot,
        AsperetaConversionPipeline.BuildCombinedAppearanceManifest(
            Paths.IllutiaData, Paths.CompiledEnc, asp.Resources));
    ManifestFileStore.WriteCombined(repoRoot,
        () => FrameManifestBuilder.BuildCombined(Paths.IllutiaData, asp.Catalog),
        () => AnimationManifestBuilder.BuildCombined(
            Paths.IllutiaData, Paths.CompiledEnc, asp.Catalog, Paths.ItemTileSheets));
}

if (args.Length >= 1 && args[0] == "animations")
{
    string outRoot = args.Length >= 2
        ? args[1]
        : Path.GetFullPath(Path.Combine("..", ".."));

    var result = AnimationBatchConverter.Convert(
        Paths.IllutiaData, Paths.CompiledEnc, outRoot, includeEffects: true);
    CustomBody.WriteAll(outRoot);
    CustomEffect.WriteAll(outRoot);

    Console.WriteLine($"Wrote {result.ResourcesWritten} animation resources, {result.Failed} failures -> {outRoot}");
    Console.WriteLine($"Appearance manifest: {Path.Combine(outRoot, AppearanceManifestFileStore.RelativePath)}");
    foreach (var w in result.Warnings) Console.WriteLine($"  WARN {w}");
    foreach (var f in result.Failures) Console.WriteLine($"  FAIL {f}");
    return;
}

if (args.Length >= 1 && args[0] == "batch")
{
    string outDir = args.Length >= 2
        ? args[1]
        : Path.GetFullPath(Path.Combine("..", "..", "Assets", "Sprites", "sheets"));

    var result = BatchConverter.Convert(Paths.IllutiaData, outDir);
    CustomAssetSheet.WriteAll(Paths.CustomAssetsDir, outDir);
    int overrides = SheetOverride.WriteAll(Paths.SheetOverridesDir, outDir);
    Console.WriteLine($"Converted {result.Succeeded} sheets, {result.Failed} failures, {overrides} overridden -> {outDir}");
    foreach (var f in result.Failures) Console.WriteLine($"  SKIP {f}");
    return;
}

if (args.Length >= 2 && args[0] == "frames")
{
    int id = int.Parse(args[1]);
    var adf = new Goose2.AssetConverter.Adf.AdfFile(Paths.Adf(id));
    string tres = SpriteFramesWriter.Build(
        adf, $"res://Assets/Sprites/sheets/{id}.png");
    string outPath = Path.GetFullPath(Path.Combine("..", "..", "Assets", "Sprites", "sheets", $"{id}.frames.tres"));
    Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
    File.WriteAllText(outPath, tres);
    Console.WriteLine($"Wrote {outPath}");
    return;
}

if (args.Length >= 1 && args[0] == "maps")
{
    string outDir = args.Length >= 2
        ? args[1]
        : Path.GetFullPath(Path.Combine("..", "..", "Assets", "Maps"));

    var result = MapCopyConverter.Convert(Paths.IllutiaMaps, outDir);
    Console.WriteLine($"Copied {result.Copied} maps -> {outDir}");
    foreach (var f in result.Failures) Console.WriteLine($"  FAIL {f}");
    return;
}

if (args.Length >= 1 && args[0] == "manifest")
{
    string outPath = args.Length >= 2
        ? args[1]
        : Path.GetFullPath(Path.Combine("..", "..", "Assets", "Sprites", "manifest.json"));
    ManifestFileStore.Write(outPath,
        () => FrameManifestBuilder.Build(Paths.IllutiaData),
        () => AnimationManifestBuilder.Build(Paths.IllutiaData, Paths.CompiledEnc, Paths.ItemTileSheets));
    string manifestSheetsDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath))!, "sheets");
    CustomAssetSheet.WriteAll(Paths.CustomAssetsDir, manifestSheetsDir);
    SheetOverride.WriteAll(Paths.SheetOverridesDir, manifestSheetsDir);
    Console.WriteLine($"Wrote {outPath}");
    Console.WriteLine($"Wrote {Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath))!, ManifestFileStore.AnimationFileName)}");
    return;
}

if (args.Length >= 1 && args[0] == "all")
{
    string repoRoot = args.Length >= 2
        ? args[1]
        : Path.GetFullPath(Path.Combine("..", ".."));

    var sheetsDir = Path.Combine(repoRoot, "Assets", "Sprites", "sheets");
    var mapsDir = Path.Combine(repoRoot, "Assets", "Maps");
    string mappingPath = ResolveAsperetaMappingPath(repoRoot);

    // Illutia sheets
    var sheets = BatchConverter.Convert(Paths.IllutiaData, sheetsDir);
    CustomAssetSheet.WriteAll(Paths.CustomAssetsDir, sheetsDir);

    var animations = AnimationBatchConverter.Convert(
        Paths.IllutiaData, Paths.CompiledEnc, repoRoot, includeEffects: true);

    var asp = AsperetaConversionPipeline.Convert(Paths.AsperetaData, Paths.AsperetaCompiledEnc, repoRoot);
    int customBodies = CustomBody.WriteAll(repoRoot);
    CustomEffect.WriteAll(repoRoot);

    // Illutia maps
    var maps = MapCopyConverter.Convert(Paths.IllutiaMaps, mapsDir);

    // Aspereta sheets + maps
    var aspBatch = AsperetaBatchConverter.Convert(Paths.AsperetaData, sheetsDir);
    SheetOverride.WriteAll(Paths.SheetOverridesDir, sheetsDir);
    var mappingRows = AsperetaMapping.FromTsv(mappingPath);
    var aspMaps = AsperetaMapConverter.Convert(Paths.AsperetaMaps, mapsDir, mappingRows);

    WriteAsperetaManifests(repoRoot, asp);

    Console.WriteLine($"Sheets: {sheets.Succeeded} ok, {sheets.Failed} failed");
    Console.WriteLine($"Animations: {animations.ResourcesWritten} character, {animations.EffectsWritten} effects, {animations.Failed} failed");
    Console.WriteLine($"Aspereta animations: {asp.ResourcesWritten} resources, {asp.EffectsWritten} effects, {asp.Failed} failed, {asp.Diagnostics.Count} diagnostics");
    foreach (var e in asp.Diagnostics) Console.WriteLine($"  ASPERETA {e}");
    Console.WriteLine($"Custom bodies: {customBodies}");
    Console.WriteLine($"Maps: {maps.Copied} copied, {maps.Failures.Count} failed");
    Console.WriteLine($"Aspereta sheets: {aspBatch.Succeeded} ok, {aspBatch.Failed} failed");
    Console.WriteLine($"Aspereta maps: {aspMaps.Converted} converted, {aspMaps.Failures.Count} failed, {aspMaps.Warnings.Count} warnings");
    foreach (var w in aspMaps.Warnings) Console.WriteLine($"  WARN {w}");
    foreach (var f in aspBatch.Failures.Concat(aspMaps.Failures).Concat(asp.Failures))
        Console.WriteLine($"  FAIL {f}");
    Console.WriteLine($"Manifest: {Path.Combine(repoRoot, "Assets", "Sprites", "manifest.json")}");
    Console.WriteLine($"Animation manifest: {Path.Combine(repoRoot, "Assets", "Sprites", ManifestFileStore.AnimationFileName)}");
    Console.WriteLine($"Appearance manifest: {Path.Combine(repoRoot, AppearanceManifestFileStore.RelativePath)}");
    return;
}

if (args.Length >= 1 && args[0] == "appearance-manifest")
{
    string repoRoot = args.Length >= 2
        ? Path.GetFullPath(args[1])
        : Path.GetFullPath(Path.Combine("..", ".."));

    var aspCatalog = AsperetaAnimationCatalog.Load(Paths.AsperetaData, Paths.AsperetaCompiledEnc);
    var aspBuild = AsperetaAnimationResourceBuilder.Build(aspCatalog);
    PublishIfChanged(Path.Combine(repoRoot, AppearanceManifestFileStore.RelativePath),
        AsperetaConversionPipeline.BuildCombinedAppearanceManifest(
            Paths.IllutiaData, Paths.CompiledEnc, aspBuild.Resources));
    return;
}

if (args.Length >= 2 && args[0] == "aspereta-body")
{
    int bodyId = int.Parse(args[1]);
    string repoRoot = args.Length >= 3
        ? Path.GetFullPath(args[2])
        : Path.GetFullPath(Path.Combine("..", ".."));

    var aspCatalog = AsperetaAnimationCatalog.Load(Paths.AsperetaData, Paths.AsperetaCompiledEnc);
    var aspBuild = AsperetaAnimationResourceBuilder.Build(aspCatalog);

    int outputBodyId = AsperetaSheets.BodyBase + bodyId;
    var target = aspBuild.Resources.FirstOrDefault(r => r.Id == outputBodyId && r.Animations.Count > 0);
    if (target is null)
    {
        Console.WriteLine($"Aspereta body {bodyId}: no resource for output body {outputBodyId}; nothing written");
        foreach (var e in aspBuild.Diagnostics) Console.WriteLine($"  ASPERETA {e}");
        return;
    }

    string resourcesDir = Path.Combine(repoRoot, "Assets", "Resources");
    var heights = AnimationMetadataWriter.MergeHeights(new[]
    {
        AnimationMetadataWriter.LoadHeights(Path.Combine(resourcesDir, "AnimationHeights.txt")),
        target.AnimationHeights,
    });
    var firstFrames = AnimationMetadataWriter.MergeFirstFrames(new[]
    {
        AnimationMetadataWriter.LoadFirstFrames(Path.Combine(resourcesDir, "AnimationToFirstFrame.txt")),
        target.AnimationToFirstFrame,
    });

    var outputs = new List<(string Path, string Content)>
    {
        (Path.Combine(repoRoot, target.RelativeOutputPath),
            SpriteFramesWriter.Build(target.Animations)),
        (Path.Combine(resourcesDir, "AnimationHeights.txt"),
            AnimationMetadataWriter.BuildHeightsText(heights)),
        (Path.Combine(resourcesDir, "AnimationToFirstFrame.txt"),
            AnimationMetadataWriter.BuildFirstFrameText(firstFrames)),
        (Path.Combine(repoRoot, AppearanceManifestFileStore.RelativePath),
            AsperetaConversionPipeline.BuildCombinedAppearanceManifest(
                Paths.IllutiaData, Paths.CompiledEnc, aspBuild.Resources)),
        (Path.Combine(repoRoot, "Assets", "Sprites", ManifestFileStore.AnimationFileName),
            AnimationManifestBuilder.BuildCombined(
                Paths.IllutiaData, Paths.CompiledEnc, aspCatalog, Paths.ItemTileSheets)),
    };

    int written = 0;
    foreach (var (path, content) in outputs)
        written += PublishIfChanged(path, content);

    Console.WriteLine($"Aspereta body {bodyId} -> output body {outputBodyId}: {written} file(s) written, {aspBuild.Resources.Count} Aspereta resources total");
    foreach (var e in aspBuild.Diagnostics) Console.WriteLine($"  ASPERETA {e}");
    return;
}

if (args.Length >= 1 && args[0] == "custom-bodies")
{
    string repoRoot = args.Length >= 2
        ? Path.GetFullPath(args[1])
        : Path.GetFullPath(Path.Combine("..", ".."));

    string customSheetsDir = Path.Combine(repoRoot, "Assets", "Sprites", "sheets");
    CustomAssetSheet.WriteAll(Paths.CustomAssetsDir, customSheetsDir);
    SheetOverride.WriteAll(Paths.SheetOverridesDir, customSheetsDir);
    int written = CustomBody.WriteAll(repoRoot);
    CustomEffect.WriteAll(repoRoot);

    var aspCatalog = AsperetaAnimationCatalog.Load(Paths.AsperetaData, Paths.AsperetaCompiledEnc);
    var aspBuild = AsperetaAnimationResourceBuilder.Build(aspCatalog);
    PublishIfChanged(Path.Combine(repoRoot, AppearanceManifestFileStore.RelativePath),
        AsperetaConversionPipeline.BuildCombinedAppearanceManifest(
            Paths.IllutiaData, Paths.CompiledEnc, aspBuild.Resources));
    ManifestFileStore.WriteCombined(repoRoot,
        () => FrameManifestBuilder.BuildCombined(Paths.IllutiaData, aspCatalog),
        () => AnimationManifestBuilder.BuildCombined(
            Paths.IllutiaData, Paths.CompiledEnc, aspCatalog, Paths.ItemTileSheets));
    Console.WriteLine($"Custom bodies: {written} written -> {repoRoot}");
    return;
}

if (args.Length >= 1 && args[0] == "tiles")
{
    string repoRoot = args.Length >= 2
        ? args[1]
        : Path.GetFullPath(Path.Combine("..", ".."));

    string assetDir = Path.Combine(repoRoot, "Assets", "Sprites");
    var sheets = TileSheetGenerator.Generate(Paths.IllutiaData, Paths.SpriteBundleConfig, Path.Combine(repoRoot, "Assets", "Maps"));
    TileSheetGenerator.Write(assetDir, sheets);
    Console.WriteLine($"Wrote {sheets.Count} tile sheets -> {Path.Combine(assetDir, TileSheetGenerator.OutputFileName)}");
    return;
}

Console.WriteLine("Usage: AssetConverter batch [outDir] | frames <id> | animations [repoRoot] | maps [outDir] | manifest [outPath] | aspereta-mapping [outPath] | aspereta [repoRoot] | aspereta-body <id> [repoRoot] | appearance-manifest [repoRoot] | custom-bodies [repoRoot] | tiles [repoRoot] | all [repoRoot]");
