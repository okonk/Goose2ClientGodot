using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Goose2Client.Map;

// CanvasItem.DrawPolygon and antialiased DrawPolyline/DrawArc create GPU buffers per call. Since Godot 4.8
// (RenderingDevice::_get_buffer_alloc_type) integrated GPUs map each new buffer, so per-frame calls must share one.
public sealed class TriangleBatch
{
    private const int CircleSegments = 64;
    private const float Feather = 1.25f;
    private const float MiterLimit = 3f;

    private readonly List<Vector2> _points = new();
    private readonly List<Color> _colors = new();
    private readonly List<int> _indices = new();

    public ReadOnlySpan<Vector2> Points => CollectionsMarshal.AsSpan(_points);
    public ReadOnlySpan<Color> Colors => CollectionsMarshal.AsSpan(_colors);
    public ReadOnlySpan<int> Indices => CollectionsMarshal.AsSpan(_indices);

    public void Quad(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color c0, Color c1, Color c2, Color c3)
    {
        int first = _points.Count;
        Add(p0, c0);
        Add(p1, c1);
        Add(p2, c2);
        Add(p3, c3);
        Triangle(first, first + 1, first + 2);
        Triangle(first, first + 2, first + 3);
    }

    public void Line(Vector2 from, Vector2 to, Color color, float width)
    {
        var side = (from - to).Orthogonal().Normalized() * (width / 2f);
        Quad(from + side, from - side, to - side, to + side, color, color, color, color);
    }

    public void Circle(Vector2 centre, float radius, Color color)
    {
        int hub = _points.Count;
        Add(centre, color);
        for (int i = 0; i < CircleSegments; i++)
        {
            Add(centre + Vector2.FromAngle(i * Mathf.Tau / CircleSegments) * radius, color);
            Triangle(hub, hub + 1 + i, hub + 1 + (i + 1) % CircleSegments);
        }
    }

    public void SmoothLine(Vector2 from, Vector2 to, Color color, float width) =>
        SmoothPolyline([from, to], color, width);

    public void SmoothArc(Vector2 centre, float radius, float start, float end, int pointCount, Color color, float width)
    {
        Span<Vector2> path = stackalloc Vector2[pointCount];
        for (int i = 0; i < pointCount; i++)
            path[i] = centre + Vector2.FromAngle(Mathf.Lerp(start, end, i / (pointCount - 1f))) * radius;
        SmoothPolyline(path, color, width);
    }

    // Same geometry as Godot's antialiased polyline, which also halves widths up to 2.5 to make room for the feather.
    public void SmoothPolyline(ReadOnlySpan<Vector2> path, Color color, float width)
    {
        float core = width <= Feather * 2f ? width * 0.5f : width - Feather * 0.5f;
        float feather = Feather * Mathf.Min(core, 1f);
        bool loop = path[0].IsEqualApprox(path[^1]);
        var clear = color with { A = 0f };

        for (int i = 0; i < path.Length; i++)
        {
            var next = i < path.Length - 1 ? Direction(path, i) : loop ? Direction(path, 0) : Direction(path, i - 1);
            var previous = i > 0 ? Direction(path, i - 1) : loop ? Direction(path, path.Length - 2) : next;
            var side = Miter(previous, next);

            if (i == 0 && !loop)
                Section(path[i] - next * feather, side, core, feather, clear, clear, joined: false);
            Section(path[i], side, core, feather, color, clear, joined: i > 0 || !loop);
            if (i == path.Length - 1 && !loop)
                Section(path[i] + previous * feather, side, core, feather, clear, clear, joined: true);
        }
    }

    private static Vector2 Direction(ReadOnlySpan<Vector2> path, int segment) =>
        (path[segment + 1] - path[segment]).Normalized();

    private static Vector2 Miter(Vector2 previous, Vector2 next)
    {
        var side = next.Orthogonal();
        var bisector = (previous.Orthogonal() + side).Normalized();
        float cos = bisector.Dot(side);
        return cos < 1f / MiterLimit ? side : bisector / cos;
    }

    private void Section(Vector2 at, Vector2 side, float core, float feather, Color inner, Color outer, bool joined)
    {
        int first = _points.Count;
        var edge = side * (core * 0.5f);
        var border = side * feather;
        Add(at + edge + border, outer);
        Add(at + edge, inner);
        Add(at - edge, inner);
        Add(at - edge - border, outer);
        if (!joined) return;
        for (int i = 0; i < 3; i++)
        {
            Triangle(first - 4 + i, first - 3 + i, first + i);
            Triangle(first - 3 + i, first + 1 + i, first + i);
        }
    }

    public void Flush(CanvasItem target)
    {
        if (_indices.Count > 0)
            RenderingServer.CanvasItemAddTriangleArray(target.GetCanvasItem(), Indices, Points, Colors,
                ReadOnlySpan<Vector2>.Empty, ReadOnlySpan<int>.Empty, ReadOnlySpan<float>.Empty, default, -1);
        Clear();
    }

    public void Clear()
    {
        _points.Clear();
        _colors.Clear();
        _indices.Clear();
    }

    private void Add(Vector2 point, Color color)
    {
        _points.Add(point);
        _colors.Add(color);
    }

    private void Triangle(int a, int b, int c)
    {
        _indices.Add(a);
        _indices.Add(b);
        _indices.Add(c);
    }
}
