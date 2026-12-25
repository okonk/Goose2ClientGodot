using System.Linq;
using Godot;
using Xunit;
using Goose2Client.Map;

namespace Goose2Client.Tests;

public class TriangleBatchTests
{
    private static readonly Color Red = new(1f, 0f, 0f);
    private static readonly Color Blue = new(0f, 0f, 1f);

    [Fact]
    public void LaterShapesIndexTheirOwnVertices()
    {
        var batch = new TriangleBatch();
        batch.Quad(new(0, 0), new(1, 0), new(1, 1), new(0, 1), Red, Red, Red, Red);
        batch.Quad(new(5, 5), new(6, 5), new(6, 6), new(5, 6), Blue, Blue, Blue, Blue);

        Assert.Equal(new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }, batch.Indices.ToArray());
        Assert.Equal(new Vector2(5, 5), batch.Points[4]);
        Assert.Equal(Red, batch.Colors[3]);
        Assert.Equal(Blue, batch.Colors[4]);
    }

    [Fact]
    public void LineIsCentredOnItsPath()
    {
        var batch = new TriangleBatch();
        batch.Line(new(0, 0), new(10, 0), Red, 2f);

        Assert.All(batch.Points.ToArray(), p => Assert.Equal(1f, Mathf.Abs(p.Y), 4));
        Assert.Equal(new[] { 0f, 0f, 10f, 10f }, batch.Points.ToArray().Select(p => p.X));
    }

    [Fact]
    public void CircleClosesOnItsFirstRimPoint()
    {
        var batch = new TriangleBatch();
        batch.Circle(new(3, 4), 5f, Red);

        var indices = batch.Indices.ToArray();
        Assert.Equal(1, indices[^1]);
        Assert.Equal(batch.Points.Length, batch.Colors.Length);
        Assert.All(batch.Points.ToArray().Skip(1), p => Assert.Equal(5f, p.DistanceTo(new(3, 4)), 3));
    }

    [Fact]
    public void ClearEmptiesTheBatch()
    {
        var batch = new TriangleBatch();
        batch.Line(new(0, 0), new(10, 0), Red, 2f);
        batch.Clear();

        Assert.True(batch.Points.IsEmpty && batch.Colors.IsEmpty && batch.Indices.IsEmpty);
    }

    [Fact]
    public void SmoothLineFadesOutOnAllSides()
    {
        var batch = new TriangleBatch();
        batch.SmoothLine(new(0, 0), new(10, 0), Red, 2f);

        var solid = batch.Points.ToArray().Where((_, i) => batch.Colors[i].A > 0f).ToArray();
        var points = batch.Points.ToArray();
        Assert.Equal(4, solid.Length);
        Assert.All(solid, p => Assert.Equal(0.5f, Mathf.Abs(p.Y), 4));
        Assert.Equal(-1.25f, points.Min(p => p.X), 4);
        Assert.Equal(11.25f, points.Max(p => p.X), 4);
        Assert.Equal(1.75f, points.Max(p => p.Y), 4);
    }

    [Fact]
    public void ClosedPolylineHasNoEndCaps()
    {
        var batch = new TriangleBatch();
        batch.SmoothPolyline(new Vector2[] { new(0, 0), new(10, 0), new(10, 10), new(0, 10), new(0, 0) }, Red, 2f);

        Assert.Equal(5 * 4, batch.Points.Length);
        Assert.Equal(4 * 3 * 6, batch.Indices.Length);
        Assert.Equal(batch.Points[0], batch.Points[16]);
        Assert.Equal(0.5f, Mathf.Abs(batch.Points[1].X), 4);
        Assert.Equal(0.5f, Mathf.Abs(batch.Points[1].Y), 4);
    }
}
