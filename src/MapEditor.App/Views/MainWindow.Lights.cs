using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using MapEditor.App.ViewModels;
using MapEditor.Core;

namespace MapEditor.App;

internal partial class MainWindow
{
    private const string CustomPresetName = "Custom";
    private static readonly uint[] QuickLightColors =
    {
        0xFFCF80FFu, 0xFF9A40FFu, 0xFF8A30FFu, 0xFFD890FFu, 0x8FC8FFFFu, 0xFFFFFFFFu, 0xFF5040FFu, 0x80FF80FFu, 0xC080FFFFu
    };

    private bool _syncingLight;
    private bool _lightSliderDragging;

    private void InitializeLightPanel()
    {
        LightPresetCombo.ItemsSource = LightPresets.All.Select(preset => preset.Name).Append(CustomPresetName).ToArray();
        foreach (Slider slider in new[] { LightRadiusSlider, LightIntensitySlider, LightFlickerSlider })
        {
            slider.ValueChanged += OnLightSliderChanged;
            slider.AddHandler(Thumb.DragStartedEvent, (_, _) => _lightSliderDragging = true, RoutingStrategies.Bubble, handledEventsToo: true);
            slider.AddHandler(Thumb.DragCompletedEvent, (_, _) => EndLightSliderDrag(), RoutingStrategies.Bubble, handledEventsToo: true);
        }

        foreach (TextBox box in new[] { LightRadiusText, LightIntensityText, LightColorText })
        {
            box.LostFocus += (_, _) => CommitLightText(box);
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    CommitLightText(box);
                    e.Handled = true;
                }
            };
        }

        LightPreviewDarknessSlider.ValueChanged += (_, _) =>
        {
            if (!_syncingLight)
            {
                Document.PreviewDarkness = LightPreviewDarknessSlider.Value;
                Document.NightPreview = true;
            }
        };
        LightGroupBox.LostFocus += (_, _) => CommitLightGroup();
        LightGroupBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitLightGroup();
                e.Handled = true;
            }
        };

        foreach (uint color in QuickLightColors)
        {
            var button = new Button
            {
                Width = 18,
                Height = 18,
                Margin = new Thickness(0, 0, 4, 4),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(ToColor(color)),
                Tag = color,
            };
            ToolTip.SetTip(button, FormatColor(color));
            button.Click += (_, _) => Document.EditCurrentLight(Document.CurrentLight with { Color = color }, commit: true);
            LightQuickColors.Children.Add(button);
        }
    }

    private void SyncLightProperties()
    {
        _syncingLight = true;
        try
        {
            MapLight light = Document.CurrentLight;
            LightModeText.Text = Document.SelectedLight is { } index
                ? $"Light {index + 1} of {Document.Session.Document.Lights.Count} at ({light.X}, {light.Y}) · Esc to deselect"
                : "Placing new lights";
            LightPresetCombo.SelectedItem = Document.CurrentPreset?.Name ?? CustomPresetName;
            LightRadiusSlider.Value = light.Radius;
            LightRadiusText.Text = light.Radius.ToString(CultureInfo.InvariantCulture);
            LightIntensitySlider.Value = Math.Round(light.Intensity / 2.55);
            LightIntensityText.Text = Math.Round(light.Intensity / 2.55).ToString(CultureInfo.InvariantCulture);
            LightFlickerSlider.Value = Math.Round(light.Flicker / 2.55);
            LightColorText.Text = FormatColor(light.Color);
            LightColorSwatch.Background = new SolidColorBrush(ToColor(light.Color));
            LightGroupBox.ItemsSource = Document.LightGroups;
            LightGroupBox.Text = light.Group ?? "";
            LightNightOnlyCheck.IsChecked = (light.Flags & MapLightFlags.NightOnly) != 0;
            LightStartsOffCheck.IsChecked = (light.Flags & MapLightFlags.StartsOff) != 0;
            LightCastsShadowsCheck.IsChecked = (light.Flags & MapLightFlags.NoShadows) == 0;
            LightPreviewDarknessSlider.Value = Document.PreviewDarkness;
            foreach (Control field in new Control[] { LightRadiusText, LightIntensityText, LightColorText, LightGroupBox })
            {
                SetFieldError(field, false);
            }
        }
        finally
        {
            _syncingLight = false;
        }
    }

    private void OnLightPresetChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingLight || LightPresetCombo.SelectedItem is not string name)
        {
            return;
        }

        if (LightPresets.All.FirstOrDefault(preset => preset.Name == name) is { } chosen)
        {
            Document.ApplyLightPreset(chosen);
        }
    }

    private void OnLightSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_syncingLight)
        {
            return;
        }

        Document.EditCurrentLight(LightFromSliders(), commit: !_lightSliderDragging);
    }

    private void EndLightSliderDrag()
    {
        if (!_lightSliderDragging)
        {
            return;
        }

        _lightSliderDragging = false;
        Document.EditCurrentLight(LightFromSliders(), commit: true);
    }

    private MapLight LightFromSliders() => Document.CurrentLight with
    {
        Radius = (ushort)Math.Round(LightRadiusSlider.Value),
        Intensity = (byte)Math.Round(LightIntensitySlider.Value * 2.55),
        Flicker = (byte)Math.Round(LightFlickerSlider.Value * 2.55),
    };

    private void CommitLightText(TextBox box)
    {
        if (_syncingLight)
        {
            return;
        }

        MapLight light = Document.CurrentLight;
        string text = box.Text?.Trim() ?? "";
        MapLight? edited = null;
        if (box == LightRadiusText && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int radius) &&
            radius >= LightPresets.MinRadius && radius <= LightPresets.MaxRadius)
        {
            edited = light with { Radius = (ushort)radius };
        }
        else if (box == LightIntensityText && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double percent) &&
            percent >= 0 && percent <= 100)
        {
            edited = light with { Intensity = (byte)Math.Round(percent * 2.55) };
        }
        else if (box == LightColorText && TryParseColor(text, out uint color))
        {
            edited = light with { Color = color };
        }

        if (edited is null)
        {
            SetFieldError(box, true);
            return;
        }

        Document.EditCurrentLight(edited, commit: true);
    }

    private void CommitLightGroup()
    {
        if (_syncingLight || (LightGroupBox.Text ?? "") == (Document.CurrentLight.Group ?? ""))
        {
            return;
        }

        SetFieldError(LightGroupBox, !Document.TrySetLightGroup(LightGroupBox.Text));
    }

    private void OnLightFlagClicked(object? sender, RoutedEventArgs e)
    {
        if (_syncingLight)
        {
            return;
        }

        MapLightFlags flags = MapLightFlags.None;
        if (LightNightOnlyCheck.IsChecked == true)
        {
            flags |= MapLightFlags.NightOnly;
        }

        if (LightStartsOffCheck.IsChecked == true)
        {
            flags |= MapLightFlags.StartsOff;
        }

        if (LightCastsShadowsCheck.IsChecked != true)
        {
            flags |= MapLightFlags.NoShadows;
        }

        Document.EditCurrentLight(Document.CurrentLight with { Flags = flags }, commit: true);
    }

    private static void SetFieldError(Control field, bool error)
    {
        if (field is TemplatedControl templated)
        {
            templated.BorderBrush = error ? FieldErrorBrush : null;
        }
    }

    internal static bool TryParseColor(string text, out uint color)
    {
        color = 0;
        string hex = text.StartsWith('#') ? text[1..] : text;
        if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
        {
            return false;
        }

        color = rgb << 8 | 0xFF;
        return true;
    }

    private static string FormatColor(uint color) => "#" + (color >> 8).ToString("x6", CultureInfo.InvariantCulture);

    private static Color ToColor(uint color) => Color.FromRgb((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8));
}
