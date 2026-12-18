using System;
using System.Collections.Generic;
using System.Linq;
using MapEditor.Core;

namespace MapEditor.App.ViewModels;

internal sealed partial class MapDocumentViewModel
{
    private bool _showLights = true;
    private bool _lightsSelected;
    private int? _selectedLight;
    private MapLight? _pendingLight;
    private bool _nightPreview;
    private double _previewDarkness = DefaultPreviewDarkness;

    public const double DefaultPreviewDarkness = 0.7;
    public const double MaxPreviewDarkness = 0.8;
    public const uint PreviewTint = 0x090909FFu;

    public bool NightPreview
    {
        get => _nightPreview;
        set
        {
            if (SetField(ref _nightPreview, value))
            {
                Refresh(EditorRefresh.Canvas);
            }
        }
    }

    public double PreviewDarkness
    {
        get => _previewDarkness;
        set
        {
            if (SetField(ref _previewDarkness, Math.Clamp(value, 0, MaxPreviewDarkness)))
            {
                Refresh(EditorRefresh.Canvas);
            }
        }
    }
    private MapLight _newLight = LightPresets.Lamp.Apply(new MapLight(0, 0, 0, 0, 0, 0, MapLightFlags.None, null));

    public bool ShowLights
    {
        get => _showLights;
        set
        {
            if (SetField(ref _showLights, value))
            {
                Refresh(EditorRefresh.Canvas);
            }
        }
    }

    public bool LightsSelected
    {
        get => _lightsSelected;
        set => SetField(ref _lightsSelected, value);
    }

    public int? SelectedLight
    {
        get => _selectedLight;
        set
        {
            if (value is { } index && (index < 0 || index >= Session.Document.Lights.Count))
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            if (SetField(ref _selectedLight, value))
            {
                _pendingLight = null;
                OnPropertyChanged(nameof(PendingLight));
                OnPropertyChanged(nameof(SelectedLightValue));
                OnPropertyChanged(nameof(CurrentLight));
                Refresh(EditorRefresh.Canvas);
            }
        }
    }

    public MapLight? SelectedLightValue
        => _selectedLight is { } index && index < Session.Document.Lights.Count ? Session.Document.Lights[index] : null;

    public MapLight NewLight
    {
        get => _newLight;
        set
        {
            if (SetField(ref _newLight, value with { X = 0, Y = 0 }))
            {
                OnPropertyChanged(nameof(CurrentLight));
            }
        }
    }

    public MapLight? PendingLight
    {
        get => _pendingLight;
        private set
        {
            if (SetField(ref _pendingLight, value))
            {
                OnPropertyChanged(nameof(CurrentLight));
                Refresh(EditorRefresh.Canvas);
            }
        }
    }

    public MapLight CurrentLight => _pendingLight ?? SelectedLightValue ?? _newLight;

    public LightPreset? CurrentPreset => LightPresets.Find(CurrentLight);

    public IReadOnlyList<string> LightGroups
        => Session.Document.Lights.Select(light => light.Group).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToArray();

    public void EditCurrentLight(MapLight edited, bool commit)
    {
        if (_selectedLight is { } index)
        {
            if (commit)
            {
                _pendingLight = null;
                UpdateLight(index, edited with { X = SelectedLightValue!.X, Y = SelectedLightValue.Y });
                OnPropertyChanged(nameof(PendingLight));
                OnPropertyChanged(nameof(CurrentLight));
            }
            else
            {
                PendingLight = edited;
            }

            return;
        }

        NewLight = edited;
    }

    public void ApplyLightPreset(LightPreset preset) => EditCurrentLight(preset.Apply(CurrentLight), commit: true);

    public bool TrySetLightGroup(string? text)
    {
        string trimmed = text?.Trim() ?? "";
        if (trimmed.Length > 0 && !MapLight.IsValidGroupName(trimmed))
        {
            return false;
        }

        EditCurrentLight(CurrentLight with { Group = trimmed.Length == 0 ? null : trimmed }, commit: true);
        return true;
    }

    public int AddLightAt(int x, int y)
    {
        int index = Session.AddLight(_newLight with { X = x, Y = y });
        AfterLightEdit(index);
        return index;
    }

    public bool UpdateLight(int index, MapLight light)
    {
        bool changed = Session.UpdateLight(index, light);
        AfterLightEdit(index);
        return changed;
    }

    public bool MoveLight(int index, int x, int y)
        => UpdateLight(index, Session.Document.Lights[index] with { X = x, Y = y });

    public bool ResizeLight(int index, int radius)
        => UpdateLight(index, Session.Document.Lights[index] with
        {
            Radius = (ushort)Math.Clamp(radius, LightPresets.MinRadius, LightPresets.MaxRadius)
        });

    public bool RemoveSelectedLight()
    {
        if (_selectedLight is not { } index)
        {
            return false;
        }

        Session.RemoveLight(index);
        AfterLightEdit(null);
        return true;
    }

    public bool DuplicateSelectedLight()
    {
        if (SelectedLightValue is not { } light)
        {
            return false;
        }

        MapLight copy = light with
        {
            X = ClampPixel(light.X + LightPresets.DuplicateOffset, Session.Document.Width),
            Y = ClampPixel(light.Y + LightPresets.DuplicateOffset, Session.Document.Height)
        };
        int index = Session.AddLight(copy);
        AfterLightEdit(index);
        return true;
    }

    public bool NudgeSelectedLight(int dx, int dy)
    {
        if (_selectedLight is not { } index || SelectedLightValue is not { } light)
        {
            return false;
        }

        return MoveLight(index,
            ClampPixel(light.X + dx, Session.Document.Width),
            ClampPixel(light.Y + dy, Session.Document.Height));
    }

    public void ClearLightSelection() => SelectedLight = null;

    private static int ClampPixel(int value, int tiles) => Math.Clamp(value, 0, tiles * MapDocument.TilePixels - 1);

    private void AfterLightEdit(int? select)
    {
        _selectedLight = null;
        SelectedLight = select;
        OnPropertyChanged(nameof(SelectedLightValue));
        OnPropertyChanged(nameof(CurrentLight));
        Refresh(EditorRefresh.Canvas | EditorRefresh.Commands | EditorRefresh.Title);
    }

    private void ReconcileLightSelection()
    {
        if (_selectedLight is { } index && index >= Session.Document.Lights.Count)
        {
            SelectedLight = null;
        }
        else
        {
            OnPropertyChanged(nameof(SelectedLightValue));
            OnPropertyChanged(nameof(CurrentLight));
        }
    }

    private void OnActiveToolChanging(MapEditTool tool)
    {
        if (tool == MapEditTool.Light)
        {
            LightsSelected = true;
        }
        else if (_selectedLight is not null)
        {
            SelectedLight = null;
        }
    }
}
