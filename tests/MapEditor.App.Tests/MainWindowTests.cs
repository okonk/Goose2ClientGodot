using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapEditor.App.Connectivity;
using MapEditor.App.Controls;
using MapEditor.App.Dialogs;
using MapEditor.App.Documents;
using MapEditor.App.Rendering;
using MapEditor.App.Settings;
using MapEditor.App.Terrain;
using MapEditor.App.Tests.Fakes;
using MapEditor.App.Tests.Fixtures;
using MapEditor.App.ViewModels;
using MapEditor.Core;
using MapEditor.Rendering;
using Xunit;

namespace MapEditor.App.Tests;

internal sealed class MainWindowHarness : IDisposable
{
    public string TempDirectory { get; }

    public FakeEditorDialogs Dialogs { get; } = new();

    public AppSettingsStore Settings { get; }

    public WorkspaceViewModel Workspace { get; }

    public MapDocumentViewModel ViewModel { get; }

    public AssetContextController Assets { get; }

    public MainWindow Window { get; }

    public MapCanvas Canvas => Window.Canvas;

    private MainWindowHarness(IGameDataConnectivity? connectivity = null)
    {
        TempDirectory = Directory.CreateTempSubdirectory("map-editor-window-").FullName;
        Settings = new AppSettingsStore(Path.Combine(TempDirectory, "settings.json"));
        Workspace = new WorkspaceViewModel(Dialogs, new MapFileStore(), connectivity);
        ViewModel = Workspace.ActiveDocument;
        Assets = new AssetContextController(Workspace, Settings);
        var terrainStore = new TerrainCatalogFileStore();
        Window = new MainWindow(Dialogs, Settings, Workspace, Assets, context => new TerrainEditorController(context, terrainStore, Assets, Dialogs, Assets.Gate));
    }

    public static MainWindowHarness Create(IGameDataConnectivity? connectivity = null)
    {
        var harness = new MainWindowHarness(connectivity);
        harness.Window.Show();
        Dispatcher.UIThread.RunJobs();
        return harness;
    }

    public void Dispose()
    {
        if (Window.IsVisible)
        {
            Dialogs.DirtyResult = DirtyChoice.Discard;
            Window.Close();
            Dispatcher.UIThread.RunJobs();
        }

        Assets.Dispose();
        Directory.Delete(TempDirectory, recursive: true);
    }
}

public class MainWindowTests : IDisposable
{
    private const string TwoSheetJson = """
        { "tileSize": 32, "sheets": {
          "1": { "10": [0, 0, 32, 32], "11": [32, 0, 32, 32] },
          "2": { "20": [0, 0, 32, 32] }
        } }
        """;

    private const string NonContiguousSheetJson = """
        { "tileSize": 32, "sheets": {
          "2": { "10": [0, 0, 32, 32], "11": [32, 0, 32, 32] },
          "7": { "20": [0, 0, 32, 32], "21": [32, 0, 32, 32], "22": [64, 0, 32, 32] }
        } }
        """;

    private readonly MainWindowHarness _harness = MainWindowHarness.Create();

    public MainWindowTests()
    {
    }

    public void Dispose() => _harness.Dispose();

    private MainWindow Window => _harness.Window;

    private MapDocumentViewModel ViewModel => _harness.ViewModel;

    private T? TryFind<T>(string name) where T : Control
        => Window.FindControl<T>(name);

    private T Find<T>(string name) where T : Control
        => TryFind<T>(name)
           ?? throw new InvalidOperationException($"missing named region {name}");

    private string WriteAssetDirectory(string name, string manifestJson)
    {
        string directory = Path.Combine(_harness.TempDirectory, name);
        Directory.CreateDirectory(Path.Combine(directory, "sheets"));
        File.WriteAllText(Path.Combine(directory, "manifest.json"), manifestJson);
        return directory;
    }

    private string WriteManyFrameAssetDirectory()
    {
        var frames = new StringBuilder();
        for (int i = 0; i < 300; i++)
        {
            if (i > 0)
            {
                frames.Append(',');
            }

            frames.Append($"\"{100 + i}\":[0,0,32,32]");
        }

        return WriteAssetDirectory("assets-many", $"{{ \"tileSize\": 32, \"sheets\": {{ \"1\": {{ {frames} }} }} }}");
    }

    private Point TileCenter(int x = 0, int y = 0)
        => Window.Canvas.TranslatePoint(new Point(x * 32 + 16, y * 32 + 16), Window)!.Value;

    [AvaloniaFact]
    public void Layout_ContainsNamedMenuToolbarStatusBarAndPanels()
    {
        Assert.NotNull(Find<Menu>("Menu"));
        Assert.NotNull(Find<MenuItem>("FileMenu"));
        Assert.NotNull(Find<MenuItem>("EditMenu"));
        Assert.NotNull(Find<Border>("Toolbar"));
        Assert.NotNull(Find<Border>("StatusBar"));
        Assert.NotNull(Find<Grid>("Body"));
        Assert.NotNull(Find<DockPanel>("LeftPanel"));
        Assert.NotNull(Find<Grid>("RightPanelHost"));
        Assert.NotNull(Find<StackPanel>("RightPanel"));
        Assert.NotNull(Find<StackPanel>("SpawnProperties"));
        Assert.NotNull(Find<StackPanel>("WarpProperties"));
        Assert.NotNull(Find<Border>("CanvasHost"));
        Assert.NotNull(Find<Grid>("PaletteHost"));
        Assert.NotNull(Find<Border>("PaletteBorder"));
        Assert.NotNull(Find<ScrollBar>("PaletteBar"));

        Assert.IsType<MapCanvas>(Find<Border>("CanvasHost").Child);
        Assert.IsType<SpritePaletteControl>(Find<Border>("PaletteBorder").Child);
        Assert.Same(Window.Canvas, Find<Border>("CanvasHost").Child);
        Assert.Same(Window.Palette, Find<Border>("PaletteBorder").Child);
    }

    [AvaloniaFact]
    public void Layout_ContainsFileEditToolbarCommands()
    {
        foreach (string name in new[] { "NewCommand", "OpenCommand", "SaveCommand", "SaveAsCommand", "ExitCommand" })
        {
            Assert.NotNull(Find<MenuItem>(name));
        }

        foreach (string name in new[] { "UndoCommand", "RedoCommand" })
        {
            Assert.NotNull(Find<MenuItem>(name));
        }

        foreach (string name in new[] { "NewButton", "OpenButton", "SaveButton", "UndoButton", "RedoButton", "ZoomInButton", "ZoomOutButton" })
        {
            Assert.Null(TryFind<Button>(name));
        }

        Assert.NotNull(Find<MenuItem>("ViewMenu"));
        Assert.NotNull(Find<MenuItem>("GridMenuItem"));
        Assert.NotNull(Find<MenuItem>("BlockedMenuItem"));

        foreach (string name in new[] { "GameDataMenu", "ConnectCommand", "PullCommand", "PushCommand", "SpawnOverlayMenuItem", "WarpOverlayMenuItem", "PreviewMenuItem", "ShowNamesMenuItem" })
        {
            Assert.NotNull(Find<MenuItem>(name));
        }
    }

    [AvaloniaFact]
    public void Layout_ContainsToolTogglesWithPencilActive()
    {
        Assert.True(Find<ToggleButton>("PencilTool").IsChecked);
        Assert.False(Find<ToggleButton>("EraserTool").IsChecked);
        Assert.False(Find<ToggleButton>("EyedropperTool").IsChecked);
        Assert.False(Find<ToggleButton>("BlockedTool").IsChecked);
        Assert.False(Find<ToggleButton>("SelectTool").IsChecked);
        Assert.False(Find<ToggleButton>("MultiSelectTool").IsChecked);
        Assert.False(Find<ToggleButton>("FloodFillTool").IsChecked);
        Assert.False(Find<ToggleButton>("TerrainTool").IsChecked);
        Assert.Equal(MapEditTool.Pencil, ViewModel.ActiveTool);

        Assert.Equal(
            new[] { "SelectTool", "MultiSelectTool", "EyedropperTool", "PencilTool", "EraserTool", "FloodFillTool", "TerrainTool", "BlockedTool", "LightTool", "SpawnTool", "WarpTool" },
            Find<Border>("Toolbar").GetVisualDescendants().OfType<ToggleButton>().Select(toggle => toggle.Name).ToArray());

        Find<ToggleButton>("EraserTool").IsChecked = true;
        Assert.Equal(MapEditTool.Eraser, ViewModel.ActiveTool);
        Assert.False(Find<ToggleButton>("PencilTool").IsChecked);
        Assert.True(Find<ToggleButton>("EraserTool").IsChecked);

        Find<ToggleButton>("PencilTool").IsChecked = true;
        Find<ToggleButton>("PencilTool").IsChecked = false;
        Assert.True(Find<ToggleButton>("PencilTool").IsChecked == true);
        Assert.Equal(MapEditTool.Pencil, ViewModel.ActiveTool);
    }

    [AvaloniaFact]
    public void Toolbar_SwitchingAwayFromMultiSelect_ClearsSelectionRectangle()
    {
        Find<ToggleButton>("MultiSelectTool").IsChecked = true;
        ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 2, 2);

        Find<ToggleButton>("PencilTool").IsChecked = true;

