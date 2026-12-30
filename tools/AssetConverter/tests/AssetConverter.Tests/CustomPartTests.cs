using System.Text.Json;
using Goose2.AssetConverter.Adf;
using Goose2.AssetConverter.Manifest;
using Goose2.AssetConverter.SpriteFrames;
using Xunit;

namespace AssetConverter.Tests;

public class CustomPartTests
{
    [Fact]
    public void Parts_HaveUniqueIdsPerType()
    {
        Assert.Equal((AnimationType.Body, 20000, 30016), (CustomPart.RuneTable.Type, CustomPart.RuneTable.Id, CustomPart.RuneTable.Sheet.SheetNumber));
        Assert.Equal((AnimationType.Hand, 10061, 30027), (CustomPart.RoseSword.Type, CustomPart.RoseSword.Id, CustomPart.RoseSword.Sheet.SheetNumber));
        Assert.Equal(CustomPart.All.Count, CustomPart.All.Select(p => (p.Type, p.Id)).Distinct().Count());
    }

    [Fact]
    public void ChristmasTrees_AreBodies20001To20005LoopingEveryFrameSlowly()
    {
        CustomPart[] trees = [CustomPart.ChristmasTree1, CustomPart.ChristmasTree2, CustomPart.ChristmasTree3, CustomPart.ChristmasTree4, CustomPart.ChristmasTree5];
        for (int stage = 1; stage <= trees.Length; stage++)
        {
            var resource = trees[stage - 1].BuildResource();
            int frames = stage == 1 ? 1 : 3;
            Assert.Equal((AnimationType.Body, 20000 + stage, 30035 + stage), (resource.Type, resource.Id, trees[stage - 1].Sheet.SheetNumber));
            var idle = Assert.Single(resource.Animations, a => a.Name == "idle-down");
            Assert.Equal(Enumerable.Range(1, frames), idle.Frames.Select(f => f.Frame.Index));
            Assert.Equal(CustomPart.ChristmasTreeFps, idle.Speed);
        }
        Assert.Equal(8f, Assert.Single(CustomPart.RuneTable.BuildResource().Animations, a => a.Name == "idle-down").Speed);
    }

    [Fact]
    public void HouseTrees_AreSingleFrameBodies20006To20008On64x64Sheets()
    {
        CustomPart[] trees = [CustomPart.HouseTree, CustomPart.HouseTreeDamaged, CustomPart.HouseTreeWrecked];
        for (int i = 0; i < trees.Length; i++)
        {
            var resource = trees[i].BuildResource();
            Assert.Equal((AnimationType.Body, 20006 + i, 30042 + i), (resource.Type, resource.Id, trees[i].Sheet.SheetNumber));
            var idle = Assert.Single(resource.Animations, a => a.Name == "idle-down");
            var frame = Assert.Single(idle.Frames).Frame;
            Assert.Equal((64, 64), (frame.W, frame.H));
        }
    }

    [Fact]
    public void WantedBoard_IsSingleFrameBody20009On64x80Sheet()
    {
        var resource = CustomPart.WantedBoard.BuildResource();
        Assert.Equal((AnimationType.Body, 20009, 30045), (resource.Type, resource.Id, CustomPart.WantedBoard.Sheet.SheetNumber));
        var frame = Assert.Single(Assert.Single(resource.Animations, a => a.Name == "idle-down").Frames).Frame;
        Assert.Equal((64, 80), (frame.W, frame.H));
    }

    [Fact]
    public void Santa_IsSingleFrameBody20010On64x64Sheet()
    {
        var resource = CustomPart.Santa.BuildResource();
        Assert.Equal((AnimationType.Body, 20010, 30046), (resource.Type, resource.Id, CustomPart.Santa.Sheet.SheetNumber));
        var frame = Assert.Single(Assert.Single(resource.Animations, a => a.Name == "idle-down").Frames).Frame;
        Assert.Equal((64, 64), (frame.W, frame.H));
    }

    [Fact]
    public void Krampus_BuildsIdleWalkAndAttackClipsFromSheetRows()
    {
        var resource = CustomPart.Krampus.BuildResource();
        Assert.Equal((AnimationType.Body, 20011, 30048), (resource.Type, resource.Id, CustomPart.Krampus.Sheet.SheetNumber));
        Assert.Equal(28, resource.Animations.Count);

        int[] Indexes(string name) => Assert.Single(resource.Animations, a => a.Name == name).Frames.Select(f => f.Frame.Index).ToArray();
        Assert.Equal([10], Indexes("idle-down"));
        Assert.Equal([10], Indexes("idle-no-equip-down"));
        Assert.Equal([11, 12, 13, 14, 15, 16], Indexes("walk-down"));
        Assert.Equal([2, 3, 4, 5, 6], Indexes("walk-equip-left"));
        Assert.Equal([26, 27], Indexes("attack-right"));
        Assert.Equal([35, 36], Indexes("attack-up"));
    }

