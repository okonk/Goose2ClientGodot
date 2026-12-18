using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace MapEditor.App.Rendering;

internal interface IMapDrawTarget
{
    void DrawImage(Bitmap bitmap, Rect sourceRect, Rect destinationRect);

    void DrawLine(Pen pen, Point start, Point end);

    void DrawRectangle(Brush fill, Pen? stroke, Rect rect);

    void DrawPolygon(Brush fill, Pen? stroke, IReadOnlyList<Point> points);

    void DrawText(string text, Point center, double fontSize, Brush fill, Brush? stroke);

    void DrawEllipse(Brush? fill, Pen? stroke, Point center, double radius);

    void DrawMultiplied(Bitmap bitmap, Rect destinationRect);

    IDisposable PushClip(Rect rect);
}