        Assert.Null(ViewModel.SelectionRectangle);
    }

    [AvaloniaFact]
    public void Layout_ContainsNamedLayerListAndViewToggles()
    {
        string[] names = { "Ground", "Below Entities", "Entities", "Above Entities", "Roof" };
        for (int layer = 0; layer < MapDocument.LayerCount; layer++)
        {
            Assert.NotNull(Find<Border>($"Layer{layer}Row"));
            Assert.True(Find<CheckBox>($"Layer{layer}VisibleCheck").IsChecked == true);
            Assert.Equal($"{names[layer]} ({layer})", Find<TextBlock>($"Layer{layer}Label").Text);
        }

        Assert.Equal((byte)1, ViewModel.SelectedLayers);
        Assert.NotEqual(Brushes.Transparent, Find<Border>("Layer0Row").Background);
        Assert.Equal(Brushes.Transparent, Find<Border>("Layer3Row").Background);

        Point row3 = Find<Border>("Layer3Row").TranslatePoint(new Point(10, 5), Window)!.Value;
        Window.MouseDown(row3, MouseButton.Left, RawInputModifiers.None);
        Window.MouseUp(row3, MouseButton.Left, RawInputModifiers.None);
        Assert.Equal((byte)0b01000, ViewModel.SelectedLayers);
        Assert.NotEqual(Brushes.Transparent, Find<Border>("Layer3Row").Background);
        Assert.Equal(Brushes.Transparent, Find<Border>("Layer0Row").Background);

        Point row1 = Find<Border>("Layer1Row").TranslatePoint(new Point(10, 5), Window)!.Value;
        Window.MouseDown(row1, MouseButton.Left, RawInputModifiers.None);
        Window.MouseUp(row1, MouseButton.Left, RawInputModifiers.None);
        Assert.Equal((byte)0b00010, ViewModel.SelectedLayers);

        Find<CheckBox>("Layer2VisibleCheck").IsChecked = false;
        Assert.Equal((byte)0b11011, ViewModel.LayerVisibility);

        Point check2 = Find<CheckBox>("Layer2VisibleCheck").TranslatePoint(new Point(5, 5), Window)!.Value;
        Window.MouseDown(check2, MouseButton.Left, RawInputModifiers.None);
        Window.MouseUp(check2, MouseButton.Left, RawInputModifiers.None);
        Assert.True(Find<CheckBox>("Layer2VisibleCheck").IsChecked == true);
        Assert.Equal((byte)0b11111, ViewModel.LayerVisibility);
        Assert.Equal((byte)0b00010, ViewModel.SelectedLayers);

        Find<MenuItem>("ViewMenu").IsSubMenuOpen = true;
        Dispatcher.UIThread.RunJobs();
        Point gridPoint = Find<MenuItem>("GridMenuItem").TranslatePoint(new Point(5, 5), Window)!.Value;
        Window.MouseDown(gridPoint, MouseButton.Left, RawInputModifiers.None);
        Window.MouseUp(gridPoint, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Find<MenuItem>("GridMenuItem").IsChecked == true);
        Assert.False(ViewModel.ShowGrid);

        Find<MenuItem>("ViewMenu").IsSubMenuOpen = true;
        Dispatcher.UIThread.RunJobs();
        Point blockedPoint = Find<MenuItem>("BlockedMenuItem").TranslatePoint(new Point(5, 5), Window)!.Value;
        Window.MouseDown(blockedPoint, MouseButton.Left, RawInputModifiers.None);
        Window.MouseUp(blockedPoint, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<MenuItem>("BlockedMenuItem").IsChecked == true);
        Assert.True(ViewModel.ShowBlocked);
    }

    [AvaloniaFact]
    public void StatusFields_ShowDefaultsAndFollowHoverAndZoom()
    {
        Assert.Equal("—", Find<TextBlock>("HoverText").Text);
        Assert.Equal("100%", Find<TextBlock>("ZoomText").Text);
        Assert.Equal("100 × 100", Find<TextBlock>("SizeText").Text);

        Point tileCenter = TileCenter();
        Window.MouseMove(tileCenter, RawInputModifiers.None);
        Assert.Equal("0, 0", Find<TextBlock>("HoverText").Text);

        Window.MouseWheel(tileCenter, new Vector(0, 1), RawInputModifiers.None);
        Assert.Equal("200%", Find<TextBlock>("ZoomText").Text);
    }

    [AvaloniaFact]
    public void SelectionReadout_ReflectsFreshDocumentAfterEditAndUndo()
    {
        Assert.Equal("—", Find<TextBlock>("SelectedText").Text);
        Assert.Equal("blocked: no", Find<TextBlock>("BlockedText").Text);
        for (int layer = 0; layer < MapDocument.LayerCount; layer++)
        {
            Assert.Equal($"L{layer} 0/0", Find<TextBlock>($"Layer{layer}Ref").Text);
        }

        ViewModel.Brush = new MapTileLayer(7, 42);
        ViewModel.SelectedLayers = 1 << 2;
        Point tileCenter = TileCenter(1, 1);
        Window.MouseDown(tileCenter, MouseButton.Left, RawInputModifiers.None);
        Window.MouseUp(tileCenter, MouseButton.Left, RawInputModifiers.None);

        Assert.Equal("1, 1", Find<TextBlock>("SelectedText").Text);
        Assert.Equal("blocked: no", Find<TextBlock>("BlockedText").Text);
        Assert.Equal("L2 7/42", Find<TextBlock>("Layer2Ref").Text);
        Assert.Equal("L0 0/0", Find<TextBlock>("Layer0Ref").Text);

        ViewModel.Undo();

        Assert.Equal("L2 0/0", Find<TextBlock>("Layer2Ref").Text);

        ViewModel.ActiveTool = MapEditTool.Blocked;
        Window.MouseDown(tileCenter, MouseButton.Left, RawInputModifiers.None);
        Window.MouseUp(tileCenter, MouseButton.Left, RawInputModifiers.None);
        Assert.Equal("blocked: yes", Find<TextBlock>("BlockedText").Text);
    }

    [AvaloniaFact]
    public void PaletteScrollBar_IsHiddenUntilTheGridOverflows()
    {
        ScrollBar bar = Find<ScrollBar>("PaletteBar");

        Assert.False(bar.IsVisible);

        _harness.Dialogs.AssetDirectoryPickResult = WriteManyFrameAssetDirectory();
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.True(bar.Maximum > 0);
        Assert.True(bar.IsVisible);
    }

    [AvaloniaFact]
    public void PaletteScrollBar_IsSynchronizedWithControlViewportAndExtent()
    {
        SpritePaletteControl palette = Window.Palette;
        ScrollBar bar = Find<ScrollBar>("PaletteBar");

        _harness.Dialogs.AssetDirectoryPickResult = WriteManyFrameAssetDirectory();
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.True(_harness.Assets.Current.IsAvailable);
        Assert.True(palette.ViewportHeight > 0);
        Assert.Equal(palette.ViewportHeight, bar.ViewportSize);
        Assert.Equal(Math.Max(0, palette.ExtentHeight - palette.ViewportHeight), bar.Maximum);
        Assert.True(bar.Maximum > 0);

        double barTarget = Math.Min(100, bar.Maximum);
        bar.Value = barTarget;
        Assert.Equal(barTarget, palette.Offset);

        double offsetTarget = Math.Min(50, bar.Maximum);
        palette.Offset = offsetTarget;
        Assert.Equal(offsetTarget, bar.Value);
    }

    [AvaloniaFact]
    public async Task CommandEnablement_FollowsSessionState()
    {
        MenuItem undo = Find<MenuItem>("UndoCommand");
        MenuItem redo = Find<MenuItem>("RedoCommand");
        MenuItem save = Find<MenuItem>("SaveCommand");

        Assert.False(undo.IsEnabled);
        Assert.False(redo.IsEnabled);
        Assert.False(save.IsEnabled);

        ViewModel.Brush = new MapTileLayer(1, 1);
        Point tileCenter = TileCenter();
        Window.MouseDown(tileCenter, MouseButton.Left, RawInputModifiers.None);
        Window.MouseUp(tileCenter, MouseButton.Left, RawInputModifiers.None);

        Assert.True(undo.IsEnabled);
        Assert.True(save.IsEnabled);
        Assert.False(redo.IsEnabled);

        ViewModel.Undo();

        Assert.False(undo.IsEnabled);
        Assert.True(redo.IsEnabled);

        _harness.Dialogs.SavePickResult = Path.Combine(_harness.TempDirectory, "saved.map");
        await ViewModel.SaveAsync();

        Assert.False(save.IsEnabled);
    }

    [AvaloniaFact]
    public void HotKeys_UseControlOnThisPlatformAndMatchHandling()
    {
        Assert.False(OperatingSystem.IsMacOS());

        Assert.Equal(new KeyGesture(Key.N, KeyModifiers.Control), (KeyGesture)Find<MenuItem>("NewCommand").HotKey!);
        Assert.Equal(new KeyGesture(Key.O, KeyModifiers.Control), (KeyGesture)Find<MenuItem>("OpenCommand").HotKey!);
        Assert.Equal(new KeyGesture(Key.S, KeyModifiers.Control), (KeyGesture)Find<MenuItem>("SaveCommand").HotKey!);
        Assert.Equal(new KeyGesture(Key.S, KeyModifiers.Control | KeyModifiers.Shift), (KeyGesture)Find<MenuItem>("SaveAsCommand").HotKey!);
        Assert.Equal(new KeyGesture(Key.Z, KeyModifiers.Control), (KeyGesture)Find<MenuItem>("UndoCommand").HotKey!);
        Assert.Equal(new KeyGesture(Key.Y, KeyModifiers.Control), (KeyGesture)Find<MenuItem>("RedoCommand").HotKey!);

        Assert.Equal(KeyModifiers.Meta, MainWindow.BuildShortcut(Key.N, KeyModifiers.None, isMacOs: true).KeyModifiers);
        Assert.Equal(KeyModifiers.Meta | KeyModifiers.Shift, MainWindow.BuildShortcut(Key.Z, KeyModifiers.Shift, isMacOs: true).KeyModifiers);
        Assert.Equal(KeyModifiers.Control, MainWindow.BuildShortcut(Key.N, KeyModifiers.None, isMacOs: false).KeyModifiers);
        Assert.Equal(KeyModifiers.Control | KeyModifiers.Shift, MainWindow.BuildShortcut(Key.S, KeyModifiers.Shift, isMacOs: false).KeyModifiers);
    }

    [AvaloniaFact]
    public void ResizeMenuItem_ShowsTheDialogAndAppliesTheReturnedWindow()
    {
        _harness.Dialogs.ResizeMapResult = new MapTileRectangle(0, 0, 6, 6);
        Find<MenuItem>("ResizeCommand").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, _harness.Dialogs.ResizeMapShown);
        Assert.Equal(6, ViewModel.MapWidth);
        Assert.Equal(6, ViewModel.MapHeight);
    }

    [AvaloniaFact]
    public void PlusMinusKeys_ZoomAroundCanvasCenter()
    {
        MapCanvas canvas = Window.Canvas;
        Point center = new(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2);
        RenderPoint worldBefore = canvas.Viewport.ScreenToWorld(new RenderPoint(center.X, center.Y));

        Window.KeyPressQwerty(PhysicalKey.Equal, RawInputModifiers.None);
        Assert.Equal(200, ViewModel.ZoomPercent);
        Assert.Equal(worldBefore, canvas.Viewport.ScreenToWorld(new RenderPoint(center.X, center.Y)));

        Window.KeyPressQwerty(PhysicalKey.Minus, RawInputModifiers.None);
        Assert.Equal(100, ViewModel.ZoomPercent);
    }

    [AvaloniaFact]
    public void UnmodifiedVMBX_SelectToolToggles()
    {
        Window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.None);
        Assert.Equal(MapEditTool.Select, ViewModel.ActiveTool);
        Assert.True(Find<ToggleButton>("SelectTool").IsChecked);

        Window.KeyPressQwerty(PhysicalKey.M, RawInputModifiers.None);
        Assert.Equal(MapEditTool.MultiSelect, ViewModel.ActiveTool);
        Assert.True(Find<ToggleButton>("MultiSelectTool").IsChecked);

        Window.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.None);
        Assert.Equal(MapEditTool.FloodFill, ViewModel.ActiveTool);
        Assert.True(Find<ToggleButton>("FloodFillTool").IsChecked);

        Window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);
        Assert.Equal(MapEditTool.Blocked, ViewModel.ActiveTool);
        Assert.True(Find<ToggleButton>("BlockedTool").IsChecked);
    }

    [AvaloniaFact]
    public void LKey_SelectsLightToolAndTheLightsRow()
    {
        Window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.None);

        Assert.Equal(MapEditTool.Light, ViewModel.ActiveTool);
        Assert.True(Find<ToggleButton>("LightTool").IsChecked);
        Assert.True(ViewModel.LightsSelected);
        Assert.NotEqual(Brushes.Transparent, Find<Border>("LightsRow").Background);
    }

    [AvaloniaFact]
    public void LightKeys_DeleteDuplicateNudgeAndDeselect()
    {
        ViewModel.Session.Document.Lights.Add(new MapLight(40, 40, 100, 200, 0, 0xFFFFFFFFu, MapLightFlags.NightOnly, null));
        Window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.None);
        ViewModel.SelectedLight = 0;

        Window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Assert.Equal(48, ViewModel.Session.Document.Lights[0].X);
        Window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        Assert.Equal(41, ViewModel.Session.Document.Lights[0].Y);

        Window.KeyPressQwerty(PhysicalKey.D, RawInputModifiers.Control);
        Assert.Equal(2, ViewModel.Session.Document.Lights.Count);
        Assert.Equal(1, ViewModel.SelectedLight);

        Window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Assert.Single(ViewModel.Session.Document.Lights);

        ViewModel.SelectedLight = 0;
        Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Null(ViewModel.SelectedLight);
    }

    [AvaloniaFact]
    public void LightPanel_ShowsOnlyWithTheLightToolAndFollowsTheSelection()
    {
        Assert.False(Find<StackPanel>("LightProperties").IsVisible);
        ViewModel.Session.Document.Lights.Add(new MapLight(40, 40, 80, 204, 38, 0xFF9A40FFu, MapLightFlags.NightOnly, "camp"));

        Window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.None);
        Assert.True(Find<StackPanel>("LightProperties").IsVisible);
        Assert.False(Find<StackPanel>("RightPanel").IsVisible);
        Assert.Equal("Lamp", Find<ComboBox>("LightPresetCombo").SelectedItem);

        ViewModel.SelectedLight = 0;
        Assert.Equal("Torch", Find<ComboBox>("LightPresetCombo").SelectedItem);
        Assert.Equal("80", Find<TextBox>("LightRadiusText").Text);
        Assert.Equal("#ff9a40", Find<TextBox>("LightColorText").Text);
        Assert.Equal("camp", Find<AutoCompleteBox>("LightGroupBox").Text);

        Window.KeyPressQwerty(PhysicalKey.P, RawInputModifiers.None);
        Assert.False(Find<StackPanel>("LightProperties").IsVisible);
        Assert.True(Find<StackPanel>("RightPanel").IsVisible);
    }

    [AvaloniaFact]
    public void LightPanel_SliderAndPresetEditsApplyToTheSelectedLight()
    {
        ViewModel.Session.Document.Lights.Add(new MapLight(40, 40, 112, 230, 0, 0xFFCF80FFu, MapLightFlags.NightOnly, null));
        Window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.None);
        ViewModel.SelectedLight = 0;

        Find<Slider>("LightRadiusSlider").Value = 200;
        Assert.Equal(200, ViewModel.Session.Document.Lights[0].Radius);
        Assert.Equal("Custom", Find<ComboBox>("LightPresetCombo").SelectedItem);

        Find<ComboBox>("LightPresetCombo").SelectedItem = "Campfire";
        Assert.Equal(144, ViewModel.Session.Document.Lights[0].Radius);
        Assert.Equal("144", Find<TextBox>("LightRadiusText").Text);

        Find<CheckBox>("LightNightOnlyCheck").IsChecked = false;
        Find<CheckBox>("LightNightOnlyCheck").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(MapLightFlags.None, ViewModel.Session.Document.Lights[0].Flags);

        Assert.True(Find<CheckBox>("LightCastsShadowsCheck").IsChecked);
        Find<CheckBox>("LightCastsShadowsCheck").IsChecked = false;
        Find<CheckBox>("LightCastsShadowsCheck").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(MapLightFlags.NoShadows, ViewModel.Session.Document.Lights[0].Flags);

        Find<ComboBox>("LightPresetCombo").SelectedItem = "Room fill";
        Assert.False(Find<CheckBox>("LightCastsShadowsCheck").IsChecked);
        Find<ComboBox>("LightPresetCombo").SelectedItem = "Torch";
        Assert.True(Find<CheckBox>("LightCastsShadowsCheck").IsChecked);
    }

    [AvaloniaFact]
    public void LightPanel_InvalidColourTextIsRejected()
    {
        ViewModel.Session.Document.Lights.Add(new MapLight(40, 40, 112, 230, 0, 0xFFCF80FFu, MapLightFlags.NightOnly, null));
        Window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.None);
        ViewModel.SelectedLight = 0;
        TextBox colour = Find<TextBox>("LightColorText");

        colour.Text = "#12345";
        colour.Focus();
        Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal(0xFFCF80FFu, ViewModel.Session.Document.Lights[0].Color);
        Assert.NotNull(colour.BorderBrush);

        colour.Text = "40a0ff";
        Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal(0x40A0FFFFu, ViewModel.Session.Document.Lights[0].Color);
    }

    [AvaloniaFact]
    public void CtrlShiftN_TogglesNightPreviewAndTheMenuCheck()
    {
        Window.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.True(ViewModel.NightPreview);
        Assert.True(Find<MenuItem>("NightPreviewMenuItem").IsChecked);

        Window.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.False(ViewModel.NightPreview);
    }

    [AvaloniaFact]
    public void LightPanel_DarknessSliderDrivesThePreview()
    {
        Window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.None);
        Assert.Equal(MapDocumentViewModel.DefaultPreviewDarkness, Find<Slider>("LightPreviewDarknessSlider").Value);

        Assert.False(ViewModel.NightPreview);

        Find<Slider>("LightPreviewDarknessSlider").Value = 0.4;

        Assert.Equal(0.4, ViewModel.PreviewDarkness);
        Assert.True(ViewModel.NightPreview);
        Assert.True(Find<MenuItem>("NightPreviewMenuItem").IsChecked);
    }

    [AvaloniaFact]
    public void LightsRowEye_HidesLights()
    {
        Find<CheckBox>("LightsVisibleCheck").IsChecked = false;

        Assert.False(ViewModel.ShowLights);
    }

    [AvaloniaFact]
    public void CtrlC_PopulatesClipboardAndCtrlV_EntersPasteMode()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        harness.ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);

        harness.Window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        Assert.NotNull(harness.ViewModel.Clipboard);

        harness.Window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        Assert.True(harness.ViewModel.PasteMode);
    }

    [AvaloniaFact]
    public void CtrlC_WithoutSelectionRectangle_DoesNothing()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.Window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        Assert.Null(harness.ViewModel.Clipboard);
    }

    [AvaloniaFact]
    public void CtrlC_WithBrushFieldFocused_KeepsNativeBehavior()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);
        harness.Window.FindControl<TextBox>("BrushGraphic")!.Focus();

        harness.Window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        Assert.Null(harness.ViewModel.Clipboard);
    }

    [AvaloniaFact]
    public void DeleteKey_ClearsTilesOnSelectedLayers()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.SelectedLayers = 0b01001;
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        harness.ViewModel.Session.Document.SetLayer(0, 0, 1, new MapTileLayer(8, 8));
        harness.ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);

        harness.Window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);

        Assert.Equal(new MapTileLayer(0, 0), harness.ViewModel.Session.Document[0, 0].GetLayer(0));
        Assert.Equal(new MapTileLayer(8, 8), harness.ViewModel.Session.Document[0, 0].GetLayer(1));
        Assert.True(harness.ViewModel.CanUndo);
    }

    [AvaloniaFact]
    public void DeleteKey_WithoutSelectionRectangle_DoesNothing()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));

        harness.Window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);

        Assert.Equal(new MapTileLayer(7, 7), harness.ViewModel.Session.Document[0, 0].GetLayer(0));
        Assert.False(harness.ViewModel.CanUndo);
    }

    [AvaloniaFact]
    public void DeleteKey_WithBrushFieldFocused_KeepsNativeBehavior()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        harness.ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);
        harness.Window.FindControl<TextBox>("BrushGraphic")!.Focus();

        harness.Window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);

        Assert.Equal(new MapTileLayer(7, 7), harness.ViewModel.Session.Document[0, 0].GetLayer(0));
        Assert.False(harness.ViewModel.CanUndo);
    }

    [AvaloniaFact]
    public void CtrlX_CopiesSelectionAndClearsTiles()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        harness.ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);

        harness.Window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.Control);

        Assert.NotNull(harness.ViewModel.Clipboard);
        Assert.Equal(new MapTileLayer(0, 0), harness.ViewModel.Session.Document[0, 0].GetLayer(0));
        Assert.True(harness.ViewModel.CanUndo);
    }

    [AvaloniaFact]
    public void CtrlX_WithoutSelectionRectangle_DoesNothing()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));

        harness.Window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.Control);

        Assert.Null(harness.ViewModel.Clipboard);
        Assert.Equal(new MapTileLayer(7, 7), harness.ViewModel.Session.Document[0, 0].GetLayer(0));
        Assert.False(harness.ViewModel.CanUndo);
    }

    [AvaloniaFact]
    public void CtrlX_WithBrushFieldFocused_KeepsNativeBehavior()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        harness.ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);
        harness.Window.FindControl<TextBox>("BrushGraphic")!.Focus();

        harness.Window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.Control);

        Assert.Null(harness.ViewModel.Clipboard);
        Assert.Equal(new MapTileLayer(7, 7), harness.ViewModel.Session.Document[0, 0].GetLayer(0));
        Assert.False(harness.ViewModel.CanUndo);
    }

    [AvaloniaFact]
    public void Escape_CancelsPasteMode()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        harness.ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);
        harness.ViewModel.CopySelection();
        harness.ViewModel.BeginPasteMode();
        Assert.True(harness.ViewModel.PasteMode);

        harness.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

        Assert.False(harness.ViewModel.PasteMode);
        Assert.False(harness.ViewModel.Session.CanUndo);
    }

    [AvaloniaFact]
    public void Escape_WithBrushFieldFocused_CancelsPasteMode()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        harness.ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);
        harness.ViewModel.CopySelection();
        harness.ViewModel.BeginPasteMode();
        harness.Window.FindControl<TextBox>("BrushGraphic")!.Focus();

        harness.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

        Assert.False(harness.ViewModel.PasteMode);
        Assert.False(harness.ViewModel.Session.CanUndo);
    }

    [AvaloniaFact]
    public void Escape_WithCanvasFocused_CancelsPasteMode()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        harness.ViewModel.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);
        harness.ViewModel.CopySelection();
        harness.ViewModel.BeginPasteMode();
        harness.Window.Canvas.Focus();

        harness.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

        Assert.False(harness.ViewModel.PasteMode);
        Assert.False(harness.ViewModel.Session.CanUndo);
    }

    [AvaloniaFact]
    public async Task Title_TracksDirtyState()
    {
        Assert.Equal("Goose2 Map Editor — Untitled", Window.Title);

        _harness.ViewModel.Brush = new MapTileLayer(1, 2);
        _harness.ViewModel.Session.BeginStroke(MapEditTool.Pencil, 0, 0);
        Assert.True(_harness.ViewModel.Session.CompleteStroke());
        _harness.ViewModel.Refresh(EditorRefresh.Title);
        Assert.Equal("Goose2 Map Editor — Untitled*", Window.Title);

        _harness.Dialogs.SavePickResult = Path.Combine(_harness.TempDirectory, "titled.map");
        await ViewModel.SaveAsync();

        Assert.Equal("Goose2 Map Editor — titled.map", Window.Title);
    }

    [AvaloniaFact]
    public void BrushFields_ValidateSignedIntAndTrackBrush()
    {
        TextBox sheet = Find<TextBox>("BrushSheet");
        TextBox graphic = Find<TextBox>("BrushGraphic");
        TextBlock validation = Find<TextBlock>("BrushValidationError");

        Assert.Equal("0", sheet.Text);
        Assert.Equal("0", graphic.Text);
        Assert.False(validation.IsVisible);

        sheet.Text = "abc";
        Assert.True(validation.IsVisible);
        Assert.Equal(new MapTileLayer(0, 0), ViewModel.Brush);

        sheet.Text = "3";
        graphic.Text = "-12";
        Assert.False(validation.IsVisible);
        Assert.Equal(new MapTileLayer(3, -12), ViewModel.Brush);

        ViewModel.Brush = new MapTileLayer(9, 21);
        Assert.Equal("9", sheet.Text);
        Assert.Equal("21", graphic.Text);
    }

    [AvaloniaFact]
    public void Startup_HostsTheInitialCanvasAndPalette()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();

        Assert.NotNull(harness.Window.FindControl<Border>("CanvasHost")!.Child);
        Assert.IsType<MapCanvas>(harness.Window.FindControl<Border>("CanvasHost")!.Child);
        Assert.Same(harness.Window.Canvas, harness.Window.FindControl<Border>("CanvasHost")!.Child);

        Assert.NotNull(harness.Window.FindControl<Border>("PaletteBorder")!.Child);
        Assert.IsType<SpritePaletteControl>(harness.Window.FindControl<Border>("PaletteBorder")!.Child);
        Assert.Same(harness.Window.Palette, harness.Window.FindControl<Border>("PaletteBorder")!.Child);
    }

    [AvaloniaFact]
    public async Task Activate_SwitchingDocuments_KeepsEachViewportIndependent()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        MapDocumentViewModel first = harness.ViewModel;
        harness.Window.Canvas.ZoomStep(zoomIn: true);
        Assert.Equal(200, first.ZoomPercent);

        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await harness.Workspace.NewAsync();
        MapDocumentViewModel second = harness.Workspace.ActiveDocument;
        Assert.Equal(100, second.ZoomPercent);

        harness.Workspace.Activate(first);
        Assert.Equal(200, first.ZoomPercent);

        harness.Workspace.Activate(second);
        Assert.Equal(100, second.ZoomPercent);
    }

    [AvaloniaFact]
    public async Task Activate_MidStroke_CommitsTheStroke()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        MapDocumentViewModel first = harness.ViewModel;
        first.Brush = new MapTileLayer(3, 9);
        Point tileCenter = harness.Window.Canvas.TranslatePoint(new Point(16, 16), harness.Window)!.Value;
        harness.Window.MouseDown(tileCenter, MouseButton.Left, RawInputModifiers.None);
        Assert.True(first.Session.HasActiveStroke);

        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await harness.Workspace.NewAsync();

        Assert.False(first.Session.HasActiveStroke);
        Assert.True(first.CanUndo);
        Assert.True(first.Session.IsDirty);
    }

    [AvaloniaFact]
    public async Task Activate_DeactivatedCanvas_StopsTrackingHover()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        MapDocumentViewModel first = harness.ViewModel;
        Point firstTile = harness.Window.Canvas.TranslatePoint(new Point(48, 16), harness.Window)!.Value;
        harness.Window.MouseMove(firstTile, RawInputModifiers.None);
        Assert.Equal(1, first.HoverX);
        Assert.Equal(0, first.HoverY);

        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await harness.Workspace.NewAsync();

        Point otherTile = harness.Window.Canvas.TranslatePoint(new Point(16, 16), harness.Window)!.Value;
        harness.Window.MouseMove(otherTile, RawInputModifiers.None);

        Assert.Null(first.HoverX);
        Assert.Null(first.HoverY);
    }

    [AvaloniaFact]
    public async Task SpaceLatch_IsResetWhenTheDocumentIsSwitchedAway()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        MapDocumentViewModel first = harness.ViewModel;
        MapCanvas firstCanvas = harness.Window.Canvas;
        firstCanvas.Focus();
        harness.Window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);

        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await harness.Workspace.NewAsync();
        MapDocumentViewModel second = harness.Workspace.ActiveDocument;
        harness.Window.Canvas.Focus();
        harness.Window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);

        harness.Workspace.Activate(first);
        first.Brush = new MapTileLayer(2, 2);
        Point tile = harness.Window.Canvas.TranslatePoint(new Point(16, 16), harness.Window)!.Value;
        harness.Window.MouseDown(tile, MouseButton.Left, RawInputModifiers.None);
        Assert.True(first.Session.HasActiveStroke);
        harness.Window.MouseUp(tile, MouseButton.Left, RawInputModifiers.None);

        Assert.Equal(new MapTileLayer(2, 2), first.Session.Document[0, 0].GetLayer(0));
        Assert.Equal(new RenderPoint(0, 0), firstCanvas.Viewport.WorldOrigin);
        Assert.Equal(MapZoom.Percent100, firstCanvas.Viewport.Zoom);
    }

    [AvaloniaFact]
    public async Task Move_InactiveDocument_KeepsItsViewsRegistered()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        MapDocumentViewModel first = harness.ViewModel;
        MapCanvas firstCanvas = harness.Window.Canvas;
        SpritePaletteControl firstPalette = harness.Window.Palette;
        ViewportTransform viewport = firstCanvas.Viewport;

        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await harness.Workspace.NewAsync();

        harness.Workspace.Move(0, 1);
        MapDocumentViewModel second = harness.Workspace.ActiveDocument;
        harness.Workspace.Activate(second);
        harness.Workspace.Activate(first);

        Assert.Same(firstCanvas, harness.Window.Canvas);
        Assert.Same(firstPalette, harness.Window.Palette);
        Assert.Equal(viewport.WorldOrigin, firstCanvas.Viewport.WorldOrigin);
        Assert.Equal(viewport.Zoom, firstCanvas.Viewport.Zoom);
    }

    [AvaloniaFact]
    public async Task Move_ActiveDocument_KeepsItsViewsRegistered()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await harness.Workspace.NewAsync();
        MapDocumentViewModel second = harness.Workspace.ActiveDocument;
        MapCanvas secondCanvas = harness.Window.Canvas;
        SpritePaletteControl secondPalette = harness.Window.Palette;
        ViewportTransform viewport = secondCanvas.Viewport;

        harness.Workspace.Move(1, 0);
        harness.Workspace.Activate(second);

        Assert.Same(secondCanvas, harness.Window.Canvas);
        Assert.Same(secondPalette, harness.Window.Palette);
        Assert.Equal(viewport.WorldOrigin, secondCanvas.Viewport.WorldOrigin);
        Assert.Equal(viewport.Zoom, secondCanvas.Viewport.Zoom);
    }

    [AvaloniaFact]
    public void SpaceLatch_IsClearedWhenTheCanvasLosesFocus()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        MapDocumentViewModel first = harness.ViewModel;
        first.Brush = new MapTileLayer(2, 2);
        MapCanvas canvas = harness.Window.Canvas;
        canvas.Focus();
        harness.Window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        harness.Window.FindControl<Button>("LoadAssetsButton")!.Focus();

        ViewportTransform viewport = canvas.Viewport;
        Point tile = canvas.TranslatePoint(new Point(16, 16), harness.Window)!.Value;
        harness.Window.MouseDown(tile, MouseButton.Left, RawInputModifiers.None);

        Assert.True(first.Session.HasActiveStroke);
        harness.Window.MouseUp(tile, MouseButton.Left, RawInputModifiers.None);

        Assert.Equal(new MapTileLayer(2, 2), first.Session.Document[0, 0].GetLayer(0));
        Assert.Equal(viewport.WorldOrigin, canvas.Viewport.WorldOrigin);
        Assert.Equal(viewport.Zoom, canvas.Viewport.Zoom);
    }

    [AvaloniaFact]
    public async Task Activate_CancelsPasteModeOnTheOutgoingDocument()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        MapDocumentViewModel first = harness.ViewModel;
        first.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        first.SelectionRectangle = new MapTileRectangle(0, 0, 1, 1);
        first.CopySelection();
        first.BeginPasteMode();
        Assert.True(first.PasteMode);

        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await harness.Workspace.NewAsync();
        MapDocumentViewModel second = harness.Workspace.ActiveDocument;

        Assert.False(first.PasteMode);
        Assert.False(second.PasteMode);
    }

    [AvaloniaFact]
    public async Task Activate_RebindsChrome()
    {
        MapDocumentViewModel first = ViewModel;
        first.Brush = new MapTileLayer(3, 5);
        first.Session.BeginStroke(MapEditTool.Pencil, 0, 0);
        Assert.True(first.Session.CompleteStroke());
        first.Refresh(EditorRefresh.Title);

        _harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await _harness.Workspace.NewAsync();
        MapDocumentViewModel second = _harness.Workspace.ActiveDocument;

        first.ActiveTool = MapEditTool.Eraser;
        first.SelectedLayers = (byte)0b00100;
        second.ActiveTool = MapEditTool.Select;
        second.Brush = new MapTileLayer(9, 1);
        second.SelectedLayers = (byte)0b00010;

        _harness.Workspace.Activate(first);
        Assert.True(Find<ToggleButton>("EraserTool").IsChecked);
        Assert.False(Find<ToggleButton>("SelectTool").IsChecked);
        Assert.Equal("3", Find<TextBox>("BrushSheet").Text);
        Assert.Equal("5", Find<TextBox>("BrushGraphic").Text);
        Assert.NotEqual(Brushes.Transparent, Find<Border>("Layer2Row").Background);
        Assert.Equal(Brushes.Transparent, Find<Border>("Layer1Row").Background);
        Assert.Equal(first.Title, Window.Title);

        _harness.Workspace.Activate(second);
        Assert.True(Find<ToggleButton>("SelectTool").IsChecked);
        Assert.False(Find<ToggleButton>("EraserTool").IsChecked);
        Assert.Equal("9", Find<TextBox>("BrushSheet").Text);
        Assert.Equal("1", Find<TextBox>("BrushGraphic").Text);
        Assert.NotEqual(Brushes.Transparent, Find<Border>("Layer1Row").Background);
        Assert.Equal(Brushes.Transparent, Find<Border>("Layer2Row").Background);
        Assert.Equal(second.Title, Window.Title);
    }

    [AvaloniaFact]
    public async Task PaletteBar_AfterSwitch_ScrollsOnlyTheActivePalette()
    {
        MapDocumentViewModel first = ViewModel;
        SpritePaletteControl firstPalette = Window.Palette;
        _harness.Dialogs.AssetDirectoryPickResult = WriteManyFrameAssetDirectory();
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        ScrollBar bar = Find<ScrollBar>("PaletteBar");
        Assert.True(bar.IsVisible);
        bar.Value = 100;
        Assert.Equal(100, firstPalette.Offset);

        _harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await _harness.Workspace.NewAsync();
        SpritePaletteControl secondPalette = Window.Palette;
        Dispatcher.UIThread.RunJobs();

        bar.Value = 50;
        Assert.Equal(50, secondPalette.Offset);
        Assert.Equal(100, firstPalette.Offset);
    }

    [AvaloniaFact]
    public async Task CloseDocument_UnhostsAndDropsItsViews()
    {
        MapDocumentViewModel first = ViewModel;
        MapCanvas firstCanvas = Window.Canvas;

        _harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await _harness.Workspace.NewAsync();
        MapDocumentViewModel second = _harness.Workspace.ActiveDocument;
        MapCanvas secondCanvas = Window.Canvas;
        SpritePaletteControl secondPalette = Window.Palette;
        Assert.True(Window.HasViewFor(first));
        Assert.NotSame(firstCanvas, secondCanvas);

        Assert.True(await _harness.Workspace.CloseAsync(first));

        Assert.False(Window.HasViewFor(first));
        Assert.Same(secondCanvas, Find<Border>("CanvasHost").Child);
        Assert.Same(secondPalette, Find<Border>("PaletteBorder").Child);
    }

    [AvaloniaFact]
    public async Task LoadAssetsButton_PublishesContextAndUpdatesLeftPanel()
    {
        _harness.Dialogs.AssetDirectoryPickResult = WriteAssetDirectory("assets-good", TwoSheetJson);
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.True(_harness.Assets.Current.IsAvailable);
        Assert.Equal(Path.GetFullPath(_harness.Dialogs.AssetDirectoryPickResult), Find<TextBlock>("AssetDirectoryText").Text);
        Assert.Equal(2, Find<ComboBox>("SheetCombo").Items.Count);
        Assert.Equal(1, ViewModel.SelectedSheet);
    }

    [AvaloniaFact]
    public async Task LoadAssetsButton_BadManifest_ShowsLoadAssetsErrorAndKeepsOldContext()
    {
        string oldDirectory = WriteAssetDirectory("assets-old", TwoSheetJson);
        _harness.Dialogs.AssetDirectoryPickResult = oldDirectory;
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(_harness.Assets.Current.IsAvailable);

        string emptyDirectory = Path.Combine(_harness.TempDirectory, "assets-empty");
        Directory.CreateDirectory(emptyDirectory);
        _harness.Dialogs.AssetDirectoryPickResult = emptyDirectory;
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Single(_harness.Dialogs.Errors);
        Assert.Equal("Load assets", _harness.Dialogs.Errors[0].Title);
        Assert.Contains(emptyDirectory, _harness.Dialogs.Errors[0].Message);
        Assert.True(_harness.Assets.Current.IsAvailable);
        Assert.Equal(Path.GetFullPath(oldDirectory), _harness.Assets.Current.Cache.AssetDirectory);
    }

    [AvaloniaFact]
    public void SheetCombo_BindsSelectedItemBySheetId_NotListPosition()
    {
        _harness.Dialogs.AssetDirectoryPickResult = WriteAssetDirectory("assets-noncontiguous", NonContiguousSheetJson);
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        ComboBox combo = Find<ComboBox>("SheetCombo");
        Assert.Equal(2, combo.SelectedItem);
        Assert.Equal(2, ViewModel.SelectedSheet);
        Assert.Equal(2, Window.Palette.FrameCount);

        combo.SelectedItem = 7;
        Assert.Equal(7, ViewModel.SelectedSheet);
        Assert.Equal(3, Window.Palette.FrameCount);

        ViewModel.SelectedSheet = 2;
        Assert.Equal(2, combo.SelectedItem);
        Assert.Equal(2, Window.Palette.FrameCount);
    }

    [AvaloniaFact]
    public void EyedropperPick_MovesThePaletteSelectionToThePickedTile()
    {
        string directory = WriteAssetDirectory("assets-eyedropper", TwoSheetJson);
        File.WriteAllBytes(Path.Combine(directory, "sheets", "1.png"), AssetFixture.PngSheet.Create(64, 32));
        File.WriteAllBytes(Path.Combine(directory, "sheets", "2.png"), AssetFixture.PngSheet.Create(32, 32));
        _harness.Dialogs.AssetDirectoryPickResult = directory;
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, ViewModel.SelectedSheet);

        ViewModel.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(2, 20));
        ViewModel.Brush = new MapTileLayer(1, 10);
        ViewModel.ActiveTool = MapEditTool.Eyedropper;
        RecordingMapDrawTarget target = new();

        Window.MouseDown(TileCenter(), MouseButton.Left, RawInputModifiers.None);
        Window.Palette.RenderPalette(target);

        Assert.Equal(new MapTileLayer(2, 20), ViewModel.Brush);
        Assert.Equal(2, Find<ComboBox>("SheetCombo").SelectedItem);
        Assert.Single(target.Images);
        Assert.Equal(1, Window.Palette.FrameCount);
        RecordingMapDrawTarget.RectangleDraw selection = Assert.Single(target.Rectangles);
        Assert.Equal(
            new Rect(1, 1, SpritePaletteControl.CellSize - 2, SpritePaletteControl.CellSize - 2),
            selection.Bounds);
        Pen stroke = Assert.IsType<Pen>(selection.Stroke);
        Assert.Equal(Color.FromArgb(0xFF, 0x33, 0x99, 0xFF), Assert.IsType<SolidColorBrush>(stroke.Brush).Color);
    }

    [AvaloniaFact]
    public async Task LoadAssetsButton_UnexpectedExceptionAtWindowBoundary_ShowsLastErrorDialogAndStaysUsable()
    {
        EditorDocument before = _harness.ViewModel.Document;
        _harness.Dialogs.PickAssetDirectoryException = new InvalidOperationException("pick failed");

        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        ErrorPresentation lastResort = Assert.Single(_harness.Dialogs.Errors, error => error.Title == "Error");
        Assert.Contains("pick failed", lastResort.Message);
        Assert.Same(before, _harness.ViewModel.Document);
        Assert.True(Window.IsVisible);
        Assert.False(_harness.Assets.Current.IsAvailable);
    }

    [AvaloniaFact]
    public async Task LoadAssetsButton_PickerCancelled_LeavesUnavailableContext()
    {
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, _harness.Dialogs.AssetDirectoryPickShown);
        Assert.Empty(_harness.Dialogs.Errors);
        Assert.False(_harness.Assets.Current.IsAvailable);
    }

    [AvaloniaFact]
    public async Task TabSwitch_WhileDialogOpen_IsIgnored()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        MapDocumentViewModel first = harness.ViewModel;
        MapDocumentViewModel second = await NewDocumentAsync(harness);
        harness.Workspace.Activate(first);
        Dispatcher.UIThread.RunJobs();
        EditDocument(first);

        var gate = new TaskCompletionSource<DirtyChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Dialogs.DirtyGate = gate;

        ClickTabCloseButton(harness, first);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, harness.Dialogs.DirtyShown);

        ClickTabHeader(harness, second);
        Assert.Same(first, harness.Workspace.ActiveDocument);
        Assert.Same(first, TabStripOf(harness).SelectedItem);

        gate.SetResult(DirtyChoice.Cancel);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, harness.Workspace.Documents.Count);
        ClickTabHeader(harness, second);
        Assert.Same(second, harness.Workspace.ActiveDocument);
        Assert.Same(second, TabStripOf(harness).SelectedItem);
    }

    [AvaloniaFact]
    public async Task Tab_SelectionWhileCommandRunning_SnapsBackToActiveDocument()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        MapDocumentViewModel first = harness.ViewModel;
        MapDocumentViewModel second = await NewDocumentAsync(harness);
        harness.Workspace.Activate(first);
        Dispatcher.UIThread.RunJobs();
        EditDocument(first);

        var gate = new TaskCompletionSource<DirtyChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Dialogs.DirtyGate = gate;

        ClickTabCloseButton(harness, first);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, harness.Dialogs.DirtyShown);

        ClickTabHeader(harness, second);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(first, harness.Workspace.ActiveDocument);
        Assert.Same(first, TabStripOf(harness).SelectedItem);
        Assert.True(TabFor(harness, first).IsSelected);
        Assert.False(TabFor(harness, second).IsSelected);

        gate.SetResult(DirtyChoice.Cancel);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Close_WhileSaveAsDialogOpen_IsRefused()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        EditDocument(harness.ViewModel);
        harness.Dialogs.DirtyResult = DirtyChoice.Discard;

        var gate = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Dialogs.SavePickGate = gate;

        harness.Window.FindControl<MenuItem>("SaveAsCommand")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, harness.Dialogs.SavePickShown);

        harness.Window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.True(harness.Window.IsVisible);
        Assert.Equal(0, harness.Dialogs.DirtyShown);

        gate.SetResult(null);
        Dispatcher.UIThread.RunJobs();

        harness.Window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(harness.Window.IsVisible);
    }

    [AvaloniaFact]
    public void Command_ThatThrows_ClearsTheRunningFlag()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.Dialogs.PickOpenException = new InvalidOperationException("pick failed");

        harness.Window.FindControl<MenuItem>("OpenCommand")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        ErrorPresentation error = Assert.Single(harness.Dialogs.Errors);
        Assert.Equal("Open map", error.Title);
        Assert.Contains("pick failed", error.Message);

        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        harness.Window.FindControl<MenuItem>("NewCommand")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, harness.Workspace.Documents.Count);
    }

    [AvaloniaFact]
    public void LoadAssetsCommand_ThatThrows_ClearsTheRunningFlag()
    {
        using MainWindowHarness harness = MainWindowHarness.Create();
        harness.Dialogs.PickAssetDirectoryException = new InvalidOperationException("pick failed");

        harness.Window.FindControl<Button>("LoadAssetsButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        ErrorPresentation error = Assert.Single(harness.Dialogs.Errors);
        Assert.Equal("Error", error.Title);
        Assert.Contains("pick failed", error.Message);

        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        harness.Window.FindControl<MenuItem>("NewCommand")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, harness.Workspace.Documents.Count);
    }

    private static ListBox TabStripOf(MainWindowHarness harness)
        => harness.Window.FindControl<ListBox>("TabStrip")
           ?? throw new InvalidOperationException("missing TabStrip");

    private static ListBoxItem TabFor(MainWindowHarness harness, MapDocumentViewModel document)
        => TabStripOf(harness).ContainerFromItem(document) is ListBoxItem item
            ? item
            : throw new InvalidOperationException("no tab container for document");

    private static void ClickTabHeader(MainWindowHarness harness, MapDocumentViewModel document)
    {
        TextBlock label = TabFor(harness, document).GetVisualDescendants().OfType<TextBlock>().First();
        Point point = label.TranslatePoint(new Point(5, 5), harness.Window)!.Value;
        harness.Window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        harness.Window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
    }

    private static void ClickTabCloseButton(MainWindowHarness harness, MapDocumentViewModel document)
    {
        Button close = TabFor(harness, document).GetVisualDescendants().OfType<Button>().First();
        Point point = close.TranslatePoint(new Point(8, 8), harness.Window)!.Value;
        harness.Window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        harness.Window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
    }

    private static async Task<MapDocumentViewModel> NewDocumentAsync(MainWindowHarness harness)
    {
        harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await harness.Workspace.NewAsync();
        Dispatcher.UIThread.RunJobs();
        return harness.Workspace.ActiveDocument;
    }

    private static void EditDocument(MapDocumentViewModel document)
    {
        document.Brush = new MapTileLayer(1, 2);
        document.Session.BeginStroke(MapEditTool.Pencil, 0, 0);
        Assert.True(document.Session.CompleteStroke());
    }

    private string WriteTerrainAssetDirectory(string name, string terrainJson)
    {
        string directory = WriteAssetDirectory(name, TwoSheetJson);
        File.WriteAllBytes(Path.Combine(directory, "sheets", "1.png"), AssetFixture.PngSheet.Create(64, 64));
        File.WriteAllBytes(Path.Combine(directory, "sheets", "2.png"), AssetFixture.PngSheet.Create(64, 64));
        File.WriteAllText(Path.Combine(directory, TerrainAssetCatalog.FileName), terrainJson);
        return directory;
    }

    private void ClickTerrainAdd()
    {
        Find<Button>("TerrainAddButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private void ClickTerrainEdit()
    {
        Find<Button>("TerrainEditButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private void ClickLoadAssets(string directory)
    {
        _harness.Dialogs.AssetDirectoryPickResult = directory;
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private TerrainEditorController OpenEditorWithSelectedTerrain()
    {
        Guid terrainId = ViewModel.Terrains.Single().Id;
        ViewModel.SelectTerrain(terrainId);
        ClickTerrainEdit();
        TerrainEditorController controller = Window.TerrainEditorController!;
        Assert.False(controller.Session.IsDirty);
        return controller;
    }

    private static void MakeEditorDraftDirty(TerrainEditorController controller)
    {
        controller.ViewModel.Name = "Grass 2";
        controller.ViewModel.CommitPending();
        Assert.True(controller.Session.IsDirty);
    }

    [AvaloniaFact]
    public void TerrainEditor_Add_CreatesOneModelessEditorWithTheSharedGateAndAddsATerrain()
    {
        string directory = WriteTerrainAssetDirectory("assets-terrain", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        ClickTerrainAdd();

        TerrainEditorWindow editor = Assert.IsType<TerrainEditorWindow>(Window.TerrainEditor);
        Assert.True(editor.IsVisible);
        Assert.Same(Window, editor.Owner);
        Assert.True(Window.IsVisible);
        TerrainEditorController controller = Assert.IsType<TerrainEditorController>(Window.TerrainEditorController);
        Assert.Same(_harness.Assets.Gate, controller.Gate);
        Assert.Equal(2, controller.Session.CurrentCatalog.Terrains.Count);
        Assert.True(controller.Session.IsDirty);
        Assert.Empty(_harness.Dialogs.Errors);

        ClickTerrainAdd();
        Assert.Same(editor, Window.TerrainEditor);
        Assert.Same(controller, Window.TerrainEditorController);
        Assert.Equal(3, controller.Session.CurrentCatalog.Terrains.Count);
    }

    [AvaloniaFact]
    public void TerrainEditor_Edit_FocusesTheExistingEditorAndSelectsTheDocumentsTerrain()
    {
        string directory = WriteTerrainAssetDirectory("assets-terrain", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        Guid terrainId = ViewModel.Terrains.Single().Id;
        ViewModel.SelectTerrain(terrainId);
        ClickTerrainEdit();

        TerrainEditorWindow editor = Assert.IsType<TerrainEditorWindow>(Window.TerrainEditor);
        Assert.True(editor.IsVisible);
        Assert.Single(editor.ViewModel.Terrains);
        Assert.Equal(terrainId, editor.ViewModel.SelectedTerrain!.Id);
        Assert.False(Window.TerrainEditorController!.Session.IsDirty);

        ClickTerrainAdd();
        Assert.Same(editor, Window.TerrainEditor);
    }

    [AvaloniaFact]
    public void TerrainEditor_ClosedByUser_ClearsOwnershipSoTheNextCommandCreatesAFreshInstance()
    {
        string directory = WriteTerrainAssetDirectory("assets-terrain", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        ClickTerrainAdd();
        TerrainEditorWindow editor = Assert.IsType<TerrainEditorWindow>(Window.TerrainEditor);
        TerrainEditorController controller = Window.TerrainEditorController!;

        _harness.Dialogs.DirtyResult = DirtyChoice.Discard;
        editor.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(editor.IsVisible);
        Assert.Null(Window.TerrainEditor);
        Assert.Null(Window.TerrainEditorController);
        Assert.False(controller.Session.IsDirty);

        ClickTerrainAdd();
        TerrainEditorWindow second = Assert.IsType<TerrainEditorWindow>(Window.TerrainEditor);
        Assert.NotSame(editor, second);
        Assert.NotSame(controller, Window.TerrainEditorController);
        Assert.True(second.IsVisible);
    }

    [AvaloniaFact]
    public void TerrainEditor_Add_WithoutAssets_ShowsErrorAndCreatesNoEditor()
    {
        ClickTerrainAdd();

        ErrorPresentation error = Assert.Single(_harness.Dialogs.Errors);
        Assert.Equal("Terrain editor", error.Title);
        Assert.Null(Window.TerrainEditor);
        Assert.Null(Window.TerrainEditorController);
    }

    [AvaloniaFact]
    public void LoadAssets_InvalidCandidate_PreservesTerrainDraft()
    {
        string first = WriteTerrainAssetDirectory("assets-first", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(first));
        Dispatcher.UIThread.RunJobs();

        ClickTerrainAdd();
        TerrainEditorController controller = Window.TerrainEditorController!;
        Assert.True(controller.Session.IsDirty);

        string invalid = Path.Combine(_harness.TempDirectory, "assets-invalid");
        Directory.CreateDirectory(invalid);
        ClickLoadAssets(invalid);

        ErrorPresentation error = Assert.Single(_harness.Dialogs.Errors);
        Assert.Equal("Load assets", error.Title);
        Assert.Equal(0, _harness.Dialogs.DirtyShown);
        Assert.Equal(Path.GetFullPath(first), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.True(controller.Session.IsDirty);
        Assert.NotNull(Window.TerrainEditor);
    }

    [AvaloniaFact]
    public void LoadAssets_DirtyEditor_Save_SavesThenSwitchesRoot()
    {
        string first = WriteTerrainAssetDirectory("assets-first", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(first));
        Dispatcher.UIThread.RunJobs();

        TerrainEditorController controller = OpenEditorWithSelectedTerrain();
        MakeEditorDraftDirty(controller);
        TerrainCatalog saved = controller.Session.CurrentCatalog;

        string second = WriteAssetDirectory("assets-second", TwoSheetJson);
        _harness.Dialogs.DirtyResult = DirtyChoice.Save;
        ClickLoadAssets(second);

        Assert.Equal(1, _harness.Dialogs.DirtyShown);
        Assert.True(_harness.Assets.Current.IsAvailable);
        Assert.Equal(Path.GetFullPath(second), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.False(controller.Session.IsDirty);
        Assert.Same(saved, controller.Session.CurrentCatalog);
        Assert.NotNull(Window.TerrainEditor);
        Assert.Same(controller, Window.TerrainEditorController);
        Assert.Contains("Grass 2", File.ReadAllText(Path.Combine(first, TerrainAssetCatalog.FileName)));
        Assert.Empty(_harness.Dialogs.Errors);
    }

    [AvaloniaFact]
    public void LoadAssets_DirtyEditor_Discard_SwitchesRootAndDiscardsTheDraft()
    {
        string first = WriteTerrainAssetDirectory("assets-first", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(first));
        Dispatcher.UIThread.RunJobs();

        TerrainEditorController controller = OpenEditorWithSelectedTerrain();
        TerrainCatalog loaded = controller.Session.CurrentCatalog;
        MakeEditorDraftDirty(controller);

        string second = WriteAssetDirectory("assets-second", TwoSheetJson);
        _harness.Dialogs.DirtyResult = DirtyChoice.Discard;
        ClickLoadAssets(second);

        Assert.Equal(1, _harness.Dialogs.DirtyShown);
        Assert.Equal(Path.GetFullPath(second), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.False(controller.Session.IsDirty);
        Assert.Equal(loaded, controller.Session.CurrentCatalog);
        Assert.NotNull(Window.TerrainEditor);
        Assert.Empty(_harness.Dialogs.Errors);
    }

    [AvaloniaFact]
    public void LoadAssets_DirtyEditor_Cancel_PreservesRootAndDraft()
    {
        string first = WriteTerrainAssetDirectory("assets-first", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(first));
        Dispatcher.UIThread.RunJobs();

        TerrainEditorController controller = OpenEditorWithSelectedTerrain();
        MakeEditorDraftDirty(controller);
        TerrainCatalog draft = controller.Session.CurrentCatalog;

        string second = WriteAssetDirectory("assets-second", TwoSheetJson);
        _harness.Dialogs.DirtyResult = DirtyChoice.Cancel;
        ClickLoadAssets(second);

        Assert.Equal(1, _harness.Dialogs.DirtyShown);
        Assert.Equal(Path.GetFullPath(first), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.True(controller.Session.IsDirty);
        Assert.Same(draft, controller.Session.CurrentCatalog);
        Assert.NotNull(Window.TerrainEditor);
        Assert.Empty(_harness.Dialogs.Errors);
    }

    [AvaloniaFact]
    public void LoadAssets_DirtyEditor_SaveFails_PreservesRootAndDraft()
    {
        string first = WriteTerrainAssetDirectory("assets-first", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(first));
        Dispatcher.UIThread.RunJobs();

        TerrainEditorController controller = OpenEditorWithSelectedTerrain();
        MakeEditorDraftDirty(controller);
        TerrainCatalog draft = controller.Session.CurrentCatalog;

        string second = WriteAssetDirectory("assets-second", TwoSheetJson);
        _harness.Dialogs.DirtyResult = DirtyChoice.Save;
        _harness.Dialogs.ReplaceTerrainCatalogResult = TerrainExternalChangeChoice.Cancel;
        File.WriteAllText(Path.Combine(first, TerrainAssetCatalog.FileName), "{ externally changed }");
        ClickLoadAssets(second);

        Assert.Equal(1, _harness.Dialogs.DirtyShown);
        Assert.Equal(1, _harness.Dialogs.ReplaceTerrainCatalogShown);
        Assert.Equal(Path.GetFullPath(first), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.True(controller.Session.IsDirty);
        Assert.Same(draft, controller.Session.CurrentCatalog);
        Assert.NotNull(Window.TerrainEditor);
        Assert.Empty(_harness.Dialogs.Errors);
    }

    [AvaloniaFact]
    public void LoadAssets_RefreshedCandidateFails_PreservesRootAndDeferredDiscard()
    {
        string first = WriteTerrainAssetDirectory("assets-first", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(first));
        Dispatcher.UIThread.RunJobs();

        TerrainEditorController controller = OpenEditorWithSelectedTerrain();
        MakeEditorDraftDirty(controller);

        string second = WriteAssetDirectory("assets-second", TwoSheetJson);
        var gate = new TaskCompletionSource<DirtyChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Dialogs.DirtyGate = gate;
        _harness.Dialogs.AssetDirectoryPickResult = second;
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, _harness.Dialogs.DirtyShown);
        Directory.Delete(second, recursive: true);
        gate.SetResult(DirtyChoice.Discard);
        Dispatcher.UIThread.RunJobs();

        ErrorPresentation error = Assert.Single(_harness.Dialogs.Errors);
        Assert.Equal("Load assets", error.Title);
        Assert.Equal(Path.GetFullPath(first), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.True(controller.Session.IsDirty);
        Assert.Equal("Grass 2", controller.Session.CurrentCatalog.Terrains.Single().Name);
        Assert.NotNull(Window.TerrainEditor);
    }

    [AvaloniaFact]
    public void LoadAssets_SameRootAfterSave_LoadsTheSavedRevision()
    {
        string directory = WriteTerrainAssetDirectory("assets-same", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        TerrainEditorController controller = OpenEditorWithSelectedTerrain();
        TerrainFileRevision original = controller.Revision;
        MakeEditorDraftDirty(controller);
        TerrainCatalog saved = controller.Session.CurrentCatalog;

        _harness.Dialogs.DirtyResult = DirtyChoice.Save;
        ClickLoadAssets(directory);

        Assert.Equal(1, _harness.Dialogs.DirtyShown);
        Assert.True(_harness.Assets.Current.IsAvailable);
        Assert.NotEqual(original, controller.Revision);
        Assert.Equal(saved, _harness.Assets.Current.Terrain.Catalog);
        Assert.False(controller.Session.IsDirty);
        Assert.NotNull(Window.TerrainEditor);
        Assert.Empty(_harness.Dialogs.Errors);
    }

    [AvaloniaFact]
    public async Task LoadAssets_WhileTerrainSaveInFlight_WaitsForTheSaveThenSwitches()
    {
        string first = WriteTerrainAssetDirectory("assets-first", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(first));
        Dispatcher.UIThread.RunJobs();

        TerrainEditorController controller = OpenEditorWithSelectedTerrain();
        MakeEditorDraftDirty(controller);

        File.WriteAllText(Path.Combine(first, TerrainAssetCatalog.FileName), "{ externally changed }");
        var conflictGate = new TaskCompletionSource<TerrainExternalChangeChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
        _harness.Dialogs.ReplaceTerrainCatalogGate = conflictGate;
        Task saveTask = controller.SaveAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, _harness.Dialogs.ReplaceTerrainCatalogShown);
        Assert.True(controller.Gate.IsBusy);

        string second = WriteAssetDirectory("assets-second", TwoSheetJson);
        _harness.Dialogs.AssetDirectoryPickResult = second;
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Path.GetFullPath(first), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.Equal(0, _harness.Dialogs.DirtyShown);

        conflictGate.SetResult(TerrainExternalChangeChoice.Overwrite);
        Dispatcher.UIThread.RunJobs();
        await saveTask;

        Assert.Equal(Path.GetFullPath(second), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.Equal(0, _harness.Dialogs.DirtyShown);
        Assert.False(controller.Session.IsDirty);
        Assert.NotNull(Window.TerrainEditor);
        Assert.Empty(_harness.Dialogs.Errors);
    }

    [AvaloniaFact]
    public void LoadAssets_MidTerrainStroke_CancelsTheTerrainStroke()
    {
        string first = WriteTerrainAssetDirectory("assets-first", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(first));
        Dispatcher.UIThread.RunJobs();

        Guid terrainId = ViewModel.Terrains.Single().Id;
        ViewModel.SelectTerrain(terrainId);
        Point tileCenter = Window.Canvas.TranslatePoint(new Point(16, 16), Window)!.Value;
        Window.MouseDown(tileCenter, MouseButton.Left, RawInputModifiers.None);
        Assert.True(ViewModel.Session.HasActiveStroke);
        Assert.Equal(new MapTileLayer(1, 10), ViewModel.Session.Document[0, 0].GetLayer(0));

        string second = WriteAssetDirectory("assets-second", TwoSheetJson);
        ClickLoadAssets(second);

        Assert.Equal(Path.GetFullPath(second), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.False(ViewModel.Session.HasActiveStroke);
        Assert.Equal(new MapTileLayer(0, 0), ViewModel.Session.Document[0, 0].GetLayer(0));
    }

    [AvaloniaFact]
    public void LoadAssets_MidManualStroke_CommitsTheStrokeBeforeTheSwap()
    {
        string first = WriteTerrainAssetDirectory("assets-first", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(first));
        Dispatcher.UIThread.RunJobs();

        ViewModel.ActiveTool = MapEditTool.Pencil;
        ViewModel.Brush = new MapTileLayer(2, 20);
        Point tileCenter = Window.Canvas.TranslatePoint(new Point(16, 16), Window)!.Value;
        Window.MouseDown(tileCenter, MouseButton.Left, RawInputModifiers.None);
        Assert.True(ViewModel.Session.HasActiveStroke);

        string second = WriteAssetDirectory("assets-second", TwoSheetJson);
        ClickLoadAssets(second);

        Assert.Equal(Path.GetFullPath(second), _harness.Assets.Current.Cache.AssetDirectory);
        Assert.False(ViewModel.Session.HasActiveStroke);
        Assert.True(ViewModel.Session.CanUndo);
        Assert.Equal(new MapTileLayer(2, 20), ViewModel.Session.Document[0, 0].GetLayer(0));
    }

}

public class MainWindowGraphicViewerTests : IDisposable
{
    private const string ManifestA = """
        { "tileSize": 32, "sheets": { "1": { "10": [0, 0, 32, 32], "11": [32, 0, 32, 32] } } }
        """;

    private const string AnimationA = """
        { "version": 1,
          "sheets": { "1": { "categories": [ { "name": "Body", "id": 1 } ] } },
          "animations": [ { "ownerSheet": 1, "id": 10, "fps": 8, "frames": [[1, 10], [1, 11]] } ] }
        """;

    private const string InvalidAnimationA = """
        { "version": 1,
          "sheets": { "1": { "categories": [ { "name": "Body", "id": 1 } ] } },
          "animations": [ { "ownerSheet": 1, "id": 10, "fps": 8, "frames": [[1, 99]] } ] }
        """;

    private const string ManifestB = """
        { "tileSize": 32, "sheets": { "5": { "50": [0, 0, 32, 32], "51": [32, 0, 32, 32] } } }
        """;

    private const string AnimationB = """
        { "version": 1,
          "sheets": { "5": { "categories": [ { "name": "Tiles" } ] } },
          "animations": [ { "ownerSheet": 5, "id": 10, "fps": 8, "frames": [[5, 50], [5, 51]] } ] }
        """;

    private readonly MainWindowHarness _harness = MainWindowHarness.Create();

    public void Dispose() => _harness.Dispose();

    private MainWindow Window => _harness.Window;

    private T Find<T>(string name) where T : Control
        => Window.FindControl<T>(name) ?? throw new InvalidOperationException($"missing control {name}");

    private string WriteAssetDirectory(string name, string manifestJson, string? animationJson, int sheetId)
    {
        string directory = Path.Combine(_harness.TempDirectory, name);
        Directory.CreateDirectory(Path.Combine(directory, "sheets"));
        File.WriteAllText(Path.Combine(directory, "manifest.json"), manifestJson);
        if (animationJson is not null)
        {
            File.WriteAllText(Path.Combine(directory, GraphicAnimationManifest.FileName), animationJson);
        }

        File.WriteAllBytes(Path.Combine(directory, "sheets", $"{sheetId}.png"), AssetFixture.PngSheet.Create(64, 32));
        return directory;
    }

    private void OpenValidAssets(string name = "assets-a")
    {
        string directory = WriteAssetDirectory(name, ManifestA, AnimationA, 1);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();
    }

    private void ClickGraphicViewer()
    {
        MenuItem command = Window.FindControl<MenuItem>("GraphicViewerCommand")
            ?? throw new InvalidOperationException("missing GraphicViewerCommand menu item");
        command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private GraphicViewerWindow OpenViewer()
    {
        OpenValidAssets();
        ClickGraphicViewer();
        return Assert.IsType<GraphicViewerWindow>(Window.GraphicViewer);
    }

    [AvaloniaFact]
    public void Layout_ContainsToolsMenuWithGraphicViewerCommand()
    {
        Assert.NotNull(Window.FindControl<MenuItem>("ToolsMenu"));
        Assert.NotNull(Window.FindControl<MenuItem>("GraphicViewerCommand"));
        Assert.Null(Window.GraphicViewer);
    }

    [AvaloniaFact]
    public void GraphicViewer_WithoutLoadedAssets_ShowsOneErrorAndCreatesNoViewer()
    {
        ClickGraphicViewer();

        ErrorPresentation error = Assert.Single(_harness.Dialogs.Errors);
        Assert.Equal("Graphic Viewer", error.Title);
        Assert.False(_harness.Assets.Current.IsAvailable);
        Assert.Null(Window.GraphicViewer);
    }

    [AvaloniaFact]
    public void GraphicViewer_MissingSidecar_ShowsTheExactAvailabilityReasonAndCreatesNoViewer()
    {
        string directory = WriteAssetDirectory("assets-nosidecar", ManifestA, null, 1);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();
        Assert.False(_harness.Assets.Current.GraphicViewerAvailability.IsAvailable);

        ClickGraphicViewer();

        ErrorPresentation error = Assert.Single(_harness.Dialogs.Errors);
        Assert.Equal("Graphic Viewer", error.Title);
        Assert.Equal(_harness.Assets.Current.GraphicViewerAvailability.Diagnostic, error.Message);
        Assert.Null(Window.GraphicViewer);
    }

    [AvaloniaFact]
    public void GraphicViewer_InvalidSidecar_ShowsTheExactAvailabilityReasonAndCreatesNoViewer()
    {
        string directory = WriteAssetDirectory("assets-badsidecar", ManifestA, InvalidAnimationA, 1);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();
        Assert.False(_harness.Assets.Current.GraphicViewerAvailability.IsAvailable);

        ClickGraphicViewer();

        ErrorPresentation error = Assert.Single(_harness.Dialogs.Errors);
        Assert.Equal("Graphic Viewer", error.Title);
        Assert.Equal(_harness.Assets.Current.GraphicViewerAvailability.Diagnostic, error.Message);
        Assert.Contains("missing from the sprite manifest", error.Message);
        Assert.Null(Window.GraphicViewer);
    }

    [AvaloniaFact]
    public void GraphicViewer_ValidAssets_CreatesAnOwnedModelessViewer()
    {
        GraphicViewerWindow viewer = OpenViewer();

        Assert.True(viewer.IsVisible);
        Assert.Same(Window, viewer.Owner);
        Assert.True(Window.IsVisible);
        Assert.True(Window.IsEnabled);
        Assert.Empty(_harness.Dialogs.Errors);
        Assert.Equal(new[] { 1 }, viewer.ViewModel.Sheets);
    }

    [AvaloniaFact]
    public void GraphicViewer_RepeatedCommand_ActivatesTheSameInstanceWithoutDuplicates()
    {
        GraphicViewerWindow viewer = OpenViewer();

        ClickGraphicViewer();
        ClickGraphicViewer();

        Assert.Same(viewer, Window.GraphicViewer);
        Assert.True(viewer.IsVisible);
        Assert.Empty(_harness.Dialogs.Errors);
    }

    [AvaloniaFact]
    public void GraphicViewer_ClosedByUser_ClearsOwnershipSoTheNextCommandCreatesAFreshInstance()
    {
        GraphicViewerWindow viewer = OpenViewer();
        AvaloniaSpriteSheetImage sheetImage = viewer.SheetImage!;
        viewer.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.Null(Window.GraphicViewer);
        Assert.Equal(1, sheetImage.DisposeCount);

        ClickGraphicViewer();
        GraphicViewerWindow second = Assert.IsType<GraphicViewerWindow>(Window.GraphicViewer);
        Assert.NotSame(viewer, second);
        Assert.True(second.IsVisible);
        Assert.False(viewer.IsVisible);
    }

    [AvaloniaFact]
    public void GraphicViewer_AssetReplacementWithValidMetadata_UpdatesTheOpenViewer()
    {
        GraphicViewerWindow viewer = OpenViewer();
        AvaloniaSpriteSheetImage oldSheet = viewer.SheetImage!;

        string directoryB = WriteAssetDirectory("assets-b", ManifestB, AnimationB, 5);
        Assert.True(_harness.Assets.TryOpen(directoryB));
        Dispatcher.UIThread.RunJobs();

        Assert.True(viewer.IsVisible);
        Assert.True(viewer.ViewModel.IsAvailable);
        Assert.Equal(new[] { 5 }, viewer.ViewModel.Sheets);
        AvaloniaSpriteSheetImage newSheet = Assert.IsType<AvaloniaSpriteSheetImage>(viewer.SheetImage);
        Assert.NotSame(oldSheet, newSheet);
        Assert.Same(newSheet, viewer.SheetControl.Image);
        Assert.Equal(1, oldSheet.DisposeCount);
    }

    [AvaloniaFact]
    public void GraphicViewer_AssetReplacementWithInvalidMetadata_LeavesItOpenAndUnavailable()
    {
        GraphicViewerWindow viewer = OpenViewer();
        AvaloniaSpriteSheetImage oldSheet = viewer.SheetImage!;

        string directoryB = WriteAssetDirectory("assets-bad", ManifestA, InvalidAnimationA, 1);
        Assert.True(_harness.Assets.TryOpen(directoryB));
        Dispatcher.UIThread.RunJobs();

        Assert.True(viewer.IsVisible);
        Assert.False(viewer.ViewModel.IsAvailable);
        Assert.False(_harness.Assets.Current.GraphicViewerAvailability.IsAvailable);
        Assert.Equal(1, oldSheet.DisposeCount);
    }

    [AvaloniaFact]
    public void GraphicViewer_SelectionAndPlayback_LeaveTheActiveDocumentUntouched()
    {
        OpenValidAssets();
        MapDocumentViewModel document = _harness.ViewModel;
        document.Session.Document.SetLayer(0, 0, 0, new MapTileLayer(7, 7));
        MapTileLayer brush = new MapTileLayer(3, 9);
        document.Brush = brush;

        ClickGraphicViewer();
        GraphicViewerWindow viewer = Assert.IsType<GraphicViewerWindow>(Window.GraphicViewer);
        Assert.True(viewer.ViewModel.TrySelectFrameAt(16, 16));
        viewer.ViewModel.Play();
        viewer.ViewModel.Zoom = 4.0;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new MapTileLayer(7, 7), document.Session.Document[0, 0].GetLayer(0));
        Assert.Equal(brush, document.Brush);
        Assert.False(document.Session.IsDirty);
        Assert.False(document.CanUndo);
        Assert.False(document.CanRedo);
        Assert.Equal(100, document.ZoomPercent);
    }

    private string WriteTerrainAssetDirectory(string name, string terrainJson)
    {
        string directory = Path.Combine(_harness.TempDirectory, name);
        Directory.CreateDirectory(Path.Combine(directory, "sheets"));
        File.WriteAllText(Path.Combine(directory, "manifest.json"), AssetFixture.ManifestJson);
        File.WriteAllBytes(Path.Combine(directory, "sheets", "1.png"), AssetFixture.PngSheet.Create(64, 64));
        File.WriteAllBytes(Path.Combine(directory, "sheets", "2.png"), AssetFixture.PngSheet.Create(64, 64));
        File.WriteAllText(Path.Combine(directory, TerrainAssetCatalog.FileName), terrainJson);
        AssetFixture.WriteAnimationSidecar(directory, AssetFixture.AnimationSidecarJson);
        return directory;
    }

    [AvaloniaFact]
    public void TerrainTabs_LeftPanelHasTilesAndTerrainsWithTilesActive()
    {
        TabControl tabs = Find<TabControl>("LeftTabs");
        Assert.Equal(2, tabs.Items.Count);
        Assert.Equal(0, tabs.SelectedIndex);

        TabItem tilesTab = Assert.IsType<TabItem>(tabs.Items[0]);
        TabItem terrainsTab = Assert.IsType<TabItem>(tabs.Items[1]);
        Assert.Equal("Tiles", tilesTab.Header);
        Assert.Equal("Terrains", terrainsTab.Header);
        Assert.NotNull(Find<ComboBox>("SheetCombo"));
        Assert.NotNull(Find<Grid>("PaletteHost"));
        Assert.NotNull(Find<ComboBox>("TerrainCombo"));
        Assert.NotNull(Find<Button>("TerrainAddButton"));
        Assert.NotNull(Find<Button>("TerrainEditButton"));
    }

    [AvaloniaFact]
    public void TerrainTabs_TilesPreservesSheetBrushAndPalette()
    {
        _harness.Dialogs.AssetDirectoryPickResult = WriteAssetDirectory("assets-tiles", ManifestA, AnimationA, 1);
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.True(_harness.Assets.Current.IsAvailable);
        Assert.Single(Find<ComboBox>("SheetCombo").Items);
        Assert.NotNull(Find<TextBox>("BrushSheet"));
        Assert.NotNull(Find<TextBox>("BrushGraphic"));
        Assert.Same(Window.Palette, Find<Border>("PaletteBorder").Child);
        Assert.True(Window.Palette.Bounds.Height > 0);
    }

    [AvaloniaFact]
    public void TerrainSelector_WithoutACatalog_DisablesSelectorAndEditButKeepsAdd()
    {
        ComboBox combo = Find<ComboBox>("TerrainCombo");
        Button add = Find<Button>("TerrainAddButton");
        Button edit = Find<Button>("TerrainEditButton");

        Assert.False(combo.IsEnabled);
        Assert.Empty(combo.Items);
        Assert.True(add.IsEnabled);
        Assert.False(edit.IsEnabled);
        Assert.False(Find<TextBlock>("TerrainDiagnosticText").IsVisible);
    }

    [AvaloniaFact]
    public void TerrainSelector_ValidEmptyCatalog_DisablesSelectorAndEditButKeepsAdd()
    {
        _harness.Dialogs.AssetDirectoryPickResult = WriteAssetDirectory("assets-empty", ManifestA, AnimationA, 1);
        Find<Button>("LoadAssetsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        TerrainCatalogLoadResult availability = _harness.ViewModel.TerrainAvailability!;
        Assert.True(availability.IsValid);
        Assert.Null(availability.Catalog);

        Find<TabControl>("LeftTabs").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();

        Assert.True(Find<Button>("TerrainAddButton").IsEnabled);
        Assert.False(Find<ComboBox>("TerrainCombo").IsEnabled);
        Assert.Empty(Find<ComboBox>("TerrainCombo").Items);
        Assert.False(Find<Button>("TerrainEditButton").IsEnabled);
    }

    [AvaloniaFact]
    public void TerrainSelector_ValidCatalog_PopulatesEntriesAndSelectingActivatesTheTerrainTool()
    {
        string directory = AssetFixture.WriteTerrainAssetDirectory(_harness.TempDirectory, "assets-terrain", AssetFixture.GrassWaterCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        ComboBox combo = Find<ComboBox>("TerrainCombo");
        Button add = Find<Button>("TerrainAddButton");
        Button edit = Find<Button>("TerrainEditButton");
        Assert.True(combo.IsEnabled);
        Assert.Equal(2, combo.Items.Count);
        Assert.True(add.IsEnabled);
        Assert.True(edit.IsEnabled);
        Assert.Equal(_harness.ViewModel.Terrains[0].Id, ((TerrainChoice)combo.SelectedItem!).Id);
        Assert.Equal(MapEditTool.Pencil, _harness.ViewModel.ActiveTool);

        combo.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();

        Guid terrainId = _harness.ViewModel.Terrains[1].Id;
        Assert.Equal(terrainId, _harness.ViewModel.SelectedTerrainId);
        Assert.Equal(MapEditTool.Terrain, _harness.ViewModel.ActiveTool);
        Assert.True(Find<ToggleButton>("TerrainTool").IsChecked);
        Assert.True(edit.IsEnabled);
    }

    [AvaloniaFact]
    public async Task TerrainSelector_MultiDocument_EachDocumentKeepsItsOwnSelection()
    {
        string directory = AssetFixture.WriteTerrainAssetDirectory(_harness.TempDirectory, "assets-terrain", AssetFixture.GrassWaterCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        MapDocumentViewModel first = _harness.ViewModel;
        _harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await _harness.Workspace.NewAsync();
        MapDocumentViewModel second = _harness.Workspace.ActiveDocument;
        Dispatcher.UIThread.RunJobs();

        ComboBox combo = Find<ComboBox>("TerrainCombo");
        combo.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Guid waterId = second.Terrains[1].Id;
        Assert.Equal(waterId, second.SelectedTerrainId);
        Assert.Equal(MapEditTool.Terrain, second.ActiveTool);

        _harness.Workspace.Activate(first);
        Dispatcher.UIThread.RunJobs();

        Guid grassId = first.Terrains[0].Id;
        Assert.Equal(grassId, first.SelectedTerrainId);
        Assert.Equal(MapEditTool.Pencil, first.ActiveTool);
        Assert.Equal(grassId, ((TerrainChoice)combo.SelectedItem!).Id);
        Assert.False(Find<ToggleButton>("TerrainTool").IsChecked == true);

        _harness.Workspace.Activate(second);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(waterId, second.SelectedTerrainId);
        Assert.Equal(MapEditTool.Terrain, second.ActiveTool);
        Assert.Equal(waterId, ((TerrainChoice)combo.SelectedItem!).Id);
        Assert.True(Find<ToggleButton>("TerrainTool").IsChecked);
    }

    [AvaloniaFact]
    public void TerrainSelector_WithoutAPriorSelection_DefaultsToTheFirstTerrain()
    {
        string directory = WriteTerrainAssetDirectory("assets-terrain", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        Find<TabControl>("LeftTabs").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();

        ComboBox combo = Find<ComboBox>("TerrainCombo");
        TerrainChoice selected = (TerrainChoice)combo.SelectedItem!;
        Assert.Equal(_harness.ViewModel.Terrains[0].Id, selected.Id);
        Assert.Equal(selected.Id, _harness.ViewModel.SelectedTerrainId);
        Assert.Equal(MapEditTool.Pencil, _harness.ViewModel.ActiveTool);
    }

    [AvaloniaFact]
    public void TerrainTool_WithoutASelectedTerrain_StaysUncheckedAndLeavesTheTool()
    {
        string directory = WriteAssetDirectory("assets-plain", ManifestA, null, 1);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();
        _harness.ViewModel.ActiveTool = MapEditTool.Eraser;

        ToggleButton terrainTool = Find<ToggleButton>("TerrainTool");
        terrainTool.IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.False(terrainTool.IsChecked);
        Assert.Equal(MapEditTool.Eraser, _harness.ViewModel.ActiveTool);
        Assert.Null(_harness.ViewModel.SelectedTerrainId);
    }

    [AvaloniaFact]
    public void TerrainTool_WithASelectedTerrain_ActivatesTheTerrainTool()
    {
        string directory = WriteTerrainAssetDirectory("assets-terrain", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();
        _harness.ViewModel.ActiveTool = MapEditTool.Eraser;
        Guid terrainId = _harness.ViewModel.Terrains.Single().Id;
        _harness.ViewModel.SelectTerrain(terrainId);
        _harness.ViewModel.ActiveTool = MapEditTool.Eraser;

        ToggleButton terrainTool = Find<ToggleButton>("TerrainTool");
        terrainTool.IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(terrainTool.IsChecked);
        Assert.Equal(MapEditTool.Terrain, _harness.ViewModel.ActiveTool);
        Assert.Equal(terrainId, _harness.ViewModel.SelectedTerrainId);
    }

    [AvaloniaFact]
    public void TerrainSelector_MalformedCatalog_ShowsTheDiagnosticAndKeepsTilesUsable()
    {
        string directory = WriteTerrainAssetDirectory("assets-malformed", "{ this is not json");
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        TerrainCatalogLoadResult availability = _harness.ViewModel.TerrainAvailability!;
        Assert.False(availability.IsValid);
        TextBlock diagnostic = Find<TextBlock>("TerrainDiagnosticText");
        Assert.True(diagnostic.IsVisible);
        Assert.Equal(availability.Diagnostic, diagnostic.Text);
        Assert.False(Find<ComboBox>("TerrainCombo").IsEnabled);
        Assert.True(Find<Button>("TerrainAddButton").IsEnabled);
        Assert.False(Find<Button>("TerrainEditButton").IsEnabled);

        Assert.True(Find<ComboBox>("SheetCombo").IsEnabled);
        Assert.Same(Window.Palette, Find<Border>("PaletteBorder").Child);
        Assert.True(Window.Palette.Bounds.Height > 0);
    }

    [AvaloniaFact]
    public void TerrainPublication_OnlyRedrawsThumbnailsAndKeepsTheGraphicViewer()
    {
        string directory = WriteTerrainAssetDirectory("assets-terrain", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();
        ClickGraphicViewer();
        GraphicViewerWindow viewer = Assert.IsType<GraphicViewerWindow>(Window.GraphicViewer);

        using TerrainOperationLease operation = _harness.Assets.Gate.AcquireAsync().GetAwaiter().GetResult();
        TerrainCatalogLoadResult reload = TerrainAssetCatalog.Load(directory, _harness.Assets.Current.Cache.Manifest!);
        ITerrainCatalogLoadedPublication publication = _harness.Assets.PrepareLoaded(operation, _harness.Assets.Current, reload, TerrainLoadedPublicationKind.ValidReload);
        publication.Commit();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(viewer, Window.GraphicViewer);
        Assert.True(viewer.IsVisible);
        Assert.True(Find<ComboBox>("TerrainCombo").IsEnabled);
        Assert.Single(Find<ComboBox>("TerrainCombo").Items);
    }

    [AvaloniaFact]
    public async Task TerrainSelector_ClosedDocumentDisposesItsThumbnails()
    {
        string directory = WriteTerrainAssetDirectory("assets-terrain", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        _harness.Dialogs.NewMapResult = new NewMapRequest(100, 100);
        await _harness.Workspace.NewAsync();
        MapDocumentViewModel second = _harness.Workspace.ActiveDocument;
        Dispatcher.UIThread.RunJobs();
        Find<TabControl>("LeftTabs").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        int thumbnailsBefore = Window.GetVisualDescendants().OfType<TerrainThumbnailControl>().Count();
        Assert.True(thumbnailsBefore > 0);

        Assert.True(await _harness.Workspace.CloseAsync(second));
        Dispatcher.UIThread.RunJobs();

        int thumbnailsAfter = Window.GetVisualDescendants().OfType<TerrainThumbnailControl>().Count();
        Assert.Equal(thumbnailsBefore, thumbnailsAfter);
    }

    // On real platforms the dropdown content lives in a separate visual tree, so the
    // thumbnail's Assets binding (Tree=Logical in MainWindow.axaml) depends on the
    // logical chain reaching the window.
    [AvaloniaFact]
    public void TerrainSelector_DropdownThumbnail_LogicalTreeReachesTheWindow()
    {
        string directory = WriteTerrainAssetDirectory("assets-terrain", AssetFixture.TerrainCatalogJson);
        Assert.True(_harness.Assets.TryOpen(directory));
        Dispatcher.UIThread.RunJobs();

        Find<TabControl>("LeftTabs").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        ComboBox combo = Find<ComboBox>("TerrainCombo");
        combo.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        Popup popup = combo.GetVisualDescendants().OfType<Popup>().Single();
        TerrainThumbnailControl thumbnail = popup.Child!.GetVisualDescendants().OfType<TerrainThumbnailControl>().Single();
        Assert.NotNull(((ILogical)thumbnail).FindLogicalAncestorOfType<MainWindow>());
    }
}
