using System;
using System.Linq;
using MapEditor.Core;
using MapEditor.Rendering;
using MapEditor.Rendering.Tests.Fakes;
using Xunit;

namespace MapEditor.Rendering.Tests.Lighting;

public class LightRenderingTests
{
    private static MapLight Light(int x, int y, ushort radius = 50) =>
        new(x, y, radius, 255, 0, 0xFF9A40FFu, MapLightFlags.NightOnly, null);

    private static MapRenderer Renderer() =>
        new(new SpriteAssetCache("test-assets", SpriteManifest.Parse("{\"tileSize\":32,\"sheets\":{\"1\":{\"1\":[0,0,32,32]}}}"), new FakeSpriteSheetLoader()));

    private static ViewportTransform Viewport(double width, double height, double originX = 0, double originY = 0) =>
        new(new RenderSize(width, height), new RenderPoint(originX, originY), MapZoom.Percent100);

    private static object[] Render(MapRenderOptions options, ViewportTransform viewport, MapDocument? document = null)
    {
        document ??= MapDocument.Create(8, 8);
        RecordingMapDrawSink sink = new();
        Renderer().Render(new MapRenderRequest(document, viewport, options), sink);
        return sink.Calls.ToArray();
    }

    [Fact]
    public void LightMarkers_AreDrawnInScreenSpaceWithColourSelectionAndRing()
    {
        MapRenderOptions options = MapRenderOptions.Default with
        {
            LightMarkers = new[]
            {
                new LightMarkerInput(0, Light(40, 20), Selected: true, ShowRing: true),
                new LightMarkerInput(1, Light(60, 30), Selected: false, ShowRing: false),
            }
        };

        var markers = Render(options, Viewport(256, 256, 8, 4)).OfType<LightMarkerDrawOperation>().ToArray();

        Assert.Equal(2, markers.Length);
        Assert.Equal(new LightMarkerDrawOperation(0, new RenderPoint(32, 16), new RenderColor(0xFF, 0x9A, 0x40, 0xFF), true, 50), markers[0]);
        Assert.Equal(1, markers[1].Index);
        Assert.False(markers[1].Selected);
        Assert.Null(markers[1].RingRadius);
    }

    [Fact]
    public void LightMarkers_OutsideTheViewportAreCulledUnlessTheirRingShows()
    {
        MapRenderOptions options = MapRenderOptions.Default with
        {
            LightMarkers = new[]
            {
                new LightMarkerInput(0, Light(200, 10), false, false),
                new LightMarkerInput(1, Light(200, 10, 120), false, true),
            }
        };

        var markers = Render(options, Viewport(100, 100), MapDocument.Create(10, 10)).OfType<LightMarkerDrawOperation>().ToArray();

        Assert.Equal(1, Assert.Single(markers).Index);
    }

    [Fact]
    public void LightMarkers_DrawAfterGameDataMarkersAndBeforeTheSelectedTile()
    {
        MapRenderOptions options = new(
            MapLayerVisibility.All, false, false, null, new MapTileCoordinate(0, 0),
            WarpMarkers: new[] { new GameDataMarkerInput(0, new MapTileCoordinate(1, 1), false, "warp") },
            LightMarkers: new[] { new LightMarkerInput(0, Light(10, 10), false, false) });

        object[] calls = Render(options, Viewport(256, 256));

        int warp = Array.FindIndex(calls, c => c is GameDataMarkerDrawOperation);
        int light = Array.FindIndex(calls, c => c is LightMarkerDrawOperation);
        int selected = Array.FindIndex(calls, c => c is CellOverlayDrawOperation { Kind: CellOverlayKind.Selected });
        Assert.True(warp >= 0 && warp < light && light < selected);
    }

    [Fact]
    public void NightPreview_DrawsOneLightMapAfterTilesAndBeforeOverlays()
    {
        MapDocument document = MapDocument.Create(8, 8);
        document.SetLayer(0, 0, 4, new MapTileLayer(1, 1));
        document.SetFlags(1, 1, MapDocument.BlockedFlag);
        MapRenderOptions options = new(
            MapLayerVisibility.All, true, true, null, null,
            NightPreview: new NightPreviewOptions(new[] { Light(40, 40) }, 0.7, 0x090909FFu, 0));

        object[] calls = Render(options, Viewport(200, 100), document);

        int map = Array.FindIndex(calls, c => c is LightMapDrawOperation);
        Assert.Equal(1, calls.Count(c => c is LightMapDrawOperation));
        Assert.True(map > Array.FindIndex(calls, c => c is SpriteDrawOperation));
        Assert.True(map < Array.FindIndex(calls, c => c is CellOverlayDrawOperation { Kind: CellOverlayKind.Blocked }));
        Assert.True(map < Array.FindIndex(calls, c => c is GridLineDrawOperation));

        var op = (LightMapDrawOperation)calls[map];
        Assert.Equal(new RenderRect(0, 0, 200, 100), op.Destination);
        Assert.Equal((50, 25), (op.Width, op.Height));
        Assert.Equal(50 * 25, op.Pixels.Length);
    }

    [Fact]
    public void NoNightPreview_DrawsNoLightMap()
    {
        Assert.DoesNotContain(Render(MapRenderOptions.Default, Viewport(64, 64)), c => c is LightMapDrawOperation);
    }
}
