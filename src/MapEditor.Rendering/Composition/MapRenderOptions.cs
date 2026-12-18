using System.Collections.Generic;
using MapEditor.Core;

namespace MapEditor.Rendering;

public sealed record MapRenderOptions(
    MapLayerVisibility VisibleLayers,
    bool ShowGrid,
    bool ShowBlocked,
    MapTileCoordinate? HoveredTile,
    MapTileCoordinate? SelectedTile,
    MapTileRectangle? SelectionRectangle = null,
    MapTileRectangle? PasteGhost = null,
    BlockPreview? BlockPreview = null,
    IReadOnlyList<GameDataMarkerInput>? SpawnMarkers = null,
    IReadOnlyList<GameDataMarkerInput>? WarpMarkers = null,
    bool PreviewMode = false,
    IReadOnlyList<NpcAppearanceGroup>? NpcPreviews = null,
    bool ShowNames = false,
    IReadOnlyList<LightMarkerInput>? LightMarkers = null,
    NightPreviewOptions? NightPreview = null)
{
    public static MapRenderOptions Default { get; } = new(MapLayerVisibility.All, false, false, null, null);
}

public readonly record struct GameDataMarkerInput(
    int OccurrenceIndex,
    MapTileCoordinate Tile,
    bool Selected,
    string Diagnostic,
    string? Name = null);

public readonly record struct LightMarkerInput(int Index, MapLight Light, bool Selected, bool ShowRing);

public sealed record NightPreviewOptions(IReadOnlyList<MapLight> Lights, double Darkness, uint Tint, double TimeSeconds);

public readonly record struct BlockPreview(MapTileRectangle Rectangle, bool Blocked);

public readonly record struct MapRenderRequest(
    MapDocument Document,
    ViewportTransform Viewport,
    MapRenderOptions Options);
