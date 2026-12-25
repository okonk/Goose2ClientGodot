using Goose2Client.Particles;
using Xunit;

namespace Goose2Client.Tests;

public class ParticleNameTests
{
    [Theory]
    [InlineData("heal")]
    [InlineData("Fire")]
    [InlineData("a1")]
    [InlineData("a-b")]
    [InlineData("a_b")]
    [InlineData("a.b")]
    [InlineData("a:b")]
    [InlineData("a-b_c.d:e")]
    public void Server_style_names_are_valid(string name)
    {
        Assert.True(ParticleName.IsValid(name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../x")]
    [InlineData("..\\x")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a,b")]
    [InlineData("a b")]
    [InlineData("a?b")]
    [InlineData("a..b")]
    [InlineData("..a")]
    [InlineData("a..")]
    public void Path_traversal_and_separator_names_are_invalid(string name)
    {
        Assert.False(ParticleName.IsValid(name));
    }

    [Fact]
    public void Validity_does_not_depend_on_case()
    {
        Assert.Equal(ParticleName.IsValid("Fire"), ParticleName.IsValid("fire"));
    }
}
