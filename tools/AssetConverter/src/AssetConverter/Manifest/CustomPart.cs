using Goose2.AssetConverter.Adf;
using Goose2.AssetConverter.SpriteFrames;

namespace Goose2.AssetConverter.Manifest;

public sealed class CustomPart
{
    public const int OneHandWalkFrames = 5;
    public const int OneHandAttackFrames = 2;

    public static readonly CustomPart RuneTable = new(AnimationType.Body, 20000, CustomAssetSheet.RuneTableBody, RuneTableClips);

    public static readonly CustomPart RoseSword = new(AnimationType.Hand, 10061, CustomAssetSheet.RoseSwordHand, OneHandWeaponClips);

    public static readonly CustomPart OrangeMonster = new(AnimationType.Hand, 10062, CustomAssetSheet.OrangeMonsterHand, OneHandWeaponClips);
    public static readonly CustomPart TwistedTea = new(AnimationType.Hand, 10063, CustomAssetSheet.TwistedTeaHand, OneHandWeaponClips);

    public const int SparklerIdleFrames = 5;

    public static readonly CustomPart Sparkler = new(AnimationType.Hand, 10064, CustomAssetSheet.SparklerHand, SparklerClips);

    public const float ChristmasTreeFps = 2.5f;

    public const int KrampusAttackFrames = 2;

    public static readonly CustomPart ChristmasTree1 = new(AnimationType.Body, 20001, CustomAssetSheet.ChristmasTree1Body, RuneTableClips, ChristmasTreeFps);
    public static readonly CustomPart ChristmasTree2 = new(AnimationType.Body, 20002, CustomAssetSheet.ChristmasTree2Body, RuneTableClips, ChristmasTreeFps);
    public static readonly CustomPart ChristmasTree3 = new(AnimationType.Body, 20003, CustomAssetSheet.ChristmasTree3Body, RuneTableClips, ChristmasTreeFps);
    public static readonly CustomPart ChristmasTree4 = new(AnimationType.Body, 20004, CustomAssetSheet.ChristmasTree4Body, RuneTableClips, ChristmasTreeFps);
    public static readonly CustomPart ChristmasTree5 = new(AnimationType.Body, 20005, CustomAssetSheet.ChristmasTree5Body, RuneTableClips, ChristmasTreeFps);

    public static readonly CustomPart HouseTree = new(AnimationType.Body, 20006, CustomAssetSheet.HouseTreeBody, RuneTableClips);
    public static readonly CustomPart HouseTreeDamaged = new(AnimationType.Body, 20007, CustomAssetSheet.HouseTreeDamagedBody, RuneTableClips);
    public static readonly CustomPart HouseTreeWrecked = new(AnimationType.Body, 20008, CustomAssetSheet.HouseTreeWreckedBody, RuneTableClips);

    public static readonly CustomPart WantedBoard = new(AnimationType.Body, 20009, CustomAssetSheet.WantedBoardBody, RuneTableClips);

    public static readonly CustomPart Santa = new(AnimationType.Body, 20010, CustomAssetSheet.SantaBody, RuneTableClips);

    public static readonly CustomPart Krampus = new(AnimationType.Body, 20011, CustomAssetSheet.KrampusBody, KrampusClips);

    public static readonly CustomPart KrampusHorns = new(AnimationType.Helm, 10030, CustomAssetSheet.KrampusHornsHelm, part => HumanBodyClips(part, HumanHelmColumns));

    public static readonly CustomPart IllutiaChest10021 = new(AnimationType.Chest, 10029, CustomAssetSheet.IllutiaChest10021, part => HumanBodyClips(part, HumanChestColumns));

    public static readonly IReadOnlyList<CustomPart> All = [RuneTable, RoseSword, ChristmasTree1, ChristmasTree2, ChristmasTree3, ChristmasTree4, ChristmasTree5, HouseTree, HouseTreeDamaged, HouseTreeWrecked, WantedBoard, Santa, Krampus, KrampusHorns, IllutiaChest10021, OrangeMonster, TwistedTea, Sparkler];

    private static readonly string[] BodyClipBases = ["idle", "idle-no-equip", "idle-equip", "walk", "walk-no-equip", "walk-equip"];

    private static readonly (string[] Clips, int Frames)[] HumanHelmColumns =
    [
        (["idle", "idle-no-equip", "idle-equip"], 1),
        (["walk", "walk-no-equip", "walk-equip"], 5),
        (["attack", "attack-no-equip"], 2),
        (["attack-1hand"], 2),
        (["attack-staff"], 2),
        (["attack-2hand"], 2),
        (["attack-bow"], 2),
        (["cast"], 3),
        (["kneel"], 1),
        (["death"], 1),
        (["mounted-idle"], 1),
        (["mounted-walk"], 5),
    ];

    private static readonly (string[] Clips, int Frames)[] HumanChestColumns =
    [
        (["idle", "idle-no-equip"], 1),
        (["idle-equip"], 1),
        (["walk", "walk-no-equip"], 5),
        (["walk-equip"], 5),
        .. HumanHelmColumns[2..],
    ];

    private readonly Func<CustomPart, IEnumerable<(string Clip, AnimationDirection Direction, int[] Graphics)>> _clips;

    private CustomPart(AnimationType type, int id, CustomAssetSheet sheet,
        Func<CustomPart, IEnumerable<(string Clip, AnimationDirection Direction, int[] Graphics)>> clips, float fps = 8f)
    {
        Type = type;
        Id = id;
        Sheet = sheet;
        _clips = clips;
        Fps = fps;
    }

    public AnimationType Type { get; }
    public int Id { get; }
    public CustomAssetSheet Sheet { get; }
    public float Fps { get; }