    [Fact]
    public void KrampusHorns_BuildsEveryHumanBodyClipFromSheetRows()
    {
        var resource = CustomPart.KrampusHorns.BuildResource();
        Assert.Equal((AnimationType.Helm, 10030, 30050), (resource.Type, resource.Id, CustomPart.KrampusHorns.Sheet.SheetNumber));
        Assert.Equal(68, resource.Animations.Count);

        int[] Indexes(string name) => Assert.Single(resource.Animations, a => a.Name == name).Frames.Select(f => f.Frame.Index).ToArray();
        Assert.Equal([1], Indexes("idle-left"));
        Assert.Equal([28], Indexes("idle-equip-down"));
        Assert.Equal([29, 30, 31, 32, 33], Indexes("walk-no-equip-down"));
        Assert.Equal([61, 62], Indexes("attack-right"));
        Assert.Equal([98, 99, 100], Indexes("cast-up"));
        Assert.Equal([48], Indexes("death-down"));
        Assert.Equal([104, 105, 106, 107, 108], Indexes("mounted-walk-up"));
    }

    [Fact]
    public void IllutiaChest10021_SeparatesEquipClipsFromNoEquip()
    {
        var resource = CustomPart.IllutiaChest10021.BuildResource();
        Assert.Equal((AnimationType.Chest, 10029, 30051), (resource.Type, resource.Id, CustomPart.IllutiaChest10021.Sheet.SheetNumber));
        Assert.Equal(68, resource.Animations.Count);

        int[] Indexes(string name) => Assert.Single(resource.Animations, a => a.Name == name).Frames.Select(f => f.Frame.Index).ToArray();
        Assert.Equal([34], Indexes("idle-down"));
        Assert.Equal([35], Indexes("idle-equip-down"));
        Assert.Equal([36, 37, 38, 39, 40], Indexes("walk-no-equip-down"));
        Assert.Equal([41, 42, 43, 44, 45], Indexes("walk-equip-down"));
        Assert.Equal([79, 80], Indexes("attack-right"));
        Assert.Equal([128, 129, 130, 131, 132], Indexes("mounted-walk-up"));
    }

    [Fact]
    public void RoseSword_BuildsOneHandWeaponClipsFromSheetRows()
    {
        var resource = CustomPart.RoseSword.BuildResource();

        Assert.Equal(AnimationType.Hand, resource.Type);
        Assert.Equal("Assets/Sprites/Hands/10061/animations.tres", resource.RelativeOutputPath);
        Assert.Equal(12, resource.Animations.Count);
        string[] dirs = ["left", "down", "right", "up"];
        for (int row = 0; row < dirs.Length; row++)
        {
            int y = row * 72;
            var walk = Assert.Single(resource.Animations, a => a.Name == $"walk-equip-{dirs[row]}");
            Assert.Equal(new[] { 0, 72, 144, 216, 288 }, walk.Frames.Select(f => f.Frame.X));
            var idle = Assert.Single(resource.Animations, a => a.Name == $"idle-equip-{dirs[row]}");
            Assert.Equal(1 + row * 7, Assert.Single(idle.Frames).Frame.Index);
            var attack = Assert.Single(resource.Animations, a => a.Name == $"attack-1hand-{dirs[row]}");
            Assert.Equal(new[] { 360, 432 }, attack.Frames.Select(f => f.Frame.X));
            Assert.All(walk.Frames.Concat(attack.Frames), f => Assert.Equal((y, 72, 72), (f.Frame.Y, f.Frame.W, f.Frame.H)));
            Assert.Equal(72, resource.AnimationHeights[$"Hand-10061-attack-1hand-{dirs[row]}"]);
        }
        Assert.Equal(new AnimationFrameInfo(30027, 1, 72, 72), resource.AnimationToFirstFrame["Hand-10061"]);
    }

    [Fact]
    public void Drinks_AreOneHandWeapons10062And10063()
    {
        foreach (var (part, id, sheet, w, h) in new[] { (CustomPart.OrangeMonster, 10062, 30052, 88, 88), (CustomPart.TwistedTea, 10063, 30053, 72, 92) })
        {
            var resource = part.BuildResource();
            Assert.Equal((AnimationType.Hand, id, sheet), (resource.Type, resource.Id, part.Sheet.SheetNumber));
            Assert.Equal(12, resource.Animations.Count);
            Assert.All(resource.Animations.SelectMany(a => a.Frames), f => Assert.Equal((w, h), (f.Frame.W, f.Frame.H)));
            Assert.Equal([8, 9, 10, 11, 12], Assert.Single(resource.Animations, a => a.Name == "walk-equip-down").Frames.Select(f => f.Frame.Index));
        }
    }

