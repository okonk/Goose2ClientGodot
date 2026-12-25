using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Goose2Client.Map;

// CanvasItem.DrawPolygon creates GPU buffers per call, which is too slow for shapes redrawn every frame.
public sealed class TriangleBatch
{
    private const int CircleSegments = 64;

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
