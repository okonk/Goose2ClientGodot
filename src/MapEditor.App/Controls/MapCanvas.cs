using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Rendering;
using Avalonia.Threading;
using MapEditor.App.Rendering;
using MapEditor.App.ViewModels;
using MapEditor.Core;
using MapEditor.GameData.Rows;
using MapEditor.Rendering;

namespace MapEditor.App.Controls;

internal sealed class MapCanvas : Control, ICustomHitTest
{
    private readonly MapDocumentViewModel _viewModel;
    private readonly AssetContextController _assets;
    private ViewportTransform _viewport = new(new RenderSize(1, 1), new RenderPoint(0, 0), MapZoom.Percent100);
    private bool _stroking;
    private bool _eyedropperStroke;
    private bool _terrainStroke;
    private bool _panning;
    private bool _spaceDown;
    private RectDrag? _rectDrag;
    private MarkerDrag? _markerDrag;
    private LightDrag? _lightDrag;
    private readonly LightMapSurface _lightMapSurface = new();
    private IPointer? _capturedPointer;
    private Point _lastPanPosition;
    private Window? _hoverWindow;
    private IDisposable? _terrainCancellation;
    private bool _disposed;

    private readonly record struct MarkerDrag(GameDataMarkerKind Kind, int Index, MapTileCoordinate Current);

    private enum LightDragMode
    {
        New,
        Move,
        Resize
    }

    private readonly record struct LightDrag(LightDragMode Mode, int Index, int X, int Y, int Radius, double GrabX, double GrabY);

    private DispatcherTimer? _flickerTimer;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private Cursor? _lightCursorPlace;
    private Cursor? _lightCursorMove;
    private Cursor? _lightCursorResize;

    private const double LightHitScreenRadius = 8;
    private const double LightRingScreenTolerance = 5;

    public MapCanvas(MapDocumentViewModel viewModel, AssetContextController assets)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _assets = assets ?? throw new ArgumentNullException(nameof(assets));
        Focusable = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        _terrainCancellation = _assets.RegisterTerrainGestureCancellation(CancelTerrainGesture);
        _viewModel.CanvasInvalidated += OnCanvasInvalidated;
        _viewModel.GameData?.Changed += OnGameDataChanged;
        SizeChanged += OnSizeChanged;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _flickerTimer?.Stop();
        FinishInteraction(commit: false);
        _terrainCancellation?.Dispose();
        _viewModel.CanvasInvalidated -= OnCanvasInvalidated;
        if (_viewModel.GameData is { } gameData)
        {
            gameData.Changed -= OnGameDataChanged;
        }

