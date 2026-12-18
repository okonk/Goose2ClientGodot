using System;
using MapEditor.Core;
using Xunit;

namespace MapEditor.Core.Tests;

public class MapLightEditTests
{
    private static MapLight Light(int x, int y, string? group = null) =>
        new(x, y, 112, 230, 0, 0xFFCF80FFu, MapLightFlags.NightOnly, group);

    private static MapEditSession Session(int width = 4, int height = 4, params MapLight[] lights)
    {
        var document = MapDocument.Create(width, height);
        document.Lights.AddRange(lights);
        return new MapEditSession(document);
    }

    [Fact]
    public void AddLight_AppendsAndUndoRedoRoundTrips()
    {
        var session = Session();

        Assert.Equal(0, session.AddLight(Light(10, 20)));
        Assert.Equal(1, session.AddLight(Light(30, 40)));
        Assert.Equal(new[] { Light(10, 20), Light(30, 40) }, session.Document.Lights);
        Assert.True(session.IsDirty);

        Assert.True(session.Undo());
        Assert.Equal(new[] { Light(10, 20) }, session.Document.Lights);
        Assert.True(session.Undo());
        Assert.Empty(session.Document.Lights);
        Assert.False(session.IsDirty);

        Assert.True(session.Redo());
        Assert.True(session.Redo());
        Assert.Equal(new[] { Light(10, 20), Light(30, 40) }, session.Document.Lights);
    }

    [Fact]
    public void UpdateLight_ReplacesAndUndoRestores()
    {
        var session = Session(lights: Light(10, 20));

        Assert.True(session.UpdateLight(0, Light(50, 60, "house3")));
        Assert.Equal(Light(50, 60, "house3"), session.Document.Lights[0]);

        session.Undo();
        Assert.Equal(Light(10, 20), session.Document.Lights[0]);
    }

    [Fact]
    public void UpdateLight_SameValueIsNoOp()
    {
        var session = Session(lights: Light(10, 20));

        Assert.False(session.UpdateLight(0, Light(10, 20)));
        Assert.False(session.CanUndo);
        Assert.False(session.IsDirty);
    }

    [Fact]
    public void RemoveLight_RemovesAndUndoRestoresOrder()
    {
        var session = Session(lights: new[] { Light(1, 1), Light(2, 2), Light(3, 3) });

        Assert.True(session.RemoveLight(1));
        Assert.Equal(new[] { Light(1, 1), Light(3, 3) }, session.Document.Lights);

        session.Undo();
        Assert.Equal(new[] { Light(1, 1), Light(2, 2), Light(3, 3) }, session.Document.Lights);
    }

    [Fact]
    public void ReplaceLights_SameListIsNoOp()
    {
        var session = Session(lights: Light(1, 1));

        Assert.False(session.ReplaceLights(new[] { Light(1, 1) }));
        Assert.True(session.ReplaceLights(Array.Empty<MapLight>()));
        Assert.Empty(session.Document.Lights);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(128, 0)]
    [InlineData(0, 128)]
    public void LightEdits_RejectPositionsOutsideTheMap(int x, int y)
    {
        var session = Session(lights: Light(1, 1));

        Assert.Throws<ArgumentOutOfRangeException>(() => session.AddLight(Light(x, y)));
        Assert.Throws<ArgumentOutOfRangeException>(() => session.UpdateLight(0, Light(x, y)));
        Assert.Throws<ArgumentOutOfRangeException>(() => session.ReplaceLights(new[] { Light(x, y) }));
        Assert.Equal(new[] { Light(1, 1) }, session.Document.Lights);
    }

