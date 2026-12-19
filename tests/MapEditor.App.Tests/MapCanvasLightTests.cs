using System.Linq;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using MapEditor.App.Tests.Fakes;
using MapEditor.App.ViewModels;
using MapEditor.Core;
using MapEditor.Rendering;
using Xunit;

namespace MapEditor.App.Tests;

public partial class MapCanvasTests
{
    private static Harness LightHarness(params MapLight[] lights)
    {
        Harness harness = CreateSmallMapAsync();
        harness.ViewModel.Session.Document.Lights.AddRange(lights);
        harness.ViewModel.ActiveTool = MapEditTool.Light;
        return harness;
    }

    private static MapLight Lamp(int x, int y) => LightPresets.Lamp.Apply(new MapLight(x, y, 0, 0, 0, 0, MapLightFlags.None, null));

    private static void Click(Harness harness, Point point, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        harness.Window.MouseDown(point, MouseButton.Left, modifiers);
        harness.Window.MouseUp(point, MouseButton.Left, modifiers);
    }

    private static void Drag(Harness harness, Point from, Point to)
    {
        harness.Window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
        harness.Window.MouseMove(to, RawInputModifiers.None);
        harness.Window.MouseUp(to, MouseButton.Left, RawInputModifiers.None);
    }

    [AvaloniaFact]
    public void LightTool_ClickEmptySpaceAddsSnappedLightAndSelectsIt()
    {
        using Harness harness = LightHarness();

        Click(harness, new Point(43, 29));

        MapLight light = Assert.Single(harness.ViewModel.Session.Document.Lights);
        Assert.Equal((40, 32), (light.X, light.Y));
        Assert.Equal(LightPresets.Lamp.Radius, light.Radius);
        Assert.Equal(0, harness.ViewModel.SelectedLight);
        Assert.True(harness.ViewModel.Undo());
        Assert.Empty(harness.ViewModel.Session.Document.Lights);
    }

    [AvaloniaFact]
    public void LightTool_ShiftClickPlacesWithoutSnapping()
    {
        using Harness harness = LightHarness();

        Click(harness, new Point(43, 29), RawInputModifiers.Shift);

        MapLight light = Assert.Single(harness.ViewModel.Session.Document.Lights);
        Assert.Equal((43, 29), (light.X, light.Y));
    }

    [AvaloniaFact]
    public void LightTool_ClickOutsideTheMapAddsNothing()
    {
        using Harness harness = LightHarness();

        Click(harness, new Point(MapSize * Cell + 40, 10));

        Assert.Empty(harness.ViewModel.Session.Document.Lights);
    }

    [AvaloniaFact]
    public void LightTool_DragMovesALightAsOneUndoStep()
    {
        using Harness harness = LightHarness(Lamp(40, 40));

        Drag(harness, new Point(42, 41), new Point(82, 65));

        MapLight light = harness.ViewModel.Session.Document.Lights[0];
        Assert.Equal((80, 64), (light.X, light.Y));
        Assert.Equal(0, harness.ViewModel.SelectedLight);
        Assert.True(harness.ViewModel.Undo());
        Assert.Equal((40, 40), (harness.ViewModel.Session.Document.Lights[0].X, harness.ViewModel.Session.Document.Lights[0].Y));
        Assert.False(harness.ViewModel.Session.CanUndo);
    }

    [AvaloniaFact]
    public void LightTool_ClickingALightSelectsItWithoutMovingIt()
    {
        using Harness harness = LightHarness(Lamp(40, 40), Lamp(100, 40));

        Click(harness, new Point(101, 42));

        Assert.Equal(1, harness.ViewModel.SelectedLight);
        Assert.False(harness.ViewModel.Session.CanUndo);
    }

