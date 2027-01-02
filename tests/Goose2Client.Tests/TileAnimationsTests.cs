using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Goose2Client.Map;
using Xunit;

public class TileAnimationsTests
{
    private const string Json = """
        {"animations":[
          {"sheet":5,"graphic":50,"fps":8,"frames":[[9,1],[9,2],[9,3]]},
          {"sheet":6,"graphic":60,"fps":8,"stagger":true,"frames":[[9,1],[9,2],[9,3]]}]}
        """;

    private static string Sprites([CallerFilePath] string path = "") =>
        Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "Assets", "Sprites");

    [Fact]
    public void Get_ReturnsOnlyAnimatedGraphics()
    {
        var animations = TileAnimations.Parse(Json);

        Assert.Equal(new[] { (9, 1), (9, 2), (9, 3) }, animations.Get(5, 50)!.Frames);
        Assert.Null(animations.Get(5, 51));
        Assert.Null(TileAnimations.None.Get(5, 50));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.13, 1)]
    [InlineData(0.25, 2)]
    [InlineData(0.38, 0)]
    public void FrameAt_LoopsAtTheFrameRate(double seconds, int frame) =>
        Assert.Equal(frame, TileAnimations.Parse(Json).Get(5, 50)!.FrameAt(seconds, 4, 7));

    [Fact]
    public void FrameAt_OnlyStaggeredTilesDifferByPosition()
    {
        var animations = TileAnimations.Parse(Json);

        Assert.Equal(animations.Get(5, 50)!.FrameAt(0, 0, 0), animations.Get(5, 50)!.FrameAt(0, 1, 0));
        Assert.NotEqual(animations.Get(6, 60)!.FrameAt(0, 0, 0), animations.Get(6, 60)!.FrameAt(0, 1, 0));
    }

    [Theory]
    [InlineData("""{"animations":[{"sheet":5,"graphic":50,"fps":8,"frames":[]}]}""")]
    [InlineData("""{"animations":[{"sheet":5,"graphic":50,"fps":0,"frames":[[9,1]]}]}""")]
    public void Parse_RejectsAnimationsThatCannotPlay(string json) =>
        Assert.Throws<FormatException>(() => TileAnimations.Parse(json));

    [Fact]
    public void ShippedAnimations_UseEvenStripsTheSizeOfTheOriginalTile()
    {
        var manifest = SpriteManifest.Load(Path.Combine(Sprites(), "manifest.json"));
        var animations = TileAnimations.Parse(File.ReadAllText(Path.Combine(Sprites(), "tile-animations.json")));
        var tiles = new[] { (20409, 821233), (20441, 713154), (30057, 55) }
            .Concat(new[] { 713107, 713108, 713109, 713117, 713118, 713119 }.Select(g => (20441, g)))
            .Concat(new[] { 8, 9, 10, 18, 19, 20 }.Select(g => (30057, g)));

        foreach (var (sheet, graphic) in tiles)
        {
            Assert.True(manifest.TryGetRect(sheet, graphic, out var original));
            var rects = animations.Get(sheet, graphic)!.Frames
                .Select(f => { Assert.True(manifest.TryGetRect(f.Sheet, f.Graphic, out var r)); return r; }).ToList();
            Assert.Equal(6, rects.Count);
            Assert.Equal((original.W, original.H), (rects[0].W, rects[0].H));
            Assert.True(SpriteCache.IsStrip(rects));
        }
    }
}