    [Fact]
    public void Sparkler_AnimatesIdleAndStartsWalkOnStandingFrame()
    {
        var resource = CustomPart.Sparkler.BuildResource();
        Assert.Equal((AnimationType.Hand, 10064, 30054), (resource.Type, resource.Id, CustomPart.Sparkler.Sheet.SheetNumber));
        Assert.Equal(12, resource.Animations.Count);

        int[] Indexes(string name) => Assert.Single(resource.Animations, a => a.Name == name).Frames.Select(f => f.Frame.Index).ToArray();
        Assert.Equal([12, 13, 14, 15, 16], Indexes("idle-equip-down"));
        Assert.Equal([12, 17, 18, 19, 20], Indexes("walk-equip-down"));
        Assert.Equal([21, 22], Indexes("attack-1hand-down"));
        Assert.Equal([43, 44], Indexes("attack-1hand-up"));
    }

    [Fact]
    public void BuildResource_LoopsEveryFrameInEveryIdleAndWalkClip()
    {
        var resource = CustomPart.RuneTable.BuildResource();

        Assert.Equal(AnimationType.Body, resource.Type);
        Assert.Equal("Assets/Sprites/Bodies/20000/animations.tres", resource.RelativeOutputPath);
        foreach (string clip in new[] { "idle", "idle-no-equip", "idle-equip", "walk", "walk-no-equip", "walk-equip" })
            foreach (string dir in new[] { "down", "up", "left", "right" })
            {
                var anim = Assert.Single(resource.Animations, a => a.Name == $"{clip}-{dir}");
                Assert.True(anim.Loop);
                Assert.Equal(Enumerable.Range(1, 8), anim.Frames.Select(f => f.Frame.Index));
                Assert.Equal(Enumerable.Range(0, 8).Select(i => i * 64), anim.Frames.Select(f => f.Frame.X));
                Assert.All(anim.Frames, f =>
                {
                    Assert.Equal(30016, f.SheetNumber);
                    Assert.Equal("res://Assets/Sprites/sheets/30016.png", f.TexturePath);
                    Assert.Equal((0, 64, 48), (f.Frame.Y, f.Frame.W, f.Frame.H));
                });
                Assert.Equal(48, resource.AnimationHeights[$"Body-20000-{clip}-{dir}"]);
            }
        Assert.Equal(new AnimationFrameInfo(30016, 1, 64, 48), resource.AnimationToFirstFrame["Body-20000"]);
    }

    [Fact]
    public void AppearanceManifest_ReferencesCustomSheetGraphicWithoutAsperetaOffset()
    {
        using var json = JsonDocument.Parse(AppearanceManifestBuilder.Build(CustomPart.BuildResources()));
        var body = json.RootElement.GetProperty("parts").GetProperty("Body").GetProperty("20000");

        foreach (string variant in new[] { "noEquip", "equip", "noEquipUp", "equipUp", "noEquipRight", "equipRight", "noEquipLeft", "equipLeft" })
            Assert.Equal(new[] { 30016, 1 }, body.GetProperty(variant).EnumerateArray().Select(x => x.GetInt32()));
    }

    [Fact]
    public void WriteAll_WritesSpriteFramesAndOverridesStaleMetadata()
    {
        string root = Path.Combine(Path.GetTempPath(), $"custom-body-{Guid.NewGuid():N}");
        string resources = Path.Combine(root, "Assets", "Resources");
        Directory.CreateDirectory(resources);

        try
        {
            File.WriteAllText(Path.Combine(resources, "AnimationHeights.txt"), "Body-1-idle-down,72\nBody-20000-idle-down,64\n");
            File.WriteAllText(Path.Combine(resources, "AnimationToFirstFrame.txt"), "Body-20000,30016,1,32,32\n");

            Assert.Equal(CustomPart.All.Count, CustomPart.WriteAll(root));

            string tres = File.ReadAllText(Path.Combine(root, "Assets", "Sprites", "Bodies", "20000", "animations.tres"));
            Assert.Contains("path=\"res://Assets/Sprites/sheets/30016.png\"", tres);
            Assert.Contains("region = Rect2(448, 0, 64, 48)", tres);
            Assert.Contains("\"name\": &\"idle-down\"", tres);

            string[] heights = File.ReadAllLines(Path.Combine(resources, "AnimationHeights.txt"));
            Assert.Contains("Body-1-idle-down,72", heights);
            Assert.Contains("Body-20000-idle-down,48", heights);
            Assert.DoesNotContain("Body-20000-idle-down,64", heights);
            Assert.Contains("Body-20000,30016,1,64,48", File.ReadAllLines(Path.Combine(resources, "AnimationToFirstFrame.txt")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void AnimationManifest_TagsPartSheetsWithTheirCategory()
    {
        var sheets = new SortedDictionary<int, AnimationManifestSheet>();
        var categories = new Dictionary<int, List<(string Name, int? Id)>>();

        CustomPart.AddManifestSheets(sheets, categories);

        Assert.True(sheets.ContainsKey(30016));
        Assert.Equal(new[] { ("Body", (int?)20000) }, categories[30016]);
        Assert.Equal(new[] { ("Hand", (int?)10061) }, categories[30027]);
        Assert.Throws<InvalidDataException>(() => CustomPart.AddManifestSheets(sheets, categories));
    }
}
