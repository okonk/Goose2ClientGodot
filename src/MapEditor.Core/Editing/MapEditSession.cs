using System;
using System.Collections.Generic;

namespace MapEditor.Core;

public sealed class MapEditSession
{
    public const long DefaultRetainedHistoryCapBytes = 64 * 1024 * 1024;

    private readonly MapDocument _document;
    private readonly MapEditHistory _history;
    private MapEditStroke? _stroke;
    private TerrainMapEditStroke? _terrainStroke;
    private byte _selectedLayers = 1;
    private MapTileLayer _selectedTileLayer;
    private int _currentStateId;
    private int? _savedStateId;
    private int _nextStateId = 1;

    public MapEditSession(MapDocument document, bool initiallyDirty = false, long retainedHistoryCapBytes = DefaultRetainedHistoryCapBytes)
    {
        if (retainedHistoryCapBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(retainedHistoryCapBytes));
        }

        _document = document ?? throw new ArgumentNullException(nameof(document));
        _savedStateId = initiallyDirty ? null : 0;
        _history = new MapEditHistory(retainedHistoryCapBytes);
        _history.HistoryChanged += OnHistoryChanged;
    }

    public MapDocument Document => _document;

    public long HistoryVersion => _history.HistoryVersion;

    public event Action? HistoryChanged;

    public long RetainedHistoryCapBytes => _history.CapBytes;

    public long RetainedHistoryUsedBytes => _history.UsedBytes;

    public byte SelectedLayers
    {
        get => _selectedLayers;
        set
        {
            if (value == 0 || value >= 1 << MapDocument.LayerCount)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            _selectedLayers = value;
        }
    }

    public int TopLayer
    {
        get
        {
            for (int layer = MapDocument.LayerCount - 1; layer >= 0; layer--)
            {
                if ((_selectedLayers & (1 << layer)) != 0)
                {
                    return layer;
                }
            }

            return -1;
        }
    }

    public MapTileLayer SelectedTileLayer
    {
        get => _selectedTileLayer;
        set => _selectedTileLayer = value;
    }

    public bool HasActiveStroke => _stroke != null || _terrainStroke != null;

    private bool HasActiveGesture => _stroke != null || _terrainStroke != null;

    public event Action<MapResizeTransform>? Resized;

    public bool CanUndo => !HasActiveGesture && _history.UndoCount > 0;

    public bool CanRedo => !HasActiveGesture && _history.RedoCount > 0;

    public bool IsDirty
    {
        get
        {
            if (_stroke is { HasDeltas: true } || _terrainStroke is { HasChanges: true })
            {
                return true;
            }

            if (_savedStateId == null)
            {
                return true;
            }

            return _currentStateId != _savedStateId;
        }
    }

    public void BeginStroke(MapEditTool tool, int x, int y)
    {
        ValidateTool(tool);
        ValidateCoordinate(x, y);
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        _stroke = new MapEditStroke(tool, TopLayer, _selectedTileLayer, _selectedTileLayer, _document.TileCount);
        if (tool == MapEditTool.Eyedropper)
        {
            _selectedTileLayer = _document[x, y].GetLayer(TopLayer);
        }
        else
        {
            _stroke.ApplyFirstSample(x, y, _document);
        }
    }

    public void ContinueStroke(int x, int y)
    {
        MapEditStroke stroke = _stroke ?? throw new InvalidOperationException();
        ValidateCoordinate(x, y);
        if (stroke.Tool == MapEditTool.Eyedropper)
        {
            _selectedTileLayer = _document[x, y].GetLayer(stroke.LayerIndex);
            return;
        }

        stroke.ApplySegment(stroke.PreviousSample, new MapCoordinate(x, y), _document);
    }

    public TerrainEditResult BeginTerrainStroke(
        TerrainMapResolver resolver,
        Guid terrainId,
        TerrainEditMode mode,
        int x,
        int y)
        => BeginTerrainStroke((ITerrainPatchResolver)resolver, terrainId, mode, x, y);

    internal TerrainEditResult BeginTerrainStroke(
        ITerrainPatchResolver resolver,
        Guid terrainId,
        TerrainEditMode mode,
        int x,
        int y)
    {
        if (mode is not (TerrainEditMode.Paint or TerrainEditMode.Erase))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        ValidateCoordinate(x, y);
        var stroke = new TerrainMapEditStroke(_document, resolver, TopLayer, terrainId, mode);
        var result = stroke.Begin(x, y);
        if (result.IsActive)
        {
            _terrainStroke = stroke;
        }

        return result;
    }

    public TerrainEditResult ContinueTerrainStroke(int x, int y)
    {
        TerrainMapEditStroke stroke = _terrainStroke ?? throw new InvalidOperationException();
        var result = stroke.Continue(x, y);
        if (!result.IsActive)
        {
            _terrainStroke = null;
        }

        return result;
    }

    public bool CompleteStroke()
    {
        if (_stroke is { } stroke)
        {
            _stroke = null;
            if (!stroke.HasDeltas)
            {
                stroke.Release();
                return false;
            }

            PushLayerCommand(stroke.LayerChanges!);
            stroke.Release();
            return true;
        }

        if (_terrainStroke is { } terrain)
        {
            _terrainStroke = null;
            var changes = terrain.Complete();
            if (changes.Count == 0)
            {
                return false;
            }

            PushLayerCommand(ToChangeBuffer(changes));
            return true;
        }

        throw new InvalidOperationException();
    }

    public bool ApplyFloodFill(int x, int y)
    {
        ValidateCoordinate(x, y);
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        int layer = TopLayer;
        MapTileLayer target = _selectedTileLayer;
        MapTileLayer startValue = _document[x, y].GetLayer(layer);
        if (startValue == target)
        {
            return false;
        }

        int width = _document.Width;
        int height = _document.Height;
        var visited = new StrokeVisitBitmap(_document.TileCount);
        var changes = new MapEditChangeBuffer<MapLayerChange>();
        var frontier = new Queue<int>();
        int start = y * width + x;
        visited.TryMark(start);
        frontier.Enqueue(start);
        while (frontier.Count > 0)
        {
            int index = frontier.Dequeue();
            int cx = index % width;
            int cy = index / width;
            changes.Append(new MapLayerChange(cx, cy, layer, startValue, target));
            _document.SetLayer(cx, cy, layer, target);

            if (cx > 0)
            {
                TryVisit(index - 1);
            }

            if (cx < width - 1)
            {
                TryVisit(index + 1);
            }

            if (cy > 0)
            {
                TryVisit(index - width);
            }

            if (cy < height - 1)
            {
                TryVisit(index + width);
            }
        }

        PushLayerCommand(changes);
        return true;

        void TryVisit(int ni)
        {
            if (!visited.TryMark(ni))
            {
                return;
            }

            if (_document[ni % width, ni / width].GetLayer(layer) != startValue)
            {
                return;
            }

            frontier.Enqueue(ni);
        }
    }

    public bool ApplyLayerPatch(int originX, int originY, int width, int height, MapTileLayer[]?[] layerTiles,
        IReadOnlyList<MapLight>? lights = null)
    {
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        if (layerTiles is null || layerTiles.Length != MapDocument.LayerCount)
        {
            throw new ArgumentException(nameof(layerTiles));
        }

        if (width <= 0 || height <= 0 || originX < 0 || originY < 0 ||
            width > _document.Width - originX || height > _document.Height - originY)
        {
            throw new ArgumentOutOfRangeException();
        }

        for (int layer = 0; layer < MapDocument.LayerCount; layer++)
        {
            if (layerTiles[layer] is { } tiles && tiles.Length != width * height)
            {
                throw new ArgumentException(nameof(layerTiles));
            }
        }

        if (lights is not null)
        {
            ValidateLights(lights);
        }

        var changes = new MapEditChangeBuffer<MapLayerChange>();
        for (int layer = 0; layer < MapDocument.LayerCount; layer++)
        {
            if (layerTiles[layer] is not { } tiles)
            {
                continue;
            }

            for (int row = 0; row < height; row++)
            {
                for (int col = 0; col < width; col++)
                {
                    int x = originX + col;
                    int y = originY + row;
                    MapTileLayer target = tiles[row * width + col];
                    MapTileLayer current = _document[x, y].GetLayer(layer);
                    if (current != target)
                    {
                        changes.Append(new MapLayerChange(x, y, layer, current, target));
                        _document.SetLayer(x, y, layer, target);
                    }
                }
            }
        }

        MapLight[]? lightsBefore = null;
        MapLight[]? lightsAfter = null;
        if (lights is not null && !LightsEqual(lights))
        {
            lightsBefore = _document.Lights.ToArray();
            lightsAfter = new MapLight[lights.Count];
            for (int i = 0; i < lights.Count; i++)
            {
                lightsAfter[i] = lights[i];
            }

            _document.Lights.Clear();
            _document.Lights.AddRange(lightsAfter);
        }

        if (lightsAfter is null)
        {
            if (changes.Count == 0)
            {
                return false;
            }

            PushLayerCommand(changes);
            return true;
        }

        var lightsCommand = new MapLightsCommand(lightsBefore!, lightsAfter, 0, 0);
        MapEditCommand[] parts = changes.Count == 0
            ? new MapEditCommand[] { lightsCommand }
            : new MapEditCommand[] { new MapLayerChangesCommand(changes, 0, 0), lightsCommand };
        int beforeStateId = _currentStateId;
        int afterStateId = _nextStateId++;
        _currentStateId = afterStateId;
        _history.PushUndo(new MapCompoundCommand(parts, beforeStateId, afterStateId));
        return true;
    }

    public int AddLight(MapLight light)
    {
        ThrowIfGesture();
        ValidateLight(light);
        var after = new MapLight[_document.Lights.Count + 1];
        _document.Lights.CopyTo(after);
        after[^1] = light;
        PushLights(after);
        return after.Length - 1;
    }

    public bool UpdateLight(int index, MapLight light)
    {
        ThrowIfGesture();
        ValidateLightIndex(index);
        ValidateLight(light);
        if (_document.Lights[index] == light)
        {
            return false;
        }

        MapLight[] after = _document.Lights.ToArray();
        after[index] = light;
        PushLights(after);
        return true;
    }

    public bool RemoveLight(int index)
    {
        ThrowIfGesture();
        ValidateLightIndex(index);
        var after = new List<MapLight>(_document.Lights);
        after.RemoveAt(index);
        PushLights(after.ToArray());
        return true;
    }

    public bool ReplaceLights(IReadOnlyList<MapLight> lights)
    {
        ThrowIfGesture();
        ArgumentNullException.ThrowIfNull(lights);
        ValidateLights(lights);
        if (LightsEqual(lights))
        {
            return false;
        }

        var after = new MapLight[lights.Count];
        for (int i = 0; i < lights.Count; i++)
        {
            after[i] = lights[i];
        }

        PushLights(after);
        return true;
    }

    private void PushLights(MapLight[] after)
    {
        MapLight[] before = _document.Lights.ToArray();
        _document.Lights.Clear();
        _document.Lights.AddRange(after);
        int beforeStateId = _currentStateId;
        int afterStateId = _nextStateId++;
        _currentStateId = afterStateId;
        _history.PushUndo(new MapLightsCommand(before, after, beforeStateId, afterStateId));
    }

    private bool LightsEqual(IReadOnlyList<MapLight> lights)
    {
        if (lights.Count != _document.Lights.Count)
        {
            return false;
        }

        for (int i = 0; i < lights.Count; i++)
        {
            if (lights[i] != _document.Lights[i])
            {
                return false;
            }
        }

        return true;
    }

    private void ValidateLights(IReadOnlyList<MapLight> lights)
    {
        foreach (MapLight light in lights)
        {
            ValidateLight(light);
        }
    }

    private void ValidateLight(MapLight light)
    {
        ArgumentNullException.ThrowIfNull(light);
        if (!_document.ContainsPixel(light.X, light.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(light));
        }
    }

    private void ValidateLightIndex(int index)
    {
        if (index < 0 || index >= _document.Lights.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }
    }

    private void ThrowIfGesture()
    {
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }
    }

    public bool ApplyBlockedPatch(MapTileRectangle rect, bool blocked)
    {
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        if (rect.Width <= 0 || rect.Height <= 0 || rect.X < 0 || rect.Y < 0 ||
            rect.Width > _document.Width - rect.X || rect.Height > _document.Height - rect.Y)
        {
            throw new ArgumentOutOfRangeException();
        }

        var changes = new MapEditChangeBuffer<MapFlagsChange>();
        for (int row = 0; row < rect.Height; row++)
        {
            for (int col = 0; col < rect.Width; col++)
            {
                int x = rect.X + col;
                int y = rect.Y + row;
                int oldFlags = _document[x, y].Flags;
                int newFlags = blocked ? oldFlags | MapDocument.BlockedFlag : oldFlags & ~MapDocument.BlockedFlag;
                if (newFlags != oldFlags)
                {
                    changes.Append(new MapFlagsChange(x, y, oldFlags, newFlags));
                    _document.SetFlags(x, y, newFlags);
                }
            }
        }

        if (changes.Count == 0)
        {
            return false;
        }

        int beforeStateId = _currentStateId;
        int afterStateId = _nextStateId++;
        _currentStateId = afterStateId;
        _history.PushUndo(new MapFlagsChangesCommand(changes, beforeStateId, afterStateId));
        return true;
    }

    public bool ApplyResize(MapTileRectangle window)
    {
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        long width = window.Width;
        long height = window.Height;
        long x = window.X;
        long y = window.Y;
        if (width < MapDocument.MinDimension || width > MapDocument.MaxDimension ||
            height < MapDocument.MinDimension || height > MapDocument.MaxDimension ||
            x < -MapDocument.MaxDimension || x > MapDocument.MaxDimension ||
            y < -MapDocument.MaxDimension || y > MapDocument.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(nameof(window));
        }

        int oldWidth = _document.Width;
        int oldHeight = _document.Height;
        if (window.X == 0 && window.Y == 0 && window.Width == oldWidth && window.Height == oldHeight)
        {
            return false;
        }

        int beforeStateId = _currentStateId;
        int afterStateId = _nextStateId++;
        var command = new MapResizeCommand(window, oldWidth, oldHeight, beforeStateId, afterStateId);

        for (int tileY = 0; tileY < oldHeight; tileY++)
        {
            for (int tileX = 0; tileX < oldWidth; tileX++)
            {
                if (tileX >= window.X && tileX < window.X + window.Width &&
                    tileY >= window.Y && tileY < window.Y + window.Height)
                {
                    continue;
                }

                MapTile tile = _document[tileX, tileY];
                if (!tile.IsEmpty)
                {
                    command.AppendSnapshot(new MapTileSnapshot(tileX, tileY, tile));
                }
            }
        }

        MapLight[]? resizedLights = null;
        if (_document.Lights.Count > 0)
        {
            MapLight[] lightsBefore = _document.Lights.ToArray();
            int dx = -window.X * MapDocument.TilePixels;
            int dy = -window.Y * MapDocument.TilePixels;
            var lightsAfter = new List<MapLight>(lightsBefore.Length);
            foreach (MapLight light in lightsBefore)
            {
                MapLight moved = light with { X = light.X + dx, Y = light.Y + dy };
                if (moved.X >= 0 && moved.Y >= 0 &&
                    moved.X < window.Width * MapDocument.TilePixels && moved.Y < window.Height * MapDocument.TilePixels)
                {
                    lightsAfter.Add(moved);
                }
            }

            resizedLights = lightsAfter.ToArray();
            command.SetLights(lightsBefore, resizedLights);
        }

        _document.ResizeTo(window);
        if (resizedLights is not null)
        {
            _document.Lights.Clear();
            _document.Lights.AddRange(resizedLights);
        }

        _currentStateId = afterStateId;
        _history.PushUndo(command);
        Resized?.Invoke(command.TransformFor(reverse: false));
        return true;
    }

    public void CancelStroke()
    {
        if (_stroke is { } stroke)
        {
            _stroke = null;
            if (stroke.LayerChanges is { } layerChanges)
            {
                new MapLayerChangesCommand(layerChanges, 0, 0).Replay(_document, reverse: true, before: true);
            }

            if (stroke.Tool == MapEditTool.Eyedropper)
            {
                _selectedTileLayer = stroke.PreviousBrush;
            }

            stroke.Release();
            return;
        }

        if (_terrainStroke is { } terrain)
        {
            _terrainStroke = null;
            terrain.Cancel();
            return;
        }

        throw new InvalidOperationException();
    }

    public bool Undo()
    {
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        MapEditCommand? command = _history.PeekUndo();
        if (command == null)
        {
            return false;
        }

        command.Replay(_document, reverse: true, before: true);
        _currentStateId = command.BeforeStateId;
        _history.MoveUndoToRedo(command);
        if (command is MapResizeCommand resize)
        {
            Resized?.Invoke(resize.TransformFor(reverse: true));
        }
        return true;
    }

    public bool Redo()
    {
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        MapEditCommand? command = _history.PeekRedo();
        if (command == null)
        {
            return false;
        }

        command.Replay(_document, reverse: false, before: false);
        _currentStateId = command.AfterStateId;
        _history.MoveRedoToUndo(command);
        if (command is MapResizeCommand resize)
        {
            Resized?.Invoke(resize.TransformFor(reverse: false));
        }
        return true;
    }

    public void MarkSaved()
    {
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        _savedStateId = _currentStateId;
    }

    public void DiscardRedo()
    {
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        _history.DiscardRedo();
    }

    public void ClearHistory()
    {
        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        _history.Clear();
    }

    private void OnHistoryChanged() => HistoryChanged?.Invoke();

    public void SetRetainedHistoryCap(long bytes)
    {
        if (bytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bytes));
        }

        if (HasActiveGesture)
        {
            throw new InvalidOperationException();
        }

        _history.SetCap(bytes);
    }

    internal MapEditHistory History => _history;

    internal MapEditStroke? ActiveStroke => _stroke;

    internal TerrainMapEditStroke? ActiveTerrainStroke => _terrainStroke;

    internal int CurrentStateId => _currentStateId;

    internal int? SavedStateId => _savedStateId;

    private void PushLayerCommand(MapEditChangeBuffer<MapLayerChange> changes)
    {
        int beforeStateId = _currentStateId;
        int afterStateId = _nextStateId++;
        _currentStateId = afterStateId;
        _history.PushUndo(new MapLayerChangesCommand(changes, beforeStateId, afterStateId));
    }

    private static MapEditChangeBuffer<MapLayerChange> ToChangeBuffer(List<MapLayerChange> changes)
    {
        var buffer = new MapEditChangeBuffer<MapLayerChange>();
        foreach (var change in changes)
        {
            buffer.Append(change);
        }

        return buffer;
    }

    private static void ValidateTool(MapEditTool tool)
    {
        if (tool is not (MapEditTool.Pencil or MapEditTool.Eraser or MapEditTool.Eyedropper))
        {
            throw new ArgumentOutOfRangeException(nameof(tool));
        }
    }

    private void ValidateCoordinate(int x, int y)
    {
        if (x < 0 || x >= _document.Width)
        {
            throw new ArgumentOutOfRangeException(nameof(x));
        }

        if (y < 0 || y >= _document.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(y));
        }
    }
}
