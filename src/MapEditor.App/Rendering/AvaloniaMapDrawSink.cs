using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MapEditor.Rendering;

namespace MapEditor.App.Rendering;

internal sealed class AvaloniaMapDrawSink : IMapDrawSink
{
    private const double StrokeWidth = 1.0;

    internal static readonly Color SpawnMarkerFill = Color.FromArgb(0x80, 0xFF, 0xA0, 0x40);
    internal static readonly Color SpawnMarkerStroke = Color.FromArgb(0xFF, 0xFF, 0xA0, 0x40);
    internal static readonly Color WarpMarkerFill = Color.FromArgb(0x80, 0x40, 0xC0, 0xFF);
    internal static readonly Color WarpMarkerStroke = Color.FromArgb(0xFF, 0x40, 0xC0, 0xFF);
    internal static readonly Color SelectedMarkerStroke = Colors.White;
    internal static readonly Color NameFill = Colors.White;
    internal static readonly Color NameStroke = Colors.Black;

    internal static readonly Color LightMarkerOutline = Color.FromArgb(0xFF, 0x20, 0x20, 0x20);
    internal const double LightMarkerRadius = 5;

    private static readonly Pen LightMarkerPen = new(new SolidColorBrush(LightMarkerOutline), 1.5);
    private static readonly Pen SelectedLightMarkerPen = new(new SolidColorBrush(SelectedMarkerStroke), 2);

    private readonly IMapDrawTarget _target;
    private readonly AvaloniaTintedSpriteCache _tintCache;
    private readonly LightMapSurface? _lightMap;

    public AvaloniaMapDrawSink(IMapDrawTarget target, AvaloniaTintedSpriteCache tintCache, LightMapSurface? lightMap = null)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _tintCache = tintCache ?? throw new ArgumentNullException(nameof(tintCache));
        _lightMap = lightMap;
    }

    public void DrawSprite(in SpriteDrawOperation operation)
    {
        if (operation.Image is not AvaloniaSpriteSheetImage image)
        {
            throw new ArgumentException("Sprite image must be an AvaloniaSpriteSheetImage.", nameof(operation));
        }

        _target.DrawImage(
            image.Bitmap,
            new Rect(operation.SourceRect.X, operation.SourceRect.Y, operation.SourceRect.Width, operation.SourceRect.Height),
            new Rect(operation.DestinationRect.X, operation.DestinationRect.Y, operation.DestinationRect.Width, operation.DestinationRect.Height));
    }

    public void DrawPlaceholder(in PlaceholderDrawOperation operation)
    {
        Rect rect = ToRect(operation.DestinationRect);
        Pen stroke = ToPen(operation.StrokeColor);
        _target.DrawRectangle(ToBrush(operation.FillColor), stroke, rect);
        _target.DrawLine(stroke, new Point(rect.Left, rect.Top), new Point(rect.Right, rect.Bottom));
        _target.DrawLine(stroke, new Point(rect.Right, rect.Top), new Point(rect.Left, rect.Bottom));
    }

    public void DrawCellOverlay(in CellOverlayDrawOperation operation)
    {
        _target.DrawRectangle(ToBrush(operation.FillColor), ToPen(operation.StrokeColor), ToRect(operation.DestinationRect));
    }

    public void DrawGridLine(in GridLineDrawOperation operation)
    {
        _target.DrawLine(
            ToPen(operation.Color),
            new Point(operation.Start.X, operation.Start.Y),
            new Point(operation.End.X, operation.End.Y));
    }

    public void DrawGameDataMarker(in GameDataMarkerDrawOperation operation)
    {
        Color fill = operation.Kind == GameDataMarkerKind.Spawn ? SpawnMarkerFill : WarpMarkerFill;
        Color stroke = operation.Selected
            ? SelectedMarkerStroke
            : operation.Kind == GameDataMarkerKind.Spawn ? SpawnMarkerStroke : WarpMarkerStroke;
        Rect rect = ToRect(operation.DestinationRect);
        _target.DrawRectangle(new SolidColorBrush(fill), new Pen(new SolidColorBrush(stroke), StrokeWidth), rect);
        if (operation.Name is { } name)
        {
            _target.DrawText(name, rect.Center, rect.Height * 0.35, new SolidColorBrush(NameFill), new SolidColorBrush(NameStroke));
        }
    }

    public void DrawNpcImage(in NpcImageDrawOperation operation)
    {
        if (operation.Image is not AvaloniaSpriteSheetImage image)
        {
            throw new ArgumentException("Sprite image must be an AvaloniaSpriteSheetImage.", nameof(operation));
        }

        Bitmap bitmap = image.Bitmap;
        SpriteSourceRect sourceRect = operation.SourceRect;
        if (operation.Tint.A > 0)
        {
            _tintCache.TryGet(image, operation.SourceRect, operation.Tint, out AvaloniaTintedSpriteCache.TintedFrame frame);
            bitmap = frame.Bitmap;
            sourceRect = frame.SourceRect;
        }

        _target.DrawImage(
            bitmap,
            new Rect(sourceRect.X, sourceRect.Y, sourceRect.Width, sourceRect.Height),
            new Rect(operation.DestinationRect.X, operation.DestinationRect.Y, operation.DestinationRect.Width, operation.DestinationRect.Height));
    }

    public void DrawNpcPartPlaceholder(in NpcPartPlaceholderDrawOperation operation)
    {
        Rect rect = ToRect(operation.DestinationRect);
        Pen stroke = ToPen(operation.StrokeColor);
        _target.DrawRectangle(ToBrush(operation.FillColor), stroke, rect);
        _target.DrawLine(stroke, new Point(rect.Left, rect.Top), new Point(rect.Right, rect.Bottom));
        _target.DrawLine(stroke, new Point(rect.Right, rect.Top), new Point(rect.Left, rect.Bottom));
    }

    public void DrawNpcSpawnAnchor(in NpcSpawnAnchorDrawOperation operation)
    {
        _target.DrawRectangle(ToBrush(operation.FillColor), ToPen(operation.StrokeColor), ToRect(operation.DestinationRect));
    }

    public void DrawNpcName(in NpcNameDrawOperation operation)
        => _target.DrawText(operation.Name, new Point(operation.Center.X, operation.Center.Y), operation.FontSize, new SolidColorBrush(NameFill), new SolidColorBrush(NameStroke));

    public void DrawLightMarker(in LightMarkerDrawOperation operation)
    {
        Point center = new(operation.Center.X, operation.Center.Y);
        Color color = Color.FromArgb(0xFF, operation.Color.R, operation.Color.G, operation.Color.B);
        if (operation.RingRadius is { } ring)
        {
            Pen ringPen = new(new SolidColorBrush(Color.FromArgb(0xC0, color.R, color.G, color.B)), 1, new DashStyle(new double[] { 4, 3 }, 0));
            _target.DrawEllipse(null, ringPen, center, ring);
        }

        _target.DrawEllipse(new SolidColorBrush(color), operation.Selected ? SelectedLightMarkerPen : LightMarkerPen, center, LightMarkerRadius);
    }

    public void DrawLightMap(in LightMapDrawOperation operation)
    {
        LightMapSurface surface = _lightMap ?? new LightMapSurface();
        _target.DrawMultiplied(surface.Update(operation.Width, operation.Height, operation.Pixels), ToRect(operation.Destination));
    }

    private static Rect ToRect(RenderRect rect)
        => new(rect.X, rect.Y, rect.Width, rect.Height);

    private static Brush ToBrush(RenderColor color)
        => new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));

    private static Pen ToPen(RenderColor color)
        => new(ToBrush(color), StrokeWidth);
}
