using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapEditor.App.Controls;
using MapEditor.App.Dialogs;
using MapEditor.App.Rendering;
using MapEditor.App.Settings;
using MapEditor.App.Terrain;
using MapEditor.App.ViewModels;
using MapEditor.Core;
using MapEditor.GameData.Rows;
using MapEditor.GameData.Sync;
using MapEditor.Rendering;

namespace MapEditor.App;

internal partial class MainWindow : Window
{
    private const int DefaultPaletteColumns = 10;
    // PaletteHost margin (24) + palette border (2); the scrollbar overlays the grid.
    private const double PaletteChromeWidth = 26;

    // Readable against both the light and the dark field background.
    private static readonly IBrush FieldErrorBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0x55, 0x55));
    private static readonly IBrush SelectedRowBrush = new SolidColorBrush(Color.FromArgb(0x59, 0x4C, 0x8D, 0xFF));

    private readonly IEditorDialogs _dialogs;
    private readonly AppSettingsStore _settings;
    private readonly WorkspaceViewModel _workspace;
    private readonly AssetContextController _assets;
    private readonly Func<AssetContext, TerrainEditorController> _terrainEditorFactory;
    private GraphicViewerWindow? _graphicViewer;
    private TerrainEditorWindow? _terrainEditor;
    private TerrainEditorController? _terrainEditorController;
    private bool _terrainDiscardDeferred;
    private readonly INotifyCollectionChanged _documents;
    // The workspace owns the view models' lifetime; the window must never dispose them.
    private readonly Dictionary<MapDocumentViewModel, DocumentView> _views = new();
    private MapDocumentViewModel? _document;
    private readonly TextBlock[] _layerRefs;
    private Border[] _layerRows;
    private CheckBox[] _layerVisibleChecks;
    private MapDocumentViewModel? _dragDocument;
    private IPointer? _dragPointer;
    private int _dragIndex;
    private int? _warpPrefillSelection;
    private long _warpPrefillVersion = -1;
    private GameDataSyncSession? _prefillSession;
    private IReadOnlyDictionary<int, NpcAppearance>? _spawnNpcSource;
    private IReadOnlyList<MapReference>? _warpDestinationSource;
    private AppTheme _theme = AppTheme.Dark;
    private bool _commandRunning;
    private bool _closeGuardRunning;
    private bool _closeApproved;
    // Breaks ActivateDocument -> SelectedItem -> SelectionChanged -> Activate re-entering itself.
    private bool _tabSelectionRunning;
    // Picker/settings continuations can resume after Closed; publishing then leaks an undisposed context.
    private bool _closed;

    private sealed record DocumentView(MapCanvas Canvas, SpritePaletteControl Palette);

    public MainWindow(
        IEditorDialogs dialogs,
        AppSettingsStore settings,
        WorkspaceViewModel workspace,
        AssetContextController assets,
        Func<AssetContext, TerrainEditorController> terrainEditorFactory)
    {
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _assets = assets ?? throw new ArgumentNullException(nameof(assets));
        _terrainEditorFactory = terrainEditorFactory ?? throw new ArgumentNullException(nameof(terrainEditorFactory));
        InitializeComponent();
        Body.ColumnDefinitions[0].Width = new GridLength(
            DefaultPaletteColumns * SpritePaletteControl.CellSize + PaletteChromeWidth, GridUnitType.Pixel);
        _layerRefs = new[] { Layer0Ref, Layer1Ref, Layer2Ref, Layer3Ref, Layer4Ref };
        _layerRows = new[] { Layer0Row, Layer1Row, Layer2Row, Layer3Row, Layer4Row };
        _layerVisibleChecks = new[] { Layer0VisibleCheck, Layer1VisibleCheck, Layer2VisibleCheck, Layer3VisibleCheck, Layer4VisibleCheck };
        SpawnNpcPicker.ItemText = npc => $"{npc.NpcId}  {npc.NpcName}";
        WarpDestinationPicker.ItemText = map => $"{map.MapId}  {map.MapName}  {map.MapFilename}";
        SpawnNpcPicker.PropertyChanged += OnSpawnNpcPickerChanged;
        SpawnCanMoveCheck.PropertyChanged += OnSpawnCanMoveCheckChanged;
        SpawnFacingCombo.SelectionChanged += OnSpawnFacingComboChanged;
        WarpDestinationPicker.PropertyChanged += OnWarpDestinationPickerChanged;
        WarpDestinationX.LostFocus += OnWarpDestinationFieldLostFocus;
        WarpDestinationY.LostFocus += OnWarpDestinationFieldLostFocus;
        WarpDestinationX.KeyDown += OnWarpDestinationFieldKeyDown;
        WarpDestinationY.KeyDown += OnWarpDestinationFieldKeyDown;
        WarpDestinationX.PropertyChanged += OnWarpDestinationFieldTextChanged;
        WarpDestinationY.PropertyChanged += OnWarpDestinationFieldTextChanged;
        InitializeLightPanel();
        AddHandler(InputElement.PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(InputElement.PointerMovedEvent, OnWindowPointerMoved);
        AddHandler(InputElement.PointerReleasedEvent, OnWindowPointerReleased);
        AddHandler(InputElement.PointerCaptureLostEvent, OnWindowPointerCaptureLost);
        // Tunnel so tab shortcuts win over the window's Tab focus navigation, which would otherwise
        // consume Ctrl+Tab before any bubbling handler sees it.
        AddHandler(InputElement.KeyDownEvent, OnTabShortcutKeyDown, RoutingStrategies.Tunnel);
        // TextChanged does not fire for programmatic Text sets, so validation tracks the property instead.
        BrushSheet.PropertyChanged += OnBrushFieldTextChanged;
        BrushGraphic.PropertyChanged += OnBrushFieldTextChanged;
        // The async settings load reports failures; here a broken file just leaves the default theme.
        ApplyTheme(_settings.LoadOrDefault().Theme);
        ApplyHotKeys();
        _documents = _workspace.Documents;
        _documents.CollectionChanged += OnDocumentsChanged;
        _workspace.PropertyChanged += OnWorkspacePropertyChanged;
        // The window's own DataContext is the active document, so the strip's items are set here.
        TabStrip.ItemsSource = _workspace.Documents;
        TabStrip.SelectionChanged += OnTabStripSelectionChanged;
        foreach (MapDocumentViewModel document in _workspace.Documents)
        {
            _views[document] = CreateView(document);
            document.PropertyChanged += OnAnyDocumentPropertyChanged;
            document.GameDataError += OnDocumentGameDataError;
            document.TerrainError += OnDocumentTerrainError;
        }

        ActivateDocument(_workspace.ActiveDocument);
        // The default behavior closes owned windows first, letting the terrain editor's own close
        // guard prompt before this window's close flow; the Closed handler closes both windows.
        ClosingBehavior = WindowClosingBehavior.OwnerWindowOnly;
        Closing += OnClosing;
        Closed += (sender, e) =>
        {
            _closed = true;
            if (_terrainEditor is { } terrainEditor)
            {
                _terrainEditor = null;
                terrainEditor.Closed -= OnTerrainEditorClosed;
                terrainEditor.ForceClose();
                _terrainEditorController?.Dispose();
                _terrainEditorController = null;
            }

            if (_graphicViewer is { } viewer)
            {
                _graphicViewer = null;
                viewer.Closed -= OnGraphicViewerClosed;
                viewer.Close();
            }

            foreach (DocumentView view in _views.Values)
            {
                view.Canvas.Dispose();
                view.Palette.Dispose();
            }

            _assets.Dispose();
        };
        Opened += OnOpened;
    }

    internal WorkspaceViewModel Workspace => _workspace;

    internal MapCanvas Canvas => _views[_document!].Canvas;

    internal SpritePaletteControl Palette => _views[_document!].Palette;

    internal int LayerAnchor => _document!.LayerAnchor;

    internal IEditorDialogs Dialogs => _dialogs;

    internal AppSettingsStore Settings => _settings;

    internal AssetContextController Assets => _assets;

    internal GraphicViewerWindow? GraphicViewer => _graphicViewer;

    internal TerrainEditorWindow? TerrainEditor => _terrainEditor;

    internal TerrainEditorController? TerrainEditorController => _terrainEditorController;

    internal bool HasViewFor(MapDocumentViewModel document) => _views.ContainsKey(document);

    private MapDocumentViewModel Document => _document!;

    private void OnDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // The workspace only emits Add/Remove/Move, and Move carries the same document in both NewItems and
        // OldItems, so only Add/Remove change the set of hosted documents.
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is not null)
        {
            foreach (MapDocumentViewModel document in e.NewItems)
            {
                _views[document] = CreateView(document);
                document.PropertyChanged += OnAnyDocumentPropertyChanged;
                document.GameDataError += OnDocumentGameDataError;
                document.TerrainError += OnDocumentTerrainError;
            }
        }

        if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems is not null)
        {
            if (e.OldItems.Contains(_dragDocument))
            {
                ClearTabDrag();
            }

            foreach (MapDocumentViewModel document in e.OldItems)
            {
                DocumentView view = _views[document];
                if (ReferenceEquals(CanvasHost.Child, view.Canvas))
                {
                    CanvasHost.Child = null;
                }

                if (ReferenceEquals(PaletteBorder.Child, view.Palette))
                {
                    PaletteBorder.Child = null;
                }

                view.Palette.UnbindScrollBar();
                document.PropertyChanged -= OnAnyDocumentPropertyChanged;
                document.GameDataError -= OnDocumentGameDataError;
                document.TerrainError -= OnDocumentTerrainError;
                view.Canvas.Dispose();
                view.Palette.Dispose();
                _views.Remove(document);
            }
        }
    }

    private void OnWorkspacePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceViewModel.ActiveDocument))
        {
            ActivateDocument(_workspace.ActiveDocument);
        }
    }

    private void OnTabStripSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_tabSelectionRunning || TabStrip.SelectedItem is not MapDocumentViewModel document)
        {
            return;
        }

        if (_commandRunning)
        {
            // The strip already moved its selection on the press; restore agreement with the workspace.
            SelectTabInStrip(_workspace.ActiveDocument);
            return;
        }

        _workspace.Activate(document);
    }

    // A press on the close button must not select the tab it is about to close.
    private void OnTabClosePressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button { DataContext: MapDocumentViewModel document } button &&
            e.GetCurrentPoint(button).Properties.IsMiddleButtonPressed)
        {
            _ = RunCommandAsync(() => _workspace.CloseAsync(document));
        }
    }

    private void OnTabCloseClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MapDocumentViewModel document })
        {
            _ = RunCommandAsync(() => _workspace.CloseAsync(document));
        }
    }

    private void OnTabHeaderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not StackPanel { DataContext: MapDocumentViewModel document } header)
        {
            return;
        }

        PointerPointProperties properties = e.GetCurrentPoint(header).Properties;
        if (properties.IsMiddleButtonPressed)
        {
            e.Handled = true;
            _ = RunCommandAsync(() => _workspace.CloseAsync(document));
            return;
        }

        if (!properties.IsLeftButtonPressed || PressedInsideButton(e.Source as Visual))
        {
            return;
        }

        _dragDocument = document;
        _dragPointer = e.Pointer;
        _dragIndex = _workspace.Documents.IndexOf(document);
        e.Pointer.Capture(header);
    }

    private void OnWindowPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragDocument is not { } document || !ReferenceEquals(_dragPointer, e.Pointer))
        {
            return;
        }

        if (!_workspace.Documents.Contains(document))
        {
            ClearTabDrag();
            return;
        }

        // A Move recreates the tab containers, so the header must be re-resolved on every move.
        if (GetTabHeader(document) is not { } header)
        {
            return;
        }

        int index = _workspace.Documents.IndexOf(document);
        Point position = e.GetPosition(header);
        if (position.Y < 0 || position.Y > header.Bounds.Height)
        {
            return;
        }

        if (index > 0 &&
            GetTabHeader(_workspace.Documents[index - 1]) is { } left &&
            left.TranslatePoint(new Point(left.Bounds.Width / 2, 0), header) is { } leftMid &&
            position.X < leftMid.X)
        {
            _workspace.Move(index, index - 1);
            return;
        }

        if (index + 1 < _workspace.Documents.Count &&
            GetTabHeader(_workspace.Documents[index + 1]) is { } right &&
            right.TranslatePoint(new Point(right.Bounds.Width / 2, 0), header) is { } rightMid &&
            position.X > rightMid.X)
        {
            _workspace.Move(index, index + 1);
        }
    }

    private void OnWindowPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragDocument is null)
        {
            return;
        }

        if (ReferenceEquals(_dragPointer, e.Pointer))
        {
            e.Pointer.Capture(null);
            ClearTabDrag();
        }
    }

    private void OnWindowPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_dragDocument is not null && ReferenceEquals(_dragPointer, e.Pointer))
        {
            ClearTabDrag();
        }
    }

    private void ClearTabDrag()
    {
        _dragDocument = null;
        _dragPointer = null;
    }

    private StackPanel? GetTabHeader(MapDocumentViewModel document)
        => TabStrip.ContainerFromItem(document) is ListBoxItem { } item
            ? item.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(panel => panel.Classes.Contains("tabHeader"))
            : null;

    private static bool PressedInsideButton(Visual? source)
    {
        while (source is { } visual)
        {
            if (visual is Button)
            {
                return true;
            }

            source = visual.GetVisualParent();
        }

        return false;
    }

    private void ActivateDocument(MapDocumentViewModel document)
    {
        if (ReferenceEquals(_document, document))
        {
            return;
        }

        DocumentView? outgoing = _document is { } current ? _views[current] : null;
        outgoing?.Canvas.FinishInteraction(commit: true);
        _document?.CancelPasteMode();
        if (_document is { } previous)
        {
            previous.PropertyChanged -= OnViewModelPropertyChanged;
            previous.CanvasInvalidated -= SyncReadouts;
            previous.GameData?.Changed -= OnGameDataStateChanged;
        }

        document.PropertyChanged += OnViewModelPropertyChanged;
        document.CanvasInvalidated += SyncReadouts;
        document.GameData?.Changed += OnGameDataStateChanged;
        _document = document;
        if (!_tabSelectionRunning)
        {
            SelectTabInStrip(document);
        }

        TabStrip.ScrollIntoView(document);
        DocumentView view = _views[document];
        DataContext = document;
        CanvasHost.Child = view.Canvas;
        PaletteBorder.Child = view.Palette;
        outgoing?.Palette.UnbindScrollBar();
        view.Palette.BindScrollBar(PaletteBar);
        SyncToolButtons();
        SyncLayerRows();
        SyncBrushFields();
        SyncTerrainSelector();
        SyncReadouts();
        SyncAssetDirectory();
        _warpPrefillSelection = null;
        _warpPrefillVersion = -1;
        _prefillSession = document.GameData?.Session;
        _spawnNpcSource = null;
        _warpDestinationSource = null;
        SyncGameDataChrome();
        SyncRightPanel();
        Title = document.Title;
    }

    private void SelectTabInStrip(MapDocumentViewModel document)
    {
        _tabSelectionRunning = true;
        try
        {
            TabStrip.SelectedItem = document;
        }
        finally
        {
            _tabSelectionRunning = false;
        }
    }

    internal static KeyGesture BuildShortcut(Key key, KeyModifiers extra, bool isMacOs)
        => new(key, extra | (isMacOs ? KeyModifiers.Meta : KeyModifiers.Control));

    private DocumentView CreateView(MapDocumentViewModel document)
        => new(new MapCanvas(document, _assets), new SpritePaletteControl(document, _assets));

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        if (e.Key == Key.Escape && _dragDocument is not null)
        {
            int index = _workspace.Documents.IndexOf(_dragDocument!);
            if (index != _dragIndex)
            {
                _workspace.Move(index, _dragIndex);
            }

            _dragPointer?.Capture(null);
            ClearTabDrag();
            e.Handled = true;
            return;
        }

        KeyModifiers modifiers = e.KeyModifiers;
        if (IsPrimaryModifier(modifiers))
        {
            switch (e.Key)
            {
                case Key.N when modifiers == PrimaryModifier:
                    OnNew(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.O when modifiers == PrimaryModifier:
                    OnOpen(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.S when modifiers == PrimaryModifier:
                    OnSave(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.S when modifiers == (PrimaryModifier | KeyModifiers.Shift):
                    OnSaveAs(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.Z when modifiers == PrimaryModifier:
                    OnUndo(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.Z when modifiers == (PrimaryModifier | KeyModifiers.Shift):
                    OnRedo(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.Y when !OperatingSystem.IsMacOS() && modifiers == PrimaryModifier:
                    OnRedo(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;
                case Key.B when modifiers == PrimaryModifier:
                    Document.ShowBlocked = !Document.ShowBlocked;
                    e.Handled = true;
                    break;
                case Key.C when modifiers == PrimaryModifier && e.Source is not TextBox:
                    Document.CopySelection();
                    e.Handled = true;
                    break;
                case Key.V when modifiers == PrimaryModifier && e.Source is not TextBox:
                    Document.PasteSelection();
                    e.Handled = true;
                    break;
                case Key.X when modifiers == PrimaryModifier && e.Source is not TextBox:
                    Document.CutSelection();
                    e.Handled = true;
                    break;
                case Key.N when modifiers == (PrimaryModifier | KeyModifiers.Shift):
                    Document.NightPreview = !Document.NightPreview;
                    e.Handled = true;
                    break;
                case Key.D when modifiers == PrimaryModifier && e.Source is not TextBox:
                    Document.DuplicateSelectedLight();
                    e.Handled = true;
                    break;
            }

            return;
        }

        if (modifiers == KeyModifiers.Shift && e.Source is not TextBox && Document.SelectedLight is not null &&
            e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            NudgeSelectedLight(e.Key, 1);
            e.Handled = true;
            return;
        }

        if (modifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            Canvas.FinishInteraction(commit: false);
            Document.CancelPasteMode();
            Document.ClearGameDataSelection();
            Document.ClearLightSelection();
            e.Handled = true;
            return;
        }

        // Unmodified letters and +/- must reach a focused brush field (e.g. typing a negative number).
        if (e.Source is TextBox)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.P:
                Document.ActiveTool = MapEditTool.Pencil;
                e.Handled = true;
                break;
            case Key.E:
                Document.ActiveTool = MapEditTool.Eraser;
                e.Handled = true;
                break;
            case Key.I:
                Document.ActiveTool = MapEditTool.Eyedropper;
                e.Handled = true;
                break;
            case Key.X:
                Document.ActiveTool = MapEditTool.Blocked;
                e.Handled = true;
                break;
            case Key.V:
                Document.ActiveTool = MapEditTool.Select;
                e.Handled = true;
                break;
            case Key.M:
                Document.ActiveTool = MapEditTool.MultiSelect;
                e.Handled = true;
                break;
            case Key.B:
                Document.ActiveTool = MapEditTool.FloodFill;
                e.Handled = true;
                break;
            case Key.L:
                Document.ActiveTool = MapEditTool.Light;
                e.Handled = true;
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when Document.SelectedLight is not null:
                NudgeSelectedLight(e.Key, LightPresets.SnapStep);
                e.Handled = true;
                break;
            case Key.T:
                if (Document.SelectedTerrainId is { } terrainId)
                {
                    Document.SelectTerrain(terrainId);
                    e.Handled = true;
                }
                break;
            case Key.Delete:
                if (Document.SelectedLight is not null)
                {
                    Document.RemoveSelectedLight();
                }
                else if (Document.GameData!.SelectedSpawn is not null || Document.GameData!.SelectedWarp is not null)
                {
                    Document.RemoveSelectedGameData();
                }
                else
                {
                    Document.DeleteSelection();
                }
                e.Handled = true;
                break;
            case Key.Add or Key.OemPlus:
                Canvas.ZoomStep(zoomIn: true);
                e.Handled = true;
                break;
            case Key.Subtract or Key.OemMinus:
                Canvas.ZoomStep(zoomIn: false);
                e.Handled = true;
                break;
        }
    }

    private void NudgeSelectedLight(Key key, int step)
    {
        (int dx, int dy) = key switch
        {
            Key.Left => (-step, 0),
            Key.Right => (step, 0),
            Key.Up => (0, -step),
            _ => (0, step),
        };
        Document.NudgeSelectedLight(dx, dy);
    }

    private static KeyModifiers PrimaryModifier => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    private static bool IsPrimaryModifier(KeyModifiers modifiers) => (modifiers & PrimaryModifier) != 0;

    private void OnTabShortcutKeyDown(object? sender, KeyEventArgs e)
    {
        if (!IsPrimaryModifier(e.KeyModifiers))
        {
            return;
        }

        switch (e.Key)
        {
            case Key.T when e.KeyModifiers == PrimaryModifier:
                _ = RunCommandAsync(() => _workspace.NewAsync());
                e.Handled = true;
                break;
            case Key.W when e.KeyModifiers == PrimaryModifier:
                _ = RunCommandAsync(() => _workspace.CloseAsync(_document!));
                e.Handled = true;
                break;
            case Key.Tab when e.KeyModifiers == (PrimaryModifier | KeyModifiers.Shift):
                CycleTab(-1);
                e.Handled = true;
                break;
            case Key.Tab when e.KeyModifiers == PrimaryModifier:
                CycleTab(1);
                e.Handled = true;
                break;
            case Key.D1 or Key.D2 or Key.D3 or Key.D4 or Key.D5 or Key.D6 or Key.D7 or Key.D8
                 or Key.NumPad1 or Key.NumPad2 or Key.NumPad3 or Key.NumPad4 or Key.NumPad5
                 or Key.NumPad6 or Key.NumPad7 or Key.NumPad8 when e.KeyModifiers == PrimaryModifier:
                ActivateTabByIndex(DigitIndex(e.Key));
                e.Handled = true;
                break;
            case Key.D9 or Key.NumPad9 when e.KeyModifiers == PrimaryModifier:
                ActivateTabByIndex(_workspace.Documents.Count);
                e.Handled = true;
                break;
        }
    }

    // D1–D8 and NumPad1–8 are contiguous in Avalonia's Key enum, with the NumPad values above D8.
    private static int DigitIndex(Key key)
        => key <= Key.D8 ? key - Key.D1 + 1 : key - Key.NumPad1 + 1;

    private void CycleTab(int direction)
    {
        if (_commandRunning)
        {
            return;
        }

        var documents = _workspace.Documents;
        if (documents.Count < 2)
        {
            return;
        }

        int index = documents.IndexOf(_document!);
        _workspace.Activate(documents[(index + direction + documents.Count) % documents.Count]);
    }

    private void ActivateTabByIndex(int oneBasedIndex)
    {
        if (_commandRunning)
        {
            return;
        }

        var documents = _workspace.Documents;
        if (oneBasedIndex < 1 || oneBasedIndex > documents.Count)
        {
            return;
        }

        _workspace.Activate(documents[oneBasedIndex - 1]);
    }

    private void ApplyHotKeys()
    {
        bool isMac = OperatingSystem.IsMacOS();
        NewCommand.HotKey = BuildShortcut(Key.N, KeyModifiers.None, isMac);
        OpenCommand.HotKey = BuildShortcut(Key.O, KeyModifiers.None, isMac);
        SaveCommand.HotKey = BuildShortcut(Key.S, KeyModifiers.None, isMac);
        SaveAsCommand.HotKey = BuildShortcut(Key.S, KeyModifiers.Shift, isMac);
        UndoCommand.HotKey = BuildShortcut(Key.Z, KeyModifiers.None, isMac);
        NightPreviewMenuItem.InputGesture = BuildShortcut(Key.N, KeyModifiers.Shift, isMac);
        if (isMac)
        {
            RedoCommand.HotKey = BuildShortcut(Key.Z, KeyModifiers.Shift, isMac);
        }
        else
        {
            RedoCommand.HotKey = BuildShortcut(Key.Y, KeyModifiers.None, isMac);
        }
    }

    private void OnResize(object? sender, RoutedEventArgs e)
        => _ = RunCommandAsync(async () =>
        {
            MapTileRectangle? window = await _dialogs.ShowResizeMapAsync(Document.Session.Document, Document.PlanResize);
            if (window is { } value)
            {
                Document.ResizeMap(value);
            }
        });

    private void OnNew(object? sender, RoutedEventArgs e) => _ = RunCommandAsync(() => _workspace.NewAsync());

    private void OnOpen(object? sender, RoutedEventArgs e) => _ = RunCommandAsync(() => _workspace.OpenAsync());

    private void OnSave(object? sender, RoutedEventArgs e) => _ = RunCommandAsync(() => Document.SaveAsync());

    private void OnSaveAs(object? sender, RoutedEventArgs e) => _ = RunCommandAsync(() => Document.SaveAsAsync());

    private void OnExit(object? sender, RoutedEventArgs e) => Close();

    private void OnUndo(object? sender, RoutedEventArgs e)
    {
        Canvas.FinishInteraction(commit: true);
        Document.Undo();
    }

    private void OnRedo(object? sender, RoutedEventArgs e)
    {
        Canvas.FinishInteraction(commit: true);
        Document.Redo();
    }

    private void OnToolCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { IsChecked: true })
        {
            OnToolChecked(sender, e);
        }
        else
        {
            OnToolUnchecked(sender, e);
        }
    }

    private void OnToolChecked(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string name } && Enum.TryParse(name, out MapEditTool tool))
        {
            if (tool == MapEditTool.Terrain)
            {
                // The Terrain tool cannot activate without a selection; snap the button back instead of throwing.
                if (Document.SelectedTerrainId is not { } terrainId)
                {
                    ((ToggleButton)sender).IsChecked = false;
                    return;
                }

                Document.SelectTerrain(terrainId);
                return;
            }

            Document.ActiveTool = tool;
        }
    }

    private void OnTerrainSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (TerrainCombo.SelectedItem is not TerrainChoice choice || choice.Id == Document.SelectedTerrainId)
        {
            return;
        }

        Document.SelectTerrain(choice.Id);
    }

    private void OnTerrainAdd(object? sender, RoutedEventArgs e)
        => _ = RunCommandAsync(async () =>
        {
            if (await EnsureTerrainEditorAsync() is { } editor)
            {
                editor.ViewModel.AddTerrain();
            }
        });

    private void OnTerrainEdit(object? sender, RoutedEventArgs e)
        => _ = RunCommandAsync(async () =>
        {
            if (Document.SelectedTerrainId is not { } terrainId || await EnsureTerrainEditorAsync() is not { } editor)
            {
                return;
            }

            editor.ViewModel.SelectedTerrain = editor.ViewModel.Terrains.FirstOrDefault(item => item.Id == terrainId);
        });

    private async Task<TerrainEditorWindow?> EnsureTerrainEditorAsync()
    {
        if (_terrainEditor is { } editor)
        {
            editor.Activate();
            return editor;
        }

        if (!_assets.Current.IsAvailable)
        {
            await _dialogs.ShowErrorAsync(new ErrorPresentation("Terrain editor", "Load an asset directory before editing terrains."));
            return null;
        }

        AssetContext context = _assets.Current;
        var controller = _terrainEditorFactory(context);
        var window = new TerrainEditorWindow(controller, _dialogs, context);
        window.Closed += OnTerrainEditorClosed;
        _terrainEditorController = controller;
        _terrainEditor = window;
        window.Show(this);
        return window;
    }

    private void OnTerrainEditorClosed(object? sender, EventArgs e)
    {
        if (sender is TerrainEditorWindow editor)
        {
            editor.Closed -= OnTerrainEditorClosed;
        }

        if (ReferenceEquals(_terrainEditor, sender))
        {
            _terrainEditor = null;
            _terrainEditorController?.Dispose();
            _terrainEditorController = null;
            _terrainDiscardDeferred = false;
        }
    }

    private void OnToolUnchecked(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string tag } &&
            Document.GameData!.ActiveTool == GameDataTool.None &&
            Enum.TryParse<MapEditTool>(tag, out MapEditTool tool) &&
            tool == Document.ActiveTool)
        {
            ((ToggleButton)sender).IsChecked = true;
        }
    }

    private void OnGameToolCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { IsChecked: true })
        {
            OnGameToolChecked(sender, e);
        }
        else
        {
            OnGameToolUnchecked(sender, e);
        }
    }

    private void OnGameToolChecked(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string name } && Enum.TryParse(name, out GameDataTool tool))
        {
            Document.GameData!.ActiveTool = tool;
        }
    }

    private void OnGameToolUnchecked(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string name } &&
            Enum.TryParse(name, out GameDataTool tool) &&
            Document.GameData!.ActiveTool == tool)
        {
            ((ToggleButton)sender).IsChecked = true;
        }
    }

    private void OnConnect(object? sender, RoutedEventArgs e)
        => _ = RunCommandAsync(async () =>
        {
            if (_workspace.Commands.IsConnected)
            {
                await _workspace.Commands.DisconnectAsync();
            }
            else
            {
                await _workspace.Commands.ConnectAsync();
            }
        });

    private void OnPull(object? sender, RoutedEventArgs e)
        => _ = RunCommandAsync(() => _workspace.Commands.PullAsync(Document));

    private void OnPush(object? sender, RoutedEventArgs e)
        => _ = RunCommandAsync(() => _workspace.Commands.PushAsync(Document));

    private void OnUseSelectedTile(object? sender, RoutedEventArgs e)
    {
        if (ResolveUseSelectedTileSource() is not { SelectedX: { } x, SelectedY: { } y })
        {
            return;
        }

        WarpDestinationX.Text = x.ToString();
        WarpDestinationY.Text = y.ToString();
        Document.CommitWarpDestinationCoordinates(x, y);
    }

    private MapDocumentViewModel? ResolveUseSelectedTileSource()
    {
        DocumentGameDataState state = Document.GameData!;
        if (state.Session is not { } session)
        {
            return null;
        }

        int? destinationMapId = state.SelectedWarp is { } warpIndex && warpIndex < session.Edits.Warps.Count
            ? session.Edits.Warps[warpIndex].WarpId
            : state.SelectedDestinationMapId;
        if (destinationMapId is not { } mapId)
        {
            return null;
        }

        MapDocumentViewModel? match = null;
        foreach (MapDocumentViewModel candidate in _workspace.Documents)
        {
            if (candidate.GameData?.Session is not { } candidateSession ||
                !string.Equals(candidateSession.SpreadsheetId, session.SpreadsheetId, StringComparison.Ordinal) ||
                candidateSession.MapId != mapId)
            {
                continue;
            }

            if (candidate.SelectedX is not { } x || candidate.SelectedY is not { } y ||
                x < 0 || x >= candidate.MapWidth || y < 0 || y >= candidate.MapHeight)
            {
                continue;
            }

            if (match is not null)
            {
                return null;
            }

            match = candidate;
        }

        return match;
    }

    private void SyncUseSelectedTileButton()
        => WarpUseSelectedTileButton.IsEnabled = ResolveUseSelectedTileSource() is not null;

    private void OnAnyDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MapDocumentViewModel.SelectedX) or nameof(MapDocumentViewModel.SelectedY))
        {
            SyncUseSelectedTileButton();
        }
    }

    private void OnDocumentGameDataError(ErrorPresentation error) => _ = _dialogs.ShowErrorAsync(error);

    private void OnDocumentTerrainError(ErrorPresentation error) => _ = _dialogs.ShowErrorAsync(error);

    private void OnSpawnNpcPickerChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != SearchPickerControl<NpcAppearance>.SelectedItemProperty)
        {
            return;
        }

        NpcAppearance selected = SpawnNpcPicker.SelectedItem;
        if (selected != default)
        {
            Document.CommitSpawnNpc(selected.NpcId);
        }
        else if (Document.GameData!.SelectedSpawn is null)
        {
            Document.GameData.SelectedNpcId = null;
        }
    }

    private void OnSpawnCanMoveCheckChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != ToggleButton.IsCheckedProperty)
        {
            return;
        }

        Document.CommitSpawnCanMove(SpawnCanMoveCheck.IsChecked switch
        {
            true => SpawnMoveOverride.Movable,
            false => SpawnMoveOverride.Stationary,
            _ => SpawnMoveOverride.Default,
        });
    }

    private void OnSpawnFacingComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (SpawnFacingCombo.SelectedIndex < 0)
        {
            return;
        }

        Document.CommitSpawnFacing((SpawnFacingOverride)SpawnFacingCombo.SelectedIndex);
    }

    private void OnWarpDestinationPickerChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != SearchPickerControl<MapReference>.SelectedItemProperty)
        {
            return;
        }

        MapReference selected = WarpDestinationPicker.SelectedItem;
        if (selected != default)
        {
            Document.CommitWarpDestinationMap(selected.MapId);
        }
        else if (Document.GameData!.SelectedWarp is null)
        {
            Document.GameData.SelectedDestinationMapId = null;
        }

        SyncUseSelectedTileButton();
    }

    private void OnWarpDestinationFieldLostFocus(object? sender, RoutedEventArgs e) => CommitWarpDestinationFields();

    private void OnWarpDestinationFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitWarpDestinationFields();
            e.Handled = true;
        }
    }

    private void CommitWarpDestinationFields()
    {
        bool xOk = int.TryParse(WarpDestinationX.Text, out int x) && x >= 0;
        bool yOk = int.TryParse(WarpDestinationY.Text, out int y) && y >= 0;
        WarpDestinationX.BorderBrush = xOk ? null : FieldErrorBrush;
        WarpDestinationY.BorderBrush = yOk ? null : FieldErrorBrush;
        if (!xOk || !yOk)
        {
            (xOk ? WarpDestinationY : WarpDestinationX).Focus();
            return;
        }

        Document.CommitWarpDestinationCoordinates(x, y);
    }

    private void OnWarpDestinationFieldTextChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty)
        {
            return;
        }

        WarpDestinationX.BorderBrush = int.TryParse(WarpDestinationX.Text, out int x) && x >= 0 ? null : FieldErrorBrush;
        WarpDestinationY.BorderBrush = int.TryParse(WarpDestinationY.Text, out int y) && y >= 0 ? null : FieldErrorBrush;
    }

    private bool InBounds(int x, int y)
        => x >= 0 && x < Document.MapWidth && y >= 0 && y < Document.MapHeight;

    private void OnWindowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Document.PasteMode && e.Source is not MapCanvas)
        {
            Document.CancelPasteMode();
        }
    }

    private void OnLayerRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { Tag: string tag } || !int.TryParse(tag, out int layer))
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        KeyModifiers modifiers = e.KeyModifiers;
        LayerClickMode mode = modifiers.HasFlag(KeyModifiers.Control)
            ? LayerClickMode.Toggle
            : modifiers.HasFlag(KeyModifiers.Shift)
                ? LayerClickMode.Range
                : LayerClickMode.Plain;

        (Document.SelectedLayers, Document.LayerAnchor) = LayerSelection.Apply(Document.SelectedLayers, Document.LayerAnchor, layer, mode);
        e.Handled = true;
    }

    private void OnLayerVisibilityChanged(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string tag } && int.TryParse(tag, out int layer))
        {
            byte mask = Document.LayerVisibility;
            mask = (byte)(mask & ~(1 << layer));
            if (sender is CheckBox { IsChecked: true })
            {
                mask |= (byte)(1 << layer);
            }

            Document.LayerVisibility = mask;
        }
    }

    private void OnBrushFieldTextChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty)
        {
            OnBrushFieldChanged();
        }
    }

    private void OnBrushFieldChanged()
    {
        bool sheetValid = int.TryParse(BrushSheet.Text, out int sheet);
        bool graphicValid = int.TryParse(BrushGraphic.Text, out int graphic);
        BrushSheet.BorderBrush = sheetValid ? null : FieldErrorBrush;
        BrushGraphic.BorderBrush = graphicValid ? null : FieldErrorBrush;
        BrushValidationError.IsVisible = !(sheetValid && graphicValid);
        if (!sheetValid || !graphicValid)
        {
            return;
        }

        MapTileLayer brush = new(sheet, graphic);
        if (Document.Brush != brush)
        {
            Document.Brush = brush;
        }
    }

    private void OnLoadAssets(object? sender, RoutedEventArgs e)
        => _ = RunCommandAsync(async () =>
        {
            string? picked = await _dialogs.PickAssetDirectoryAsync();
            if (picked is { } directory)
            {
                await TryOpenAssetsAsync(directory);
            }
        }, preserveInteraction: true);

    private void OnGraphicViewer(object? sender, RoutedEventArgs e) => _ = RunCommandAsync(OpenGraphicViewerAsync);

    private async Task OpenGraphicViewerAsync()
    {
        if (_graphicViewer is { } viewer)
        {
            viewer.Activate();
            return;
        }

        GraphicViewerAvailability availability = _assets.Current.GraphicViewerAvailability;
        if (!availability.IsAvailable)
        {
            await _dialogs.ShowErrorAsync(new ErrorPresentation("Graphic Viewer", availability.Diagnostic!));
            return;
        }

        var window = new GraphicViewerWindow(_assets);
        window.Closed += OnGraphicViewerClosed;
        _graphicViewer = window;
        window.Show(this);
    }

    private void OnGraphicViewerClosed(object? sender, EventArgs e)
    {
        if (sender is GraphicViewerWindow viewer)
        {
            viewer.Closed -= OnGraphicViewerClosed;
        }

        if (ReferenceEquals(_graphicViewer, sender))
        {
            _graphicViewer = null;
        }
    }

    private void OnThemeSelected(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string tag } || !Enum.TryParse(tag, out AppTheme theme))
        {
            return;
        }

        if (theme == _theme)
        {
            SyncThemeMenu();
            return;
        }

        ApplyTheme(theme);
        try
        {
            _settings.Update(current => current with { Theme = theme });
        }
        catch (AppSettingsException)
        {
            // A settings file that cannot be written must not break the running session.
        }
    }

    private void ApplyTheme(AppTheme theme)
    {
        _theme = theme;
        ThemeVariant variant = theme == AppTheme.Light ? ThemeVariant.Light : ThemeVariant.Dark;
        RequestedThemeVariant = variant;
        // Dialogs are separate top-level windows, so the variant has to reach the application too.
        if (Application.Current is { } application)
        {
            application.RequestedThemeVariant = variant;
        }

        SyncThemeMenu();
    }

    private void SyncThemeMenu()
    {
        DarkThemeMenuItem.IsChecked = _theme == AppTheme.Dark;
        LightThemeMenuItem.IsChecked = _theme == AppTheme.Light;
    }

    private void OnOpened(object? sender, EventArgs e) => _ = RunCommandAsync(InitializeAssetsAsync);

    private async Task InitializeAssetsAsync()
    {
        AppSettings settings;
        try
        {
            settings = _settings.Load();
        }
        catch (OutOfMemoryException)
        {
            throw;
        }
        catch (Exception ex)
        {
            await ShowFatalErrorAsync("Settings", ex.Message);
            settings = new AppSettings(null);
        }

        if (settings.AssetDirectory is { } configured && await TryOpenAssetsAsync(configured))
        {
            return;
        }

        string? picked = await _dialogs.PickAssetDirectoryAsync();
        if (picked is { } directory)
        {
            await TryOpenAssetsAsync(directory);
        }
    }

    private async Task<bool> TryOpenAssetsAsync(string path)
    {
        if (_closed)
        {
            return false;
        }

        if (!_assets.TryPrepareOpen(path, out PreparedAssetContext? candidate, out Exception? failure) ||
            candidate is null)
        {
            await ShowAssetLoadErrorAsync(path, failure);
            return false;
        }

        try
        {
            using TerrainOperationLease operation = await _assets.Gate.AcquireAsync();
            if (!await ResolveTerrainEditorForRootSwapAsync(operation))
            {
                return false;
            }

            candidate.Dispose();
            if (!_assets.TryPrepareOpen(path, out PreparedAssetContext? refreshed, out Exception? refreshFailure) ||
                refreshed is null)
            {
                await ShowAssetLoadErrorAsync(path, refreshFailure);
                return false;
            }

            try
            {
                TerrainEditorRebind? rebind = _terrainEditorController is { } controller
                    ? new TerrainEditorRebind(controller, refreshed)
                    : null;
                Canvas.FinishInteractionForRootSwap();
                _assets.CommitPreparedOpen(operation, refreshed, rebind);
            }
            finally
            {
                refreshed.Dispose();
            }

            ApplyDeferredTerrainDiscard();
            SyncAssetDirectory();
            return true;
        }
        finally
        {
            candidate.Dispose();
        }
    }

    private async Task ShowAssetLoadErrorAsync(string path, Exception? failure)
        => await _dialogs.ShowErrorAsync(new ErrorPresentation("Load assets", failure is { } ex ? $"{path}: {ex.Message}" : path));

    private async Task<bool> ResolveTerrainEditorForRootSwapAsync(TerrainOperationLease operation)
    {
        TerrainEditorController? controller = _terrainEditorController;
        if (controller is null || !controller.ViewModel.IsDirty)
        {
            return true;
        }

        DirtyChoice choice = await _dialogs.ShowDirtyAsync("Terrain");
        if (!ReferenceEquals(_terrainEditorController, controller))
        {
            return true;
        }

        switch (choice)
        {
            case DirtyChoice.Save:
                await controller.SaveWithLeaseAsync(operation);
                return !controller.ViewModel.IsDirty;
            case DirtyChoice.Discard:
                _terrainDiscardDeferred = true;
                return true;
            default:
                return false;
        }
    }

    private async Task<bool> ResolveTerrainEditorCloseAsync()
    {
        TerrainEditorController? controller = _terrainEditorController;
        if (controller is null)
        {
            return true;
        }

        while (true)
        {
            if (!ReferenceEquals(_terrainEditorController, controller))
            {
                return true;
            }

            if (controller.Gate.IsBusy)
            {
                await controller.Gate.Completion;
                continue;
            }

            if (!controller.ViewModel.IsDirty)
            {
                return true;
            }

            DirtyChoice choice = await _dialogs.ShowDirtyAsync("Terrain");
            if (!ReferenceEquals(_terrainEditorController, controller))
            {
                return true;
            }

            switch (choice)
            {
                case DirtyChoice.Save:
                    await controller.SaveAsync();
                    return !controller.ViewModel.IsDirty;
                case DirtyChoice.Discard:
                    _terrainDiscardDeferred = true;
                    return true;
                default:
                    return false;
            }
        }
    }

    private void ApplyDeferredTerrainDiscard()
    {
        if (!_terrainDiscardDeferred)
        {
            return;
        }

        _terrainDiscardDeferred = false;
        _terrainEditorController?.ViewModel.Revert();
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // A modal command is on screen; its continuation would resume after Closed, so the close must wait.
        if (_commandRunning)
        {
            e.Cancel = true;
            return;
        }

        Canvas.FinishInteraction(commit: true);
        if (_closeApproved)
        {
            return;
        }

        e.Cancel = true;
        if (_closeGuardRunning)
        {
            return;
        }

        _closeGuardRunning = true;
        bool approved;
        try
        {
            approved = await ResolveTerrainEditorCloseAsync();
            if (approved)
            {
                approved = await _workspace.CloseAllAsync();
            }

            if (approved)
            {
                ApplyDeferredTerrainDiscard();
            }
        }
        catch (OutOfMemoryException)
        {
            throw;
        }
        catch (Exception ex)
        {
            await ShowFatalErrorAsync("Close", ex.Message);
            approved = false;
        }
        finally
        {
            _closeGuardRunning = false;
        }

        if (approved)
        {
            _closeApproved = true;
            Close();
        }
    }

    private async Task RunCommandAsync(Func<Task> command, bool preserveInteraction = false)
    {
        if (_commandRunning)
        {
            return;
        }

        _commandRunning = true;
        try
        {
            if (!preserveInteraction)
            {
                Canvas.FinishInteraction(commit: true);
            }

            await command();
        }
        catch (OutOfMemoryException)
        {
            throw;
        }
        catch (Exception ex)
        {
            await ShowFatalErrorAsync("Error", ex.Message);
        }
        finally
        {
            _commandRunning = false;
        }
    }

    private async Task ShowFatalErrorAsync(string title, string message)
    {
        try
        {
            await _dialogs.ShowErrorAsync(new ErrorPresentation(title, message));
        }
        catch (OutOfMemoryException)
        {
            throw;
        }
        catch
        {
            // The error dialog is the last resort; a failure there must not take the app down.
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MapDocumentViewModel.Title):
                Title = Document.Title;
                break;
            case nameof(MapDocumentViewModel.ActiveTool):
                SyncToolButtons();
                SyncRightPanel();
                break;
            case nameof(MapDocumentViewModel.CurrentLight):
            case nameof(MapDocumentViewModel.SelectedLight):
                if (LightProperties.IsVisible)
                {
                    SyncLightProperties();
                }
                break;
            case nameof(MapDocumentViewModel.SelectedLayers):
                if ((Document.SelectedLayers & (1 << Document.LayerAnchor)) == 0)
                {
                    Document.LayerAnchor = Document.TopLayer;
                }
                SyncLayerRows();
                break;
            case nameof(MapDocumentViewModel.LayerVisibility):
            case nameof(MapDocumentViewModel.LightsSelected):
            case nameof(MapDocumentViewModel.ShowLights):
                SyncLayerRows();
                break;
            case nameof(MapDocumentViewModel.Brush):
                SyncBrushFields();
                break;
            case nameof(MapDocumentViewModel.TerrainAvailability):
            case nameof(MapDocumentViewModel.SelectedTerrainId):
                SyncTerrainSelector();
                break;
            case nameof(MapDocumentViewModel.HoverX):
            case nameof(MapDocumentViewModel.HoverY):
            case nameof(MapDocumentViewModel.SelectedX):
            case nameof(MapDocumentViewModel.SelectedY):
            case nameof(MapDocumentViewModel.ZoomPercent):
            case nameof(MapDocumentViewModel.MapWidth):
            case nameof(MapDocumentViewModel.MapHeight):
                SyncReadouts();
                break;
        }
    }

    private void SyncToolButtons()
    {
        GameDataTool gameTool = Document.GameData!.ActiveTool;
        PencilTool.IsChecked = gameTool == GameDataTool.None && Document.ActiveTool == MapEditTool.Pencil;
        EraserTool.IsChecked = gameTool == GameDataTool.None && Document.ActiveTool == MapEditTool.Eraser;
        EyedropperTool.IsChecked = gameTool == GameDataTool.None && Document.ActiveTool == MapEditTool.Eyedropper;
        BlockedTool.IsChecked = gameTool == GameDataTool.None && Document.ActiveTool == MapEditTool.Blocked;
        SelectTool.IsChecked = gameTool == GameDataTool.None && Document.ActiveTool == MapEditTool.Select;
        MultiSelectTool.IsChecked = gameTool == GameDataTool.None && Document.ActiveTool == MapEditTool.MultiSelect;
        FloodFillTool.IsChecked = gameTool == GameDataTool.None && Document.ActiveTool == MapEditTool.FloodFill;
        TerrainTool.IsChecked = gameTool == GameDataTool.None && Document.ActiveTool == MapEditTool.Terrain;
        LightTool.IsChecked = gameTool == GameDataTool.None && Document.ActiveTool == MapEditTool.Light;
        SpawnTool.IsChecked = gameTool == GameDataTool.Spawn;
        WarpTool.IsChecked = gameTool == GameDataTool.Warp;
    }

    private void OnGameDataStateChanged()
    {
        GameDataSyncSession? session = Document.GameData?.Session;
        if (!ReferenceEquals(_prefillSession, session))
        {
            _prefillSession = session;
            _warpPrefillSelection = null;
            _warpPrefillVersion = -1;
            _spawnNpcSource = null;
            _warpDestinationSource = null;
            SpawnNpcPicker.SelectedItem = default;
            WarpDestinationPicker.SelectedItem = default;
        }

        SyncToolButtons();
        SyncRightPanel();
        SyncGameDataChrome();
    }

    private void SyncGameDataChrome()
    {
        ConnectCommand.Header = _workspace.Commands.IsConnected ? "Disconnect" : "Connect";
        PullCommand.IsEnabled = _workspace.Commands.CanPull;
        PushCommand.IsEnabled = _workspace.Commands.CanPush(Document);
        SyncPreviewStatus();
    }

    private void SyncPreviewStatus()
    {
        DocumentGameDataState state = Document.GameData!;
        if (!state.PreviewMode)
        {
            Document.SetPreviewStatus(null);
            return;
        }

        AppearanceAvailability availability = _assets.Current.AppearanceAvailability;
        Document.SetPreviewStatus(availability.IsAvailable
            ? "Art preview active"
            : $"Art preview unavailable: {availability.Diagnostic}");
    }

    private void SyncRightPanel()
    {
        DocumentGameDataState state = Document.GameData!;
        bool showSpawn = state.ActiveTool == GameDataTool.Spawn;
        bool showWarp = state.ActiveTool == GameDataTool.Warp;
        bool warpWasVisible = WarpProperties.IsVisible;
        bool showLight = state.ActiveTool == GameDataTool.None && Document.ActiveTool == MapEditTool.Light;
        RightPanel.IsVisible = !showSpawn && !showWarp && !showLight;
        SpawnProperties.IsVisible = showSpawn;
        WarpProperties.IsVisible = showWarp;
        LightProperties.IsVisible = showLight;
        if (showLight)
        {
            SyncLightProperties();
        }

        // Reassigning Items rebuilds the picker list (Clear + re-add), which re-enters the
        // ListBox selection model if it happens while a selection operation is still
        // committing (e.g. from the click that just changed the selection). The sources
        // only change identity when a pull replaces them, so only rebuild then.
        IReadOnlyDictionary<int, NpcAppearance>? npcSource = state.Session?.Npcs;
        if (!ReferenceEquals(_spawnNpcSource, npcSource))
        {
            _spawnNpcSource = npcSource;
            SpawnNpcPicker.Items = npcSource?.Values.OrderBy(npc => npc.NpcId).ToList() ?? new List<NpcAppearance>();
        }

        IReadOnlyList<MapReference>? mapSource = state.Session?.Maps;
        if (!ReferenceEquals(_warpDestinationSource, mapSource))
        {
            _warpDestinationSource = mapSource;
            WarpDestinationPicker.Items = mapSource ?? Array.Empty<MapReference>();
        }
        if (showSpawn)
        {
            SyncSpawnProperties(state);
        }

        if (showWarp)
        {
            SyncWarpProperties(state, warpWasVisible);
        }
        else
        {
            _warpPrefillSelection = null;
            _warpPrefillVersion = -1;
        }
    }

    private void SyncSpawnProperties(DocumentGameDataState state)
    {
        if (state.SelectedSpawn is { } index && state.Session is { } session && index < session.Edits.Spawns.Count)
        {
            NpcSpawnRow spawn = session.Edits.Spawns[index];
            SpawnModeText.Text = $"Editing spawn at ({spawn.MapX}, {spawn.MapY}) · Esc to deselect";
            if (session.Npcs.TryGetValue(spawn.NpcId, out NpcAppearance npc))
            {
                SpawnNpcPicker.SelectedItem = npc;
            }

            bool editable = SpawnPropertiesJson.TryRead(spawn.Properties, out SpawnMoveOverride move);
            SpawnCanMoveCheck.IsEnabled = editable;
            SpawnCanMoveWarning.IsVisible = !editable;
            SpawnCanMoveCheck.IsChecked = editable ? ToIsChecked(move) : null;

            bool facingEditable = SpawnPropertiesJson.TryReadFacing(spawn.Properties, out SpawnFacingOverride facing);
            SpawnFacingCombo.IsEnabled = facingEditable;
            SpawnFacingWarning.IsVisible = !facingEditable;
            SpawnFacingCombo.SelectedIndex = (int)facing;
        }
        else
        {
            SpawnModeText.Text = "Placing new spawns";
            NpcAppearance brush = default;
            if (state.SelectedNpcId is { } npcId && state.Session is { } brushSession)
            {
                brushSession.Npcs.TryGetValue(npcId, out brush);
            }

            if (SpawnNpcPicker.SelectedItem != brush)
            {
                SpawnNpcPicker.SelectedItem = brush;
            }

            SpawnCanMoveCheck.IsEnabled = true;
            SpawnCanMoveWarning.IsVisible = false;
            SpawnCanMoveCheck.IsChecked = ToIsChecked(state.SelectedCanMove ?? SpawnMoveOverride.Default);

            SpawnFacingCombo.IsEnabled = true;
            SpawnFacingWarning.IsVisible = false;
            SpawnFacingCombo.SelectedIndex = (int)(state.SelectedFacing ?? SpawnFacingOverride.Default);
        }
    }

    private static bool? ToIsChecked(SpawnMoveOverride value) => value switch
    {
        SpawnMoveOverride.Movable => true,
        SpawnMoveOverride.Stationary => false,
        _ => null,
    };

    private void SyncWarpProperties(DocumentGameDataState state, bool wasVisible)
    {
        WarpModeText.Text = state.SelectedWarp is { } selected && state.Session is { } selectedSession && selected < selectedSession.Edits.Warps.Count
            ? $"Editing warp at ({selectedSession.Edits.Warps[selected].MapX}, {selectedSession.Edits.Warps[selected].MapY}) · Esc to deselect"
            : "Placing new warps";
        long version = state.Session?.Edits.HistoryVersion ?? -1;
        if (wasVisible && state.SelectedWarp == _warpPrefillSelection && version == _warpPrefillVersion)
        {
            return;
        }

        _warpPrefillSelection = state.SelectedWarp;
        _warpPrefillVersion = version;
        if (state.SelectedWarp is { } index && state.Session is { } session && index < session.Edits.Warps.Count)
        {
            WarpRow warp = session.Edits.Warps[index];
            if (session.Maps.FirstOrDefault(map => map.MapId == warp.WarpId) is { } destination)
            {
                WarpDestinationPicker.SelectedItem = destination;
            }
            WarpDestinationX.Text = warp.WarpX.ToString();
            WarpDestinationY.Text = warp.WarpY.ToString();
            WarpDestinationX.BorderBrush = null;
            WarpDestinationY.BorderBrush = null;
        }
        else
        {
            MapReference brush = state.SelectedDestinationMapId is { } mapId && state.Session is { } brushSession
                ? brushSession.Maps.FirstOrDefault(map => map.MapId == mapId)
                : default;
            if (WarpDestinationPicker.SelectedItem != brush)
            {
                WarpDestinationPicker.SelectedItem = brush;
            }

            WarpDestinationX.Text = state.PendingDestinationX?.ToString() ?? string.Empty;
            WarpDestinationY.Text = state.PendingDestinationY?.ToString() ?? string.Empty;
            WarpDestinationX.BorderBrush = null;
            WarpDestinationY.BorderBrush = null;
        }
    }

    private void SyncLayerRows()
    {
        byte selection = Document.SelectedLayers;
        byte visibility = Document.LayerVisibility;
        for (int layer = 0; layer < MapDocument.LayerCount; layer++)
        {
            _layerRows[layer].Background = (selection & (1 << layer)) != 0 ? SelectedRowBrush : Brushes.Transparent;
            _layerVisibleChecks[layer].IsChecked = (visibility & (1 << layer)) != 0;
        }

        LightsRow.Background = Document.LightsSelected ? SelectedRowBrush : Brushes.Transparent;
        LightsVisibleCheck.IsChecked = Document.ShowLights;
    }

    private void OnLightsRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Document.LightsSelected = !Document.LightsSelected;
        e.Handled = true;
    }

    private void OnLightsVisibilityChanged(object? sender, RoutedEventArgs e)
        => Document.ShowLights = LightsVisibleCheck.IsChecked == true;

    private void SyncBrushFields()
    {
        MapTileLayer brush = Document.Brush;
        if (brush.Sheet.ToString() != BrushSheet.Text)
        {
            BrushSheet.Text = brush.Sheet.ToString();
        }

        if (brush.Graphic.ToString() != BrushGraphic.Text)
        {
            BrushGraphic.Text = brush.Graphic.ToString();
        }

        BrushValidationError.IsVisible = false;
        BrushSheet.BorderBrush = null;
        BrushGraphic.BorderBrush = null;
    }

    private void SyncTerrainSelector()
    {
        if (!ReferenceEquals(TerrainCombo.DataContext, Document))
        {
            return;
        }

        TerrainCatalogLoadResult? terrain = Document.TerrainAvailability;
        TerrainCombo.IsEnabled = terrain is { IsValid: true, Catalog: not null };
        TerrainDiagnosticText.Text = terrain?.Diagnostic ?? string.Empty;
        TerrainDiagnosticText.IsVisible = terrain?.Diagnostic is not null;
        TerrainAddButton.IsEnabled = terrain is null || terrain.CanAuthor;
        TerrainEditButton.IsEnabled = Document.SelectedTerrainId is not null;
        TerrainChoice? selected = Document.SelectedTerrainId is { } selectedId
            ? Document.Terrains.FirstOrDefault(terrainChoice => terrainChoice.Id == selectedId)
            : null;
        if (!ReferenceEquals(TerrainCombo.SelectedItem, selected))
        {
            TerrainCombo.SelectedItem = selected;
        }

        // The ItemsSource binding can apply the list after this sync runs (initial
        // asset load), and a selection made before the items exist is discarded.
        if (!ReferenceEquals(TerrainCombo.SelectedItem, selected) && TerrainCombo.Items.Count == 0)
        {
            Dispatcher.UIThread.Post(SyncTerrainSelector);
        }
    }

    private void SyncReadouts()
    {
        HoverText.Text = Document.HoverX is { } hoverX && Document.HoverY is { } hoverY
            ? $"{hoverX}, {hoverY}"
            : "—";
        ZoomText.Text = $"{Document.ZoomPercent}%";
        SizeText.Text = $"{Document.MapWidth} × {Document.MapHeight}";
        WarpUseSelectedTileButton.IsEnabled = ResolveUseSelectedTileSource() is not null;
        if (Document.SelectedX is { } selectedX && Document.SelectedY is { } selectedY &&
            selectedX >= 0 && selectedX < Document.MapWidth &&
            selectedY >= 0 && selectedY < Document.MapHeight)
        {
            MapTile tile = Document.Session.Document[selectedX, selectedY];
            SelectedText.Text = $"{selectedX}, {selectedY}";
            BlockedText.Text = tile.IsBlocked ? "blocked: yes" : "blocked: no";
            for (int layer = 0; layer < MapDocument.LayerCount; layer++)
            {
                MapTileLayer tileLayer = tile.GetLayer(layer);
                _layerRefs[layer].Text = $"L{layer} {tileLayer.Sheet}/{tileLayer.Graphic}";
            }
        }
        else
        {
            SelectedText.Text = "—";
            BlockedText.Text = "blocked: no";
            for (int layer = 0; layer < MapDocument.LayerCount; layer++)
            {
                _layerRefs[layer].Text = $"L{layer} 0/0";
            }
        }
    }

    private void SyncAssetDirectory()
    {
        AssetDirectoryText.Text = _assets.Current.IsAvailable ? _assets.Current.Cache.AssetDirectory : "—";
        SyncPreviewStatus();
    }

    private sealed class TerrainEditorRebind : IPreparedAssetReconciliation
    {
        private readonly TerrainEditorController _controller;
        private readonly AssetContext _context;
        private readonly SpriteManifest _manifest;
        private readonly string _assetDirectory;
        private readonly string _sourcePath;
        private readonly TerrainFileRevision _revision;
        private readonly bool _featuresEnabled;

        internal TerrainEditorRebind(TerrainEditorController controller, PreparedAssetContext prepared)
        {
            _controller = controller;
            AssetContext context = prepared.Context;
            _context = context;
            _manifest = context.Cache.Manifest!;
            TerrainCatalogLoadResult load = context.Terrain;
            _assetDirectory = Path.GetDirectoryName(load.SourcePath) ?? string.Empty;
            _sourcePath = Path.Combine(_assetDirectory, TerrainAssetCatalog.FileName);
            _revision = load.Revision;
            _featuresEnabled = load.IsValid;
        }

        public void Apply()
            => _controller.Rebind(_context, _manifest, _assetDirectory, _sourcePath, _revision, _featuresEnabled);

        public void Notify() => _controller.NotifyStateChanged();
    }
}