    [AvaloniaFact]
    public void LightTool_DraggingTheRingResizesWithinLimits()
    {
        var small = Lamp(40, 40) with { Radius = 30 };
        using Harness harness = LightHarness(small);
        harness.ViewModel.SelectedLight = 0;

        Drag(harness, new Point(70, 40), new Point(90, 40));
        Assert.Equal(50, harness.ViewModel.Session.Document.Lights[0].Radius);

        Drag(harness, new Point(90, 40), new Point(42, 40));
        Assert.Equal(LightPresets.MinRadius, harness.ViewModel.Session.Document.Lights[0].Radius);
    }

    [AvaloniaFact]
    public void LightTool_DeleteDuplicateAndNudgeEditTheSelectedLight()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        MapDocumentViewModel vm = harness.ViewModel;
        vm.SelectedLight = 0;

        Assert.True(vm.DuplicateSelectedLight());
        Assert.Equal(1, vm.SelectedLight);
        Assert.Equal((56, 56), (vm.Session.Document.Lights[1].X, vm.Session.Document.Lights[1].Y));

        Assert.True(vm.NudgeSelectedLight(-8, 1));
        Assert.Equal((48, 57), (vm.Session.Document.Lights[1].X, vm.Session.Document.Lights[1].Y));

        Assert.True(vm.RemoveSelectedLight());
        Assert.Null(vm.SelectedLight);
        Assert.Single(vm.Session.Document.Lights);
    }

    [AvaloniaFact]
    public void LightTool_NudgeStopsAtTheMapEdge()
    {
        using Harness harness = LightHarness(Lamp(2, 2));
        harness.ViewModel.SelectedLight = 0;

        harness.ViewModel.NudgeSelectedLight(-8, -8);

        Assert.Equal((0, 0), (harness.ViewModel.Session.Document.Lights[0].X, harness.ViewModel.Session.Document.Lights[0].Y));
    }

    [AvaloniaFact]
    public void Undo_ClearsASelectionThatNoLongerExists()
    {
        using Harness harness = LightHarness();
        Click(harness, new Point(40, 40));
        Assert.Equal(0, harness.ViewModel.SelectedLight);

        harness.ViewModel.Undo();

        Assert.Null(harness.ViewModel.SelectedLight);
    }

    [AvaloniaFact]
    public void SwitchingTools_SelectsTheLightsRowAndClearsTheSelectedLight()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        Assert.True(harness.ViewModel.LightsSelected);
        harness.ViewModel.SelectedLight = 0;

        harness.ViewModel.ActiveTool = MapEditTool.Pencil;

        Assert.Null(harness.ViewModel.SelectedLight);
    }

    [AvaloniaFact]
    public void Render_DrawsLightMarkersWithARingOnlyForTheSelectedLight()
    {
        using Harness harness = LightHarness(Lamp(40, 40), Lamp(100, 40));
        harness.ViewModel.SelectedLight = 1;
        RecordingMapDrawTarget target = new();

        harness.Canvas.RenderMap(target);

        Assert.Equal(3, target.Ellipses.Count);
        Assert.Single(target.Ellipses, e => e.Fill is null && e.Radius == LightPresets.Lamp.Radius);
    }

    [AvaloniaFact]
    public void Render_HidesLightMarkersWhenLightsAreHidden()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        harness.ViewModel.ShowLights = false;
        RecordingMapDrawTarget target = new();

        harness.Canvas.RenderMap(target);

        Assert.Empty(target.Ellipses);
    }

    [AvaloniaFact]
    public void Render_OtherToolsShowMarkersWithoutRings()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        harness.ViewModel.SelectedLight = 0;
        harness.ViewModel.ActiveTool = MapEditTool.Pencil;
        RecordingMapDrawTarget target = new();

        harness.Canvas.RenderMap(target);

        Assert.Single(target.Ellipses);
    }

    [AvaloniaFact]
    public void Panel_EditsWithNoSelectionChangeTheDefaultsOnly()
    {
        using Harness harness = LightHarness();
        MapDocumentViewModel vm = harness.ViewModel;

        vm.ApplyLightPreset(LightPresets.Torch);

        Assert.Same(LightPresets.Torch, vm.CurrentPreset);
        Assert.False(vm.Session.CanUndo);
        Click(harness, new Point(40, 40));
        Assert.Equal(LightPresets.Torch.Radius, vm.Session.Document.Lights[0].Radius);
        Assert.Equal(LightPresets.Torch.Color, vm.Session.Document.Lights[0].Color);
    }

    [AvaloniaFact]
    public void Panel_EditingAFieldSwitchesThePresetToCustom()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        MapDocumentViewModel vm = harness.ViewModel;
        vm.SelectedLight = 0;
        Assert.Same(LightPresets.Lamp, vm.CurrentPreset);

        vm.EditCurrentLight(vm.CurrentLight with { Radius = 99 }, commit: true);

        Assert.Null(vm.CurrentPreset);
        Assert.Equal(99, vm.Session.Document.Lights[0].Radius);
    }

    [AvaloniaFact]
    public void Panel_PendingEditsPreviewThenCommitAsOneUndoStep()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        MapDocumentViewModel vm = harness.ViewModel;
        vm.SelectedLight = 0;

        vm.EditCurrentLight(vm.CurrentLight with { Radius = 60 }, commit: false);
        vm.EditCurrentLight(vm.CurrentLight with { Radius = 70 }, commit: false);
        Assert.Equal(70, vm.CurrentLight.Radius);
        Assert.Equal(LightPresets.Lamp.Radius, vm.Session.Document.Lights[0].Radius);
        Assert.False(vm.Session.CanUndo);

        vm.EditCurrentLight(vm.CurrentLight with { Radius = 80 }, commit: true);

        Assert.Null(vm.PendingLight);
        Assert.Equal(80, vm.Session.Document.Lights[0].Radius);
        Assert.True(vm.Undo());
        Assert.Equal(LightPresets.Lamp.Radius, vm.Session.Document.Lights[0].Radius);
        Assert.False(vm.Session.CanUndo);
    }

    [AvaloniaFact]
    public void Panel_PendingEditIsDroppedWhenTheSelectionChanges()
    {
        using Harness harness = LightHarness(Lamp(40, 40), Lamp(100, 40));
        MapDocumentViewModel vm = harness.ViewModel;
        vm.SelectedLight = 0;
        vm.EditCurrentLight(vm.CurrentLight with { Radius = 60 }, commit: false);

        vm.SelectedLight = 1;

        Assert.Null(vm.PendingLight);
        Assert.Equal(LightPresets.Lamp.Radius, vm.Session.Document.Lights[0].Radius);
    }

    [AvaloniaFact]
    public void Panel_PresetKeepsPositionGroupAndStartsOff()
    {
        var light = Lamp(40, 40) with { Group = "house3", Flags = MapLightFlags.NightOnly | MapLightFlags.StartsOff };
        using Harness harness = LightHarness(light);
        harness.ViewModel.SelectedLight = 0;

        harness.ViewModel.ApplyLightPreset(LightPresets.ColdBlue);

        MapLight edited = harness.ViewModel.Session.Document.Lights[0];
        Assert.Equal((40, 40, "house3"), (edited.X, edited.Y, edited.Group));
        Assert.Equal(MapLightFlags.StartsOff, edited.Flags);
        Assert.Equal(LightPresets.ColdBlue.Color, edited.Color);
    }

    [AvaloniaFact]
    public void Panel_GroupNamesAreValidatedAndListed()
    {
        using Harness harness = LightHarness(Lamp(40, 40) with { Group = "house2" }, Lamp(100, 40));
        MapDocumentViewModel vm = harness.ViewModel;
        vm.SelectedLight = 1;

        Assert.False(vm.TrySetLightGroup("House 3"));
        Assert.Null(vm.Session.Document.Lights[1].Group);

        Assert.True(vm.TrySetLightGroup(" house3 "));
        Assert.Equal("house3", vm.Session.Document.Lights[1].Group);
        Assert.Equal(new[] { "house2", "house3" }, vm.LightGroups);

        Assert.True(vm.TrySetLightGroup(""));
        Assert.Null(vm.Session.Document.Lights[1].Group);
    }

    private static MapDocumentViewModel TileTool(Harness harness)
    {
        harness.ViewModel.ActiveTool = MapEditTool.MultiSelect;
        return harness.ViewModel;
    }

    [AvaloniaFact]
    public void CopyPaste_CarriesLightsOnlyWhenTheLightsRowIsSelected()
    {
        using Harness harness = LightHarness(Lamp(40, 40) with { Group = "house1" });
        MapDocumentViewModel vm = TileTool(harness);
        vm.SelectionRectangle = new MapTileRectangle(1, 1, 1, 1);

        vm.LightsSelected = false;
        vm.CopySelection();
        vm.BeginPasteMode();
        vm.ApplyPasteAt(2, 2);
        Assert.Single(vm.Session.Document.Lights);

        vm.LightsSelected = true;
        vm.SelectionRectangle = new MapTileRectangle(1, 1, 1, 1);
        vm.CopySelection();
        vm.BeginPasteMode();
        vm.ApplyPasteAt(2, 2);

        Assert.Equal(2, vm.Session.Document.Lights.Count);
        Assert.Equal(Lamp(72, 72) with { Group = "house1" }, vm.Session.Document.Lights[1]);
        Assert.True(vm.Undo());
        Assert.Single(vm.Session.Document.Lights);
    }

    [AvaloniaFact]
    public void Paste_DropsLightsThatLandOutsideTheMap()
    {
        using Harness harness = LightHarness(Lamp(40, 40), Lamp(70, 40));
        MapDocumentViewModel vm = TileTool(harness);
        vm.LightsSelected = true;
        vm.SelectionRectangle = new MapTileRectangle(1, 1, 2, 1);
        vm.CopySelection();

        vm.BeginPasteMode();
        vm.ApplyPasteAt(3, 0);

        Assert.Equal(3, vm.Session.Document.Lights.Count);
        Assert.Equal((104, 8), (vm.Session.Document.Lights[2].X, vm.Session.Document.Lights[2].Y));
    }

    [AvaloniaFact]
    public void Paste_ReplacesLightsAlreadyInTheDestination()
    {
        using Harness harness = LightHarness(Lamp(40, 40), Lamp(80, 80) with { Group = "old" });
        MapDocumentViewModel vm = TileTool(harness);
        vm.LightsSelected = true;
        vm.SelectionRectangle = new MapTileRectangle(1, 1, 1, 1);
        vm.CopySelection();

        vm.BeginPasteMode();
        vm.ApplyPasteAt(2, 2);

        Assert.DoesNotContain(vm.Session.Document.Lights, light => light.Group == "old");
        Assert.Contains(vm.Session.Document.Lights, light => (light.X, light.Y) == (72, 72));
    }

    [AvaloniaFact]
    public void Delete_RemovesLightsInTheSelectionAsOneUndoStep()
    {
        using Harness harness = LightHarness(Lamp(40, 40), Lamp(100, 100));
        MapDocumentViewModel vm = TileTool(harness);
        vm.LightsSelected = true;
        vm.SelectionRectangle = new MapTileRectangle(0, 0, 2, 2);

        vm.DeleteSelection();

        Assert.Equal(new[] { Lamp(100, 100) }, vm.Session.Document.Lights);
        Assert.True(vm.Undo());
        Assert.Equal(2, vm.Session.Document.Lights.Count);
    }

    [AvaloniaFact]
    public void Delete_LeavesLightsWhenTheLightsRowIsNotSelected()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        MapDocumentViewModel vm = TileTool(harness);
        vm.LightsSelected = false;
        vm.SelectionRectangle = new MapTileRectangle(0, 0, 2, 2);

        vm.DeleteSelection();

        Assert.Single(vm.Session.Document.Lights);
    }

    [AvaloniaFact]
    public void SingleLight_CopyAndPasteAtTheClickedPoint()
    {
        using Harness harness = LightHarness(Lamp(40, 40) with { Group = "camp" });
        MapDocumentViewModel vm = harness.ViewModel;
        vm.SelectedLight = 0;

        vm.CopySelection();
        vm.PasteSelection();
        Assert.Equal(EditorClipboardKind.Light, vm.PasteKind);
        Click(harness, new Point(99, 60));

        Assert.Equal(2, vm.Session.Document.Lights.Count);
        Assert.Equal(Lamp(96, 64) with { Group = "camp" }, vm.Session.Document.Lights[1]);
        Assert.Equal(1, vm.SelectedLight);
        Assert.False(vm.PasteMode);
    }

    [AvaloniaFact]
    public void SingleLight_CutRemovesIt()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        MapDocumentViewModel vm = harness.ViewModel;
        vm.SelectedLight = 0;

        vm.CutSelection();

        Assert.Empty(vm.Session.Document.Lights);
        vm.PasteSelection();
        Click(harness, new Point(40, 40));
        Assert.Single(vm.Session.Document.Lights);
    }

    [AvaloniaFact]
    public void NightPreview_DrawsOneMultipliedLightMapOnlyWhileOn()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        RecordingMapDrawTarget target = new();

        harness.Canvas.RenderMap(target);
        Assert.Empty(target.Multiplied);

        harness.ViewModel.NightPreview = true;
        harness.Canvas.RenderMap(target);
        RecordingMapDrawTarget.MultipliedDraw draw = Assert.Single(target.Multiplied);
        Assert.Equal(new Rect(0, 0, CanvasWidth, CanvasHeight), draw.Destination);
        Assert.Equal(new PixelSize(75, 50), draw.Image.PixelSize);

        harness.ViewModel.NightPreview = false;
        target = new RecordingMapDrawTarget();
        harness.Canvas.RenderMap(target);
        Assert.Empty(target.Multiplied);
    }

    [AvaloniaFact]
    public void NightPreview_FlickerTimerRunsOnlyForFlickeringLights()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        harness.ViewModel.NightPreview = true;

        harness.Canvas.RenderMap(new RecordingMapDrawTarget());
        Assert.False(harness.Canvas.IsFlickerTimerRunning);

        harness.ViewModel.SelectedLight = 0;
        harness.ViewModel.ApplyLightPreset(LightPresets.Torch);
        harness.Canvas.RenderMap(new RecordingMapDrawTarget());
        Assert.True(harness.Canvas.IsFlickerTimerRunning);

        harness.ViewModel.NightPreview = false;
        harness.Canvas.RenderMap(new RecordingMapDrawTarget());
        Assert.False(harness.Canvas.IsFlickerTimerRunning);
    }

    [AvaloniaFact]
    public void PreviewDarkness_IsClamped()
    {
        using Harness harness = LightHarness();

        harness.ViewModel.PreviewDarkness = 2;

        Assert.Equal(MapDocumentViewModel.MaxPreviewDarkness, harness.ViewModel.PreviewDarkness);
    }

    [AvaloniaFact]
    public void PreviewDarkness_ChangesTheRenderedLightMap()
    {
        using Harness harness = LightHarness(Lamp(40, 40));
        harness.ViewModel.NightPreview = true;

        harness.ViewModel.PreviewDarkness = 0.2;
        uint light = FirstPixel(harness);
        harness.ViewModel.PreviewDarkness = 0.8;
        uint dark = FirstPixel(harness);

        Assert.NotEqual(light, dark);
    }

    private static uint FirstPixel(Harness harness)
    {
        var target = new RecordingMapDrawTarget();
        harness.Canvas.RenderMap(target);
        var bitmap = (Avalonia.Media.Imaging.WriteableBitmap)Assert.Single(target.Multiplied).Image;
        using var buffer = bitmap.Lock();
        return (uint)System.Runtime.InteropServices.Marshal.ReadInt32(buffer.Address + buffer.RowBytes * (buffer.Size.Height - 1));
    }
}