        if (_hoverWindow is { } window)
        {
            window.PointerMoved -= OnWindowPointerMoved;
            _hoverWindow = null;
        }
    }

    internal ViewportTransform Viewport => _viewport;

    bool ICustomHitTest.HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    public void FinishInteraction(bool commit)
    {
        if (_viewModel.Session.HasActiveStroke)
        {
            if (commit)
            {
                _viewModel.CompleteStroke();
            }
            else
            {
                _viewModel.CancelStroke();
                if (_eyedropperStroke)
                {
                    _viewModel.SyncPaletteToBrush();
                }
            }
        }

        _stroking = false;
        _eyedropperStroke = false;
        _terrainStroke = false;
        _panning = false;
        _spaceDown = false;
        if (_rectDrag is not null)
        {
            if (commit)
            {
                CommitRectDrag();
            }
            else
            {
                CancelRectDrag();
            }
        }

        if (_markerDrag is not null)
        {
            if (commit)
            {
                CommitMarkerDrag();
            }
            else
            {
                CancelMarkerDrag();
            }
        }

        if (_lightDrag is not null)
        {
            if (commit)
            {
                CommitLightDrag();
            }
            else
            {
                CancelLightDrag();
            }
        }

        _capturedPointer?.Capture(null);
        _capturedPointer = null;
        _viewModel.CancelPasteMode();
        _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
    }

    public void FinishInteractionForRootSwap()
    {
        if (_terrainStroke)
        {
            CancelTerrainGesture();
            return;
        }

        FinishInteraction(commit: true);
    }

    internal void ZoomStep(bool zoomIn)
    {
        MapZoom next = zoomIn ? MapZoomLevels.ZoomIn(_viewport.Zoom) : MapZoomLevels.ZoomOut(_viewport.Zoom);
        if (next != _viewport.Zoom)
        {
            Point center = new(Bounds.Width / 2, Bounds.Height / 2);
            _viewport = _viewport.ZoomAt(next, new RenderPoint(center.X, center.Y));
            _viewModel.ZoomPercent = (int)next;
            Invalidate();
        }
    }

    internal void RenderMap(IMapDrawTarget target)
    {
        AssetContext context = _assets.Current;
        using IDisposable clip = target.PushClip(new Rect(Bounds.Size));
        context.Renderer.Render(BuildRenderRequest(), new AvaloniaMapDrawSink(target, context.TintCache, _lightMapSurface));
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        RenderMap(new DrawingContextMapDrawTarget(context));
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        _viewport = new ViewportTransform(new RenderSize(Bounds.Width, Bounds.Height), _viewport.WorldOrigin, _viewport.Zoom);
        Invalidate();
    }

    internal int InvalidationCount { get; private set; }

    private void Invalidate()
    {
        InvalidationCount++;
        InvalidateVisual();
    }

    internal bool IsGestureActive => _stroking || _terrainStroke || _panning || _rectDrag is not null || _markerDrag is not null || _lightDrag is not null;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsGestureActive)
        {
            e.Handled = true;
            return;
        }

        PointerPoint point = e.GetCurrentPoint(this);
        PointerPointProperties properties = point.Properties;
        if (properties.IsLeftButtonPressed)
        {
            if (_spaceDown)
            {
                BeginPan(point.Position);
            }
            else if (_viewModel.PasteKind == EditorClipboardKind.Light)
            {
                RenderPoint world = WorldAt(point.Position);
                if (InsideMap(world))
                {
                    (int x, int y) = PlaceLight(world, e.KeyModifiers);
                    _viewModel.PasteLightAt(x, y);
                }
                else
                {
                    _viewModel.CancelPasteMode();
                }

                e.Handled = true;
            }
            else if (_viewModel.PasteMode)
            {
                MapTileCoordinate? tile = TileAt(point.Position);
                if (tile is { } target)
                {
                    _viewModel.ApplyPasteAt(target.X, target.Y);
                }
                else
                {
                    _viewModel.CancelPasteMode();
                }

                e.Handled = true;
            }
            else
            {
                BeginToolPress(point.Position, e.KeyModifiers);
            }
        }
        else if (properties.IsMiddleButtonPressed)
        {
            BeginPan(point.Position);
        }

        if (IsGestureActive)
        {
            _capturedPointer = e.Pointer;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (VisualRoot is Window window && !ReferenceEquals(_hoverWindow, window))
        {
            _hoverWindow = window;
            window.PointerMoved += OnWindowPointerMoved;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_hoverWindow is { } window)
        {
            window.PointerMoved -= OnWindowPointerMoved;
            _hoverWindow = null;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        PointerPoint point = e.GetCurrentPoint(this);
        Point position = point.Position;
        UpdateHover(position);

        if (_panning)
        {
            _viewport = _viewport.PanByScreenDelta(new RenderPoint(position.X - _lastPanPosition.X, position.Y - _lastPanPosition.Y));
            _lastPanPosition = position;
            Invalidate();
            return;
        }

        if (_rectDrag is { } drag)
        {
            MapEditSession session = _viewModel.Session;
            MapTileCoordinate current = _viewport.ScreenToTile(new RenderPoint(position.X, position.Y));
            int x = Math.Clamp(current.X, 0, session.Document.Width - 1);
            int y = Math.Clamp(current.Y, 0, session.Document.Height - 1);
            MapTileCoordinate origin = drag.Origin;
            MapTileRectangle rect = new(
                Math.Min(origin.X, x),
                Math.Min(origin.Y, y),
                Math.Abs(x - origin.X) + 1,
                Math.Abs(y - origin.Y) + 1);
            if (drag.Purpose == RectDragPurpose.Select)
            {
                _viewModel.SelectionRectangle = rect;
            }

            _rectDrag = drag with { Current = rect };
            Invalidate();
            return;
        }

        if (_lightDrag is not null)
        {
            UpdateLightDrag(position, e.KeyModifiers);
            return;
        }

        if (_markerDrag is { } markerDrag)
        {
            if (TileAt(position) is { } markerTile)
            {
                _markerDrag = markerDrag with { Current = markerTile };
                Invalidate();
            }

            return;
        }

        if (_stroking || _terrainStroke)
        {
            MapTileCoordinate? tile = TileAt(position);
            if (tile is { } target)
            {
                if (_stroking)
                {
                    MapEditSession session = _viewModel.Session;
                    session.ContinueStroke(target.X, target.Y);
                    if (_eyedropperStroke)
                    {
                        _viewModel.SyncPaletteToBrush();
                    }
                }
                else
                {
                    TerrainEditResult result = _viewModel.Session.ContinueTerrainStroke(target.X, target.Y);
                    if (result.Failure is not null)
                    {
                        // Core already cancelled the stroke; clear the gesture state before releasing
                        // capture so the capture-loss handler cannot re-enter CompleteStroke.
                        _terrainStroke = false;
                        IPointer? pointer = _capturedPointer;
                        _capturedPointer = null;
                        pointer?.Capture(null);
                        _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
                        _viewModel.RaiseTerrainError(result.Failure);
                        return;
                    }
                }

                _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
            }
        }
    }

    private void OnWindowPointerMoved(object? sender, PointerEventArgs e)
    {
        UpdateHover(e.GetPosition(this));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        UpdateHover(e.GetPosition(this));
    }

    private void UpdateHover(Point position)
    {
        UpdateLightCursor(position);

        MapTileCoordinate? tile = Bounds.Contains(position) ? TileAt(position) : null;
        int? hoverX = null;
        int? hoverY = null;
        if (tile is { } hovered)
        {
            hoverX = hovered.X;
            hoverY = hovered.Y;
        }
        if (hoverX == _viewModel.HoverX && hoverY == _viewModel.HoverY)
        {
            return;
        }

        _viewModel.HoverX = hoverX;
        _viewModel.HoverY = hoverY;
        Invalidate();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!IsGestureActive)
        {
            return;
        }

        if (_stroking || _terrainStroke)
        {
            _viewModel.CompleteStroke();
            _stroking = false;
            _eyedropperStroke = false;
            _terrainStroke = false;
        }

        CommitMarkerDrag();
        CommitRectDrag();
        CommitLightDrag();
        _panning = false;
        e.Pointer.Capture(null);
        _capturedPointer = null;
        e.Handled = true;
        _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (!IsGestureActive)
        {
            return;
        }

        if (_stroking)
        {
            _viewModel.CompleteStroke();
        }
        else if (_terrainStroke)
        {
            _viewModel.CancelStroke();
        }

        CancelMarkerDrag();
        CancelRectDrag();
        CancelLightDrag();
        _stroking = false;
        _eyedropperStroke = false;
        _terrainStroke = false;
        _panning = false;
        _capturedPointer = null;
        _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double delta = e.Delta.Y;
        if (delta == 0)
        {
            return;
        }

        MapZoom next = delta > 0 ? MapZoomLevels.ZoomIn(_viewport.Zoom) : MapZoomLevels.ZoomOut(_viewport.Zoom);
        if (next != _viewport.Zoom)
        {
            Point position = e.GetCurrentPoint(this).Position;
            _viewport = _viewport.ZoomAt(next, new RenderPoint(position.X, position.Y));
            _viewModel.ZoomPercent = (int)next;
            Invalidate();
        }

        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            FinishInteraction(commit: false);
            _viewModel.CancelPasteMode();
            _viewModel.ClearGameDataSelection();
            e.Handled = true;
        }
        else if (e.Key == Key.Space)
        {
            _spaceDown = true;
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            _spaceDown = false;
            e.Handled = true;
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _spaceDown = false;
    }

    private void BeginToolPress(Point position, KeyModifiers modifiers)
    {
        DocumentGameDataState? gameData = _viewModel.GameData;
        if (gameData is { ActiveTool: GameDataTool.Spawn or GameDataTool.Warp })
        {
            BeginGameDataPress(position, gameData);
            return;
        }

        switch (_viewModel.ActiveTool)
        {
            case MapEditTool.Select:
                if (TileAt(position) is { } selected)
                {
                    _viewModel.SelectedX = selected.X;
                    _viewModel.SelectedY = selected.Y;
                    _viewModel.Refresh(EditorRefresh.Canvas);
                }

                break;
            case MapEditTool.MultiSelect:
                if (TileAt(position) is { } origin)
                {
                    _rectDrag = new RectDrag(RectDragPurpose.Select, origin, new MapTileRectangle(origin.X, origin.Y, 1, 1));
                }

                break;
            case MapEditTool.Blocked:
                if (TileAt(position) is { } blockedOrigin)
                {
                    RectDragPurpose purpose = modifiers.HasFlag(KeyModifiers.Shift) ? RectDragPurpose.Unblock : RectDragPurpose.Block;
                    _rectDrag = new RectDrag(purpose, blockedOrigin, new MapTileRectangle(blockedOrigin.X, blockedOrigin.Y, 1, 1));
                    _viewModel.ShowBlocked = true;
                }

                break;
            case MapEditTool.FloodFill:
                if (TileAt(position) is { } cell)
                {
                    _viewModel.Session.ApplyFloodFill(cell.X, cell.Y);
                    _viewModel.SelectedX = cell.X;
                    _viewModel.SelectedY = cell.Y;
                    _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
                }

                break;
            case MapEditTool.Terrain:
                BeginTerrainPress(position, modifiers);
                break;
            case MapEditTool.Light:
                BeginLightPress(position, modifiers);
                break;
            default:
                BeginStroke(position);
                break;
        }
    }

    private void CommitRectDrag()
    {
        if (_rectDrag is not { } drag)
        {
            return;
        }

        switch (drag.Purpose)
        {
            case RectDragPurpose.Block:
            case RectDragPurpose.Unblock:
                _viewModel.Session.ApplyBlockedPatch(drag.Current, drag.Purpose == RectDragPurpose.Block);
                break;
            default:
                _viewModel.SelectionRectangle = drag.Current;
                break;
        }

        _rectDrag = null;
        Invalidate();
        _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
    }

    private void CancelRectDrag()
    {
        if (_rectDrag is null)
        {
            return;
        }

        _rectDrag = null;
        Invalidate();
    }

    private void BeginGameDataPress(Point position, DocumentGameDataState state)
    {
        MapTileCoordinate? tile = TileAt(position);
        if (tile is not { } target)
        {
            return;
        }

        bool spawnTool = state.ActiveTool == GameDataTool.Spawn;
        int? index = spawnTool ? _viewModel.FindSpawnAt(target.X, target.Y) : _viewModel.FindWarpAt(target.X, target.Y);
        if (index is { } hit)
        {
            if (spawnTool)
            {
                _viewModel.SelectSpawn(hit);
                _markerDrag = new MarkerDrag(GameDataMarkerKind.Spawn, hit, target);
            }
            else
            {
                _viewModel.SelectWarp(hit);
                _markerDrag = new MarkerDrag(GameDataMarkerKind.Warp, hit, target);
            }

            return;
        }

        if (spawnTool)
        {
            _viewModel.AddSpawnAt(target.X, target.Y);
        }
        else
        {
            _viewModel.AddWarpAt(target.X, target.Y);
        }
    }

    private void CommitMarkerDrag()
    {
        if (_markerDrag is not { } drag)
        {
            return;
        }

        _markerDrag = null;
        if (drag.Kind == GameDataMarkerKind.Spawn)
        {
            _viewModel.MoveSpawnTo(drag.Index, drag.Current.X, drag.Current.Y);
        }
        else
        {
            _viewModel.MoveWarpSourceTo(drag.Index, drag.Current.X, drag.Current.Y);
        }

        Invalidate();
    }

    private void CancelMarkerDrag()
    {
        if (_markerDrag is null)
        {
            return;
        }

        _markerDrag = null;
        Invalidate();
    }

    private void BeginTerrainPress(Point position, KeyModifiers modifiers)
    {
        MapTileCoordinate? tile = TileAt(position);
        if (tile is not { } cell ||
            _viewModel.SelectedTerrainId is not { } terrainId ||
            _viewModel.Terrain?.Index is not { } index)
        {
            return;
        }

        var resolver = new TerrainMapResolver(index);
        TerrainEditMode mode = modifiers.HasFlag(KeyModifiers.Shift) ? TerrainEditMode.Erase : TerrainEditMode.Paint;
        TerrainEditResult result = _viewModel.Session.BeginTerrainStroke(resolver, terrainId, mode, cell.X, cell.Y);
        if (!result.IsActive)
        {
            if (result.Failure is not null)
            {
                _viewModel.RaiseTerrainError(result.Failure);
            }

            _viewModel.Refresh(EditorRefresh.Commands | EditorRefresh.Title);
            return;
        }

        _terrainStroke = true;
        _viewModel.SelectedX = cell.X;
        _viewModel.SelectedY = cell.Y;
        _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
    }

    private void CancelTerrainGesture()
    {
        if (!_terrainStroke)
        {
            return;
        }

        _terrainStroke = false;
        _viewModel.CancelStroke();
        IPointer? pointer = _capturedPointer;
        _capturedPointer = null;
        pointer?.Capture(null);
        _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
    }

    private void BeginStroke(Point position)
    {
        MapTileCoordinate? tile = TileAt(position);
        if (tile is not { } cell)
        {
            return;
        }

        MapEditSession session = _viewModel.Session;
        MapEditTool tool = _viewModel.ActiveTool;
        session.BeginStroke(tool, cell.X, cell.Y);
        _stroking = true;
        _eyedropperStroke = tool == MapEditTool.Eyedropper;
        _viewModel.SelectedX = cell.X;
        _viewModel.SelectedY = cell.Y;
        if (_eyedropperStroke)
        {
            _viewModel.SyncPaletteToBrush();
        }

        _viewModel.Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
    }

    private void BeginPan(Point position)
    {
        _panning = true;
        _lastPanPosition = position;
    }

    private MapTileCoordinate? TileAt(Point position)
    {
        MapEditSession session = _viewModel.Session;
        MapTileCoordinate tile = _viewport.ScreenToTile(new RenderPoint(position.X, position.Y));
        if (tile.X < 0 || tile.X >= session.Document.Width || tile.Y < 0 || tile.Y >= session.Document.Height)
        {
            return null;
        }

        return tile;
    }

    private void OnCanvasInvalidated() => Invalidate();

    private void OnGameDataChanged()
    {
        if (_markerDrag is { } drag)
        {
            DocumentGameDataState? state = _viewModel.GameData;
            bool selected = drag.Kind == GameDataMarkerKind.Spawn
                ? state?.SelectedSpawn is not null
                : state?.SelectedWarp is not null;
            if (!selected)
            {
                CancelMarkerDrag();
            }
        }

        Invalidate();
    }

    private MapRenderRequest BuildRenderRequest()
    {
        MapEditSession session = _viewModel.Session;
        byte mask = _viewModel.LayerVisibility;

        MapTileCoordinate? hovered = _viewModel.HoverX is { } hoverX && _viewModel.HoverY is { } hoverY
            ? new MapTileCoordinate(hoverX, hoverY)
            : null;
        MapTileCoordinate? selected = _viewModel.SelectedX is { } selectedX && _viewModel.SelectedY is { } selectedY
            ? new MapTileCoordinate(selectedX, selectedY)
            : null;
        BlockPreview? blockPreview = _rectDrag is { } drag && drag.Purpose is not RectDragPurpose.Select
            ? new BlockPreview(drag.Current, drag.Purpose == RectDragPurpose.Block)
            : null;
        MapRenderOptions options = new(
            new MapLayerVisibility(mask),
            _viewModel.ShowGrid,
            _viewModel.ShowBlocked,
            hovered,
            selected,
            SelectionRectangle: _viewModel.SelectionRectangle,
            PasteGhost: _viewModel.PasteGhost,
            BlockPreview: blockPreview,
            SpawnMarkers: BuildSpawnMarkers(),
            WarpMarkers: BuildWarpMarkers(),
            LightMarkers: BuildLightMarkers(),
            NightPreview: BuildNightPreview(),
            PreviewMode: _viewModel.GameData?.PreviewMode ?? false,
            NpcPreviews: BuildNpcPreviews(),
            ShowNames: _viewModel.GameData?.ShowNames ?? false);
        return new MapRenderRequest(session.Document, _viewport, options);
    }

    private IReadOnlyList<LightMarkerInput>? BuildLightMarkers()
    {
        if (!_viewModel.ShowLights)
        {
            return null;
        }

        var lights = _viewModel.Session.Document.Lights;
        bool lightTool = _viewModel.ActiveTool == MapEditTool.Light && _viewModel.GameData?.ActiveTool is null or GameDataTool.None;
        var markers = new List<LightMarkerInput>(lights.Count + 1);
        for (int i = 0; i < lights.Count; i++)
        {
            bool dragging = _lightDrag is { Mode: not LightDragMode.New } drag && drag.Index == i;
            bool selected = _viewModel.SelectedLight == i;
            markers.Add(new LightMarkerInput(i, EffectiveLight(i), selected, lightTool && (selected || dragging)));
        }

        if (_lightDrag is { Mode: LightDragMode.New } newDrag)
        {
            markers.Add(new LightMarkerInput(-1, DraggedLight(newDrag), true, true));
        }

        if (_viewModel.PasteGhostLights is { } ghosts)
        {
            foreach (MapLight ghost in ghosts)
            {
                markers.Add(new LightMarkerInput(-1, ghost, false, false));
            }
        }

        return markers;
    }

    private NightPreviewOptions? BuildNightPreview()
    {
        if (!_viewModel.NightPreview)
        {
            UpdateFlickerTimer(false);
            return null;
        }

        var lights = _viewModel.Session.Document.Lights;
        var effective = new List<MapLight>(lights.Count + 1);
        for (int i = 0; i < lights.Count; i++)
        {
            effective.Add(EffectiveLight(i));
        }

        if (_lightDrag is { Mode: LightDragMode.New } newDrag)
        {
            effective.Add(DraggedLight(newDrag));
        }

        if (_viewModel.PasteGhostLights is { } ghosts)
        {
            effective.AddRange(ghosts);
        }

        UpdateFlickerTimer(effective.Exists(light => light.Flicker > 0 && (light.Flags & MapLightFlags.StartsOff) == 0));
        return new NightPreviewOptions(effective, _viewModel.PreviewDarkness, MapDocumentViewModel.PreviewTint, _clock.Elapsed.TotalSeconds);
    }

    private MapLight EffectiveLight(int index)
    {
        MapLight light = _viewModel.Session.Document.Lights[index];
        if (_lightDrag is { Mode: not LightDragMode.New } drag && drag.Index == index)
        {
            return DraggedLight(drag);
        }

        return _viewModel.SelectedLight == index && _viewModel.PendingLight is { } pending
            ? pending with { X = light.X, Y = light.Y }
            : light;
    }

    internal bool IsFlickerTimerRunning => _flickerTimer?.IsEnabled == true;

    private void UpdateFlickerTimer(bool needed)
    {
        if (needed && !_disposed)
        {
            if (_flickerTimer is null)
            {
                _flickerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(66) };
                _flickerTimer.Tick += (_, _) => Invalidate();
            }

            if (!_flickerTimer.IsEnabled)
            {
                _flickerTimer.Start();
            }
        }
        else if (_flickerTimer is { IsEnabled: true })
        {
            _flickerTimer.Stop();
        }
    }

    private MapLight DraggedLight(LightDrag drag)
    {
        MapLight template = drag.Mode == LightDragMode.New ? _viewModel.NewLight : _viewModel.Session.Document.Lights[drag.Index];
        return template with { X = drag.X, Y = drag.Y, Radius = (ushort)drag.Radius };
    }

    private RenderPoint WorldAt(Point position) => _viewport.ScreenToWorld(new RenderPoint(position.X, position.Y));

    private bool InsideMap(RenderPoint world)
        => _viewModel.Session.Document.ContainsPixel((int)Math.Floor(world.X), (int)Math.Floor(world.Y));

    private (int X, int Y) PlaceLight(RenderPoint world, KeyModifiers modifiers)
    {
        (int x, int y) = LightHitTest.Snap(world, modifiers.HasFlag(KeyModifiers.Shift) ? 1 : LightPresets.SnapStep);
        MapDocument document = _viewModel.Session.Document;
        return (Math.Clamp(x, 0, document.Width * MapDocument.TilePixels - 1),
            Math.Clamp(y, 0, document.Height * MapDocument.TilePixels - 1));
    }

    private void BeginLightPress(Point position, KeyModifiers modifiers)
    {
        RenderPoint world = WorldAt(position);
        var lights = _viewModel.Session.Document.Lights;
        double scale = _viewport.Scale;
        if (_viewModel.SelectedLightValue is { } selected && _viewModel.SelectedLight is { } selectedIndex &&
            LightHitTest.IsOnRing(selected, world, LightRingScreenTolerance / scale))
        {
            _lightDrag = new LightDrag(LightDragMode.Resize, selectedIndex, selected.X, selected.Y, selected.Radius, 0, 0);
        }
        else if (LightHitTest.FindLightAt(lights, world, LightHitScreenRadius / scale) is { } hit)
        {
            MapLight light = lights[hit];
            _viewModel.SelectedLight = hit;
            _lightDrag = new LightDrag(LightDragMode.Move, hit, light.X, light.Y, light.Radius, world.X - light.X, world.Y - light.Y);
        }
        else if (InsideMap(world))
        {
            _viewModel.SelectedLight = null;
            (int x, int y) = PlaceLight(world, modifiers);
            _lightDrag = new LightDrag(LightDragMode.New, -1, x, y, _viewModel.NewLight.Radius, 0, 0);
        }

        Invalidate();
    }

    private void UpdateLightDrag(Point position, KeyModifiers modifiers)
    {
        if (_lightDrag is not { } drag)
        {
            return;
        }

        RenderPoint world = WorldAt(position);
        if (drag.Mode == LightDragMode.Resize)
        {
            double dx = world.X - drag.X;
            double dy = world.Y - drag.Y;
            int radius = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy));
            _lightDrag = drag with { Radius = Math.Clamp(radius, LightPresets.MinRadius, LightPresets.MaxRadius) };
        }
        else
        {
            (int x, int y) = PlaceLight(new RenderPoint(world.X - drag.GrabX, world.Y - drag.GrabY), modifiers);
            _lightDrag = drag with { X = x, Y = y };
        }

        Invalidate();
    }

    private void CommitLightDrag()
    {
        if (_lightDrag is not { } drag)
        {
            return;
        }

        _lightDrag = null;
        switch (drag.Mode)
        {
            case LightDragMode.New:
                _viewModel.AddLightAt(drag.X, drag.Y);
                break;
            case LightDragMode.Move:
                _viewModel.MoveLight(drag.Index, drag.X, drag.Y);
                break;
            case LightDragMode.Resize:
                _viewModel.ResizeLight(drag.Index, drag.Radius);
                break;
        }

        Invalidate();
    }

    private void CancelLightDrag()
    {
        if (_lightDrag is null)
        {
            return;
        }

        _lightDrag = null;
        Invalidate();
    }

    private void UpdateLightCursor(Point position)
    {
        if (_viewModel.ActiveTool != MapEditTool.Light || _lightDrag is not null || _panning)
        {
            if (_viewModel.ActiveTool != MapEditTool.Light && Cursor is not null)
            {
                Cursor = null;
            }

            return;
        }

        RenderPoint world = WorldAt(position);
        double scale = _viewport.Scale;
        Cursor cursor;
        if (_viewModel.SelectedLightValue is { } selected && LightHitTest.IsOnRing(selected, world, LightRingScreenTolerance / scale))
        {
            cursor = _lightCursorResize ??= new Cursor(StandardCursorType.SizeWestEast);
        }
        else if (LightHitTest.FindLightAt(_viewModel.Session.Document.Lights, world, LightHitScreenRadius / scale) is not null)
        {
            cursor = _lightCursorMove ??= new Cursor(StandardCursorType.Hand);
        }
        else
        {
            cursor = _lightCursorPlace ??= new Cursor(StandardCursorType.Cross);
        }

        if (!ReferenceEquals(Cursor, cursor))
        {
            Cursor = cursor;
        }
    }

    private IReadOnlyList<GameDataMarkerInput>? BuildSpawnMarkers()
    {
        DocumentGameDataState? state = _viewModel.GameData;
        if (state is null || !state.ShowSpawnOverlay || state.Session is not { Edits: { } edits })
        {
            return null;
        }

        var spawns = edits.Spawns;
        IReadOnlyDictionary<int, NpcAppearance> npcs = state.Session.Npcs;
        var markers = new GameDataMarkerInput[spawns.Count];
        for (int i = 0; i < spawns.Count; i++)
        {
            NpcSpawnRow spawn = spawns[i];
            MapTileCoordinate tile = new(spawn.MapX, spawn.MapY);
            if (_markerDrag is { } drag && drag.Kind == GameDataMarkerKind.Spawn && drag.Index == i)
            {
                tile = drag.Current;
            }

            string name = npcs.TryGetValue(spawn.NpcId, out NpcAppearance appearance) && !string.IsNullOrWhiteSpace(appearance.NpcName)
                ? appearance.NpcName
                : spawn.NpcId.ToString();
            markers[i] = new GameDataMarkerInput(i, tile, state.SelectedSpawn == i, $"npc {spawn.NpcId}", name);
        }

        return markers;
    }

    private IReadOnlyList<GameDataMarkerInput>? BuildWarpMarkers()
    {
        DocumentGameDataState? state = _viewModel.GameData;
        if (state is null || !state.ShowWarpOverlay || state.Session is not { Edits: { } edits })
        {
            return null;
        }

        var warps = edits.Warps;
        Dictionary<int, string> mapNames = new();
        foreach (MapReference map in state.Session.Maps)
        {
            mapNames[map.MapId] = map.MapName;
        }

        var markers = new GameDataMarkerInput[warps.Count];
        for (int i = 0; i < warps.Count; i++)
        {
            WarpRow warp = warps[i];
            MapTileCoordinate tile = new(warp.MapX, warp.MapY);
            if (_markerDrag is { } drag && drag.Kind == GameDataMarkerKind.Warp && drag.Index == i)
            {
                tile = drag.Current;
            }

            string name = mapNames.TryGetValue(warp.WarpId, out string? mapName) && !string.IsNullOrWhiteSpace(mapName)
                ? mapName
                : warp.WarpId.ToString();
            markers[i] = new GameDataMarkerInput(i, tile, state.SelectedWarp == i, $"map {warp.WarpId} ({warp.WarpX}, {warp.WarpY})", name);
        }

        return markers;
    }

    private IReadOnlyList<NpcAppearanceGroup>? BuildNpcPreviews()
    {
        DocumentGameDataState? state = _viewModel.GameData;
        if (state is null || !state.PreviewMode || !state.ShowSpawnOverlay || state.Session is not { Edits: { } edits })
        {
            return null;
        }

        if (_assets.Current.Appearance is not { } catalog)
        {
            return null;
        }

        NpcAppearanceComposer composer = new(catalog);
        IReadOnlyDictionary<int, NpcAppearance> npcs = state.Session.Npcs;
        var spawns = edits.Spawns;
        var groups = new NpcAppearanceGroup[spawns.Count];
        for (int i = 0; i < spawns.Count; i++)
        {
            NpcSpawnRow spawn = spawns[i];
            MapTileCoordinate tile = new(spawn.MapX, spawn.MapY);
            if (_markerDrag is { } drag && drag.Kind == GameDataMarkerKind.Spawn && drag.Index == i)
            {
                tile = drag.Current;
            }

            NpcAppearance? appearance = npcs.TryGetValue(spawn.NpcId, out NpcAppearance found) ? found : null;
            string name = appearance is { NpcName: { } npcName } && !string.IsNullOrWhiteSpace(npcName)
                ? npcName
                : spawn.NpcId.ToString();
            NpcAppearance shown = appearance ?? default;
            if (SpawnPropertiesJson.TryReadFacing(spawn.Properties, out SpawnFacingOverride facing) && facing != SpawnFacingOverride.Default)
            {
                shown = shown with { Facing = (NpcFacing)facing };
            }

            groups[i] = composer.Compose(shown, i, tile.X, tile.Y) with { Name = name };
        }

        return groups;
    }
}
