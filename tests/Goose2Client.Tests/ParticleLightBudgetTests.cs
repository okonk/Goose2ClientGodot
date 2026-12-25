using System.Collections.Generic;
using System.Linq;
using Godot;
using Goose2Client.Particles;
using Xunit;

namespace Goose2Client.Tests;

public class ParticleLightBudgetTests
{
    [Fact]
    public void Under_the_limit_all_are_chosen()
    {
        var positions = new[] { new Vector2(0, 0), new Vector2(3, 4), new Vector2(-1, 1) };

        var chosen = ParticleLightBudget.Nearest(positions, new Vector2(2, 2), max: 5);

        Assert.Equal(new HashSet<int> { 0, 1, 2 }, chosen);
    }

    [Fact]
    public void Over_the_limit_the_nearest_are_chosen()
    {
        var positions = new[] { new Vector2(100, 0), new Vector2(3, 0), new Vector2(4, 0), new Vector2(1, 0) };

        var chosen = ParticleLightBudget.Nearest(positions, Vector2.Zero, max: 2);

        Assert.Equal(new HashSet<int> { 1, 3 }, chosen);
    }

    [Fact]
    public void Equal_distances_are_stable_by_index()
    {
        var positions = new[] { new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1) };

        var first = ParticleLightBudget.Nearest(positions, Vector2.Zero, max: 2);
        var second = ParticleLightBudget.Nearest(positions, Vector2.Zero, max: 2);

        Assert.Equal(new HashSet<int> { 0, 1 }, first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void Default_limit_is_MaxLights()
    {
        var positions = Enumerable.Range(0, 40).Select(i => new Vector2(i, 0)).ToArray();

        var chosen = ParticleLightBudget.Nearest(positions, Vector2.Zero);

        Assert.Equal(ParticleLightBudget.MaxLights, chosen.Count);
        Assert.Equal(Enumerable.Range(0, ParticleLightBudget.MaxLights).ToHashSet(), chosen);
    }

    [Fact]
    public void Empty_input_gives_an_empty_set()
    {
        Assert.Empty(ParticleLightBudget.Nearest(new Vector2[0], Vector2.Zero));
    }
}