    private static IEnumerable<(string, AnimationDirection, int[])> RuneTableClips(CustomPart part)
    {
        int[] all = Enumerable.Range(1, part.Sheet.GraphicCount).ToArray();
        foreach (string clip in BodyClipBases)
            foreach (AnimationDirection direction in Enum.GetValues<AnimationDirection>())
                yield return (clip, direction, all);
    }

    private static IEnumerable<(string, AnimationDirection, int[])> OneHandWeaponClips(CustomPart part)
    {
        foreach (AnimationDirection direction in Enum.GetValues<AnimationDirection>())
        {
            int first = (int)direction * part.Sheet.Columns + 1;
            yield return ("walk-equip", direction, Enumerable.Range(first, OneHandWalkFrames).ToArray());
            yield return ("idle-equip", direction, [first]);
            yield return ("attack-1hand", direction, Enumerable.Range(first + OneHandWalkFrames, OneHandAttackFrames).ToArray());
        }
    }

    private static IEnumerable<(string, AnimationDirection, int[])> SparklerClips(CustomPart part)
    {
        foreach (AnimationDirection direction in Enum.GetValues<AnimationDirection>())
        {
            int first = (int)direction * part.Sheet.Columns + 1;
            int step = first + SparklerIdleFrames;
            // The body's walk clip opens on its standing frame, so the sparkler's does too.
            yield return ("walk-equip", direction, [first, .. Enumerable.Range(step, OneHandWalkFrames - 1)]);
            yield return ("idle-equip", direction, Enumerable.Range(first, SparklerIdleFrames).ToArray());
            yield return ("attack-1hand", direction, Enumerable.Range(step + OneHandWalkFrames - 1, OneHandAttackFrames).ToArray());
        }
    }

    private static IEnumerable<(string, AnimationDirection, int[])> KrampusClips(CustomPart part)
    {
        foreach (AnimationDirection direction in Enum.GetValues<AnimationDirection>())
        {
            int first = (int)direction * part.Sheet.Columns + 1;
            int walkFrames = direction is AnimationDirection.Down or AnimationDirection.Up ? 6 : 5;
            int[] walk = Enumerable.Range(first + 1, walkFrames).ToArray();
            foreach (string clip in BodyClipBases)
                yield return (clip, direction, clip.StartsWith("idle") ? [first] : walk);
            yield return ("attack", direction, Enumerable.Range(first + 7, KrampusAttackFrames).ToArray());
        }
    }

    private static IEnumerable<(string, AnimationDirection, int[])> HumanBodyClips(CustomPart part, (string[] Clips, int Frames)[] columns)
    {
        foreach (AnimationDirection direction in Enum.GetValues<AnimationDirection>())
        {
            int graphic = (int)direction * part.Sheet.Columns + 1;
            foreach ((string[] clips, int frames) in columns)
            {
                int[] graphics = Enumerable.Range(graphic, frames).ToArray();
                foreach (string clip in clips)
                    yield return (clip, direction, graphics);
                graphic += frames;
            }
        }
    }

    public static IReadOnlyList<CompiledSpriteFramesResource> BuildResources() =>
        All.Select(p => p.BuildResource()).ToList();

    public CompiledSpriteFramesResource BuildResource()
    {
        string texturePath = $"res://Assets/Sprites/sheets/{Sheet.SheetNumber}.png";
        var animations = _clips(this)
            .Select(c => new SpriteFramesAnimationSpec(
                $"{c.Clip}-{AnimationNaming.DirectionName(c.Direction)}",
                c.Graphics.Select(g => new SpriteFrameSpec(Sheet.SheetNumber, texturePath, Sheet.CreateFrame(g))).ToList(),
                Speed: Fps))
            .ToList();

        string key = $"{Type}-{Id}";
        var heights = animations.ToDictionary(a => $"{key}-{a.Name}", _ => Sheet.CellHeight);
        var first = Sheet.CreateFrame(1);
        var firstFrames = new Dictionary<string, AnimationFrameInfo>
        {
            [key] = new(Sheet.SheetNumber, first.Index, first.W, first.H),
        };

        return new CompiledSpriteFramesResource(
            Type,
            Id,
            AnimationNaming.ResourceRelativePath(Type, Id),
            animations,
            firstFrames,
            heights,
            Array.Empty<string>());
    }

    public static int WriteAll(string outRoot)
    {
        var resources = BuildResources();
        foreach (var resource in resources)
        {
            string fullPath = Path.Combine(outRoot, resource.RelativeOutputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            File.WriteAllText(fullPath, SpriteFramesWriter.Build(resource.Animations));
        }

        string resourcesDir = Path.Combine(outRoot, "Assets", "Resources");
        var heights = AnimationMetadataWriter.LoadHeights(Path.Combine(resourcesDir, "AnimationHeights.txt"));
        var firstFrames = AnimationMetadataWriter.LoadFirstFrames(Path.Combine(resourcesDir, "AnimationToFirstFrame.txt"));
        foreach (var resource in resources)
        {
            foreach (var (name, height) in resource.AnimationHeights)
                heights[name] = height;
            foreach (var (name, info) in resource.AnimationToFirstFrame)
                firstFrames[name] = info;
        }
        AnimationMetadataWriter.Write(resourcesDir, firstFrames, heights);
        return resources.Count;
    }

    public static void AddManifestSheets(
        SortedDictionary<int, AnimationManifestSheet> sheets,
        Dictionary<int, List<(string Name, int? Id)>> categories)
    {
        foreach (var part in All)
        {
            if (!sheets.TryAdd(part.Sheet.SheetNumber, new AnimationManifestSheet()))
                throw new InvalidDataException($"Custom {part.Type} sheet {part.Sheet.SheetNumber} conflicts with a source sheet.");
            categories[part.Sheet.SheetNumber] = [(part.Type.ToString(), part.Id)];
        }
    }
}