    [Fact]
    public void LightEdits_AcceptTheLastPixelOfTheMap()
    {
        var session = Session();

        session.AddLight(Light(127, 127));

        Assert.Single(session.Document.Lights);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void UpdateAndRemove_RejectBadIndex(int index)
    {
        var session = Session(lights: Light(1, 1));

        Assert.Throws<ArgumentOutOfRangeException>(() => session.UpdateLight(index, Light(2, 2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => session.RemoveLight(index));
    }

    [Fact]
    public void LightEdits_ThrowDuringStroke()
    {
        var session = Session(lights: Light(1, 1));
        session.BeginStroke(MapEditTool.Pencil, 0, 0);

        Assert.Throws<InvalidOperationException>(() => session.AddLight(Light(2, 2)));
        Assert.Throws<InvalidOperationException>(() => session.UpdateLight(0, Light(2, 2)));
        Assert.Throws<InvalidOperationException>(() => session.RemoveLight(0));
        Assert.Throws<InvalidOperationException>(() => session.ReplaceLights(Array.Empty<MapLight>()));
    }

    [Fact]
    public void LightEdits_AreAccountedInHistory()
    {
        var session = Session();
        long before = session.RetainedHistoryUsedBytes;

        session.AddLight(Light(1, 1));

        Assert.True(session.RetainedHistoryUsedBytes > before);
    }

    [Fact]
    public void ApplyLayerPatch_WithLights_IsOneUndoStep()
    {
        var session = Session(lights: Light(1, 1));
        var patch = new MapTileLayer[MapDocument.LayerCount][];
        patch[0] = new[] { new MapTileLayer(7, 9) };

        Assert.True(session.ApplyLayerPatch(0, 0, 1, 1, patch, new[] { Light(1, 1), Light(5, 5) }));
        Assert.Equal(new MapTileLayer(7, 9), session.Document[0, 0].GetLayer(0));
        Assert.Equal(2, session.Document.Lights.Count);

        Assert.True(session.Undo());
        Assert.Equal(default, session.Document[0, 0].GetLayer(0));
        Assert.Equal(new[] { Light(1, 1) }, session.Document.Lights);
        Assert.False(session.CanUndo);

        Assert.True(session.Redo());
        Assert.Equal(new MapTileLayer(7, 9), session.Document[0, 0].GetLayer(0));
        Assert.Equal(2, session.Document.Lights.Count);
    }

    [Fact]
    public void ApplyLayerPatch_LightsOnlyChange_StillPushes()
    {
        var session = Session(lights: Light(1, 1));
        var patch = new MapTileLayer[MapDocument.LayerCount][];

        Assert.True(session.ApplyLayerPatch(0, 0, 1, 1, patch, Array.Empty<MapLight>()));
        Assert.Empty(session.Document.Lights);

        session.Undo();
        Assert.Single(session.Document.Lights);
    }

    [Fact]
    public void ApplyLayerPatch_UnchangedTilesAndLights_IsNoOp()
    {
        var session = Session(lights: Light(1, 1));
        var patch = new MapTileLayer[MapDocument.LayerCount][];
        patch[0] = new[] { default(MapTileLayer) };

        Assert.False(session.ApplyLayerPatch(0, 0, 1, 1, patch, new[] { Light(1, 1) }));
        Assert.False(session.CanUndo);
    }

    [Fact]
    public void ApplyResize_ShiftsLightsWithTheTiles()
    {
        var session = Session(4, 4, Light(40, 70));

        Assert.True(session.ApplyResize(new MapTileRectangle(1, 2, 4, 4)));

        Assert.Equal(new[] { Light(8, 6) }, session.Document.Lights);

        session.Undo();
        Assert.Equal(new[] { Light(40, 70) }, session.Document.Lights);
        session.Redo();
        Assert.Equal(new[] { Light(8, 6) }, session.Document.Lights);
    }

    [Fact]
    public void ApplyResize_WithLights_ShiftsTilesOnlyOnce()
    {
        var session = Session(4, 4, Light(40, 70));
        session.Document.SetLayer(2, 3, 0, new MapTileLayer(5, 6));

        session.ApplyResize(new MapTileRectangle(1, 2, 4, 4));

        Assert.Equal(new MapTileLayer(5, 6), session.Document[1, 1].GetLayer(0));
    }

    [Fact]
    public void ApplyResize_GrowingLeftMovesLightsRight()
    {
        var session = Session(4, 4, Light(0, 0));

        session.ApplyResize(new MapTileRectangle(-2, -1, 6, 5));

        Assert.Equal(new[] { Light(64, 32) }, session.Document.Lights);
    }

    [Fact]
    public void ApplyResize_CropDropsLightsAndUndoRestoresThem()
    {
        var session = Session(4, 4, Light(10, 10), Light(100, 10), Light(10, 100), Light(63, 63));

        session.ApplyResize(new MapTileRectangle(0, 0, 2, 2));

        Assert.Equal(new[] { Light(10, 10), Light(63, 63) }, session.Document.Lights);

        session.Undo();
        Assert.Equal(new[] { Light(10, 10), Light(100, 10), Light(10, 100), Light(63, 63) }, session.Document.Lights);
    }

    [Fact]
    public void ApplyResize_WithLights_AccountsForThem()
    {
        var plain = Session(4, 4);
        var lit = Session(4, 4, Light(1, 1));

        plain.ApplyResize(new MapTileRectangle(0, 0, 8, 8));
        lit.ApplyResize(new MapTileRectangle(0, 0, 8, 8));

        Assert.True(lit.RetainedHistoryUsedBytes > plain.RetainedHistoryUsedBytes);
    }
}
