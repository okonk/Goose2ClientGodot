using Goose2Client.Particles;
using Xunit;

namespace Goose2Client.Tests;

public class ParticleBookTests
{
    [Fact]
    public void Set_reports_new_and_refresh()
    {
        var book = new ParticleBook<int>();

        Assert.True(book.Set(7, 0, 1000));
        Assert.False(book.Set(7, 0, 1000));
        Assert.True(book.Set(8, 0, 1000));
    }

    [Fact]
    public void A_timed_particle_expires_at_its_deadline()
    {
        var book = new ParticleBook<int>();
        book.Set(7, nowMs: 1000, remainingMs: 8000);

        Assert.Empty(book.TakeExpired(8999));
        Assert.Equal(new[] { 7 }, book.TakeExpired(9000));
        Assert.Empty(book.TakeExpired(20000));
    }

    [Fact]
    public void A_zero_duration_particle_expires_at_once()
    {
        var book = new ParticleBook<int>();
        book.Set(7, nowMs: 1000, remainingMs: 0);

        Assert.Equal(new[] { 7 }, book.TakeExpired(1000));
    }

    [Fact]
    public void A_persistent_particle_never_expires()
    {
        var book = new ParticleBook<int>();
        book.Set(7, 0, ParticleBook<int>.Persistent);

        Assert.Empty(book.TakeExpired(ulong.MaxValue - 1));
        Assert.Empty(book.TakeExpired(ulong.MaxValue));
    }

    [Fact]
    public void A_max_duration_does_not_wrap()
    {
        var book = new ParticleBook<int>();
        book.Set(7, 0, long.MaxValue);

        Assert.Empty(book.TakeExpired(long.MaxValue - 1));
        Assert.Equal(new[] { 7 }, book.TakeExpired(long.MaxValue));

        var wrapped = new ParticleBook<int>();
        wrapped.Set(7, ulong.MaxValue - 10, long.MaxValue);

        Assert.Empty(wrapped.TakeExpired(ulong.MaxValue - 5));
    }

    [Fact]
    public void A_refresh_can_lengthen_the_deadline()
    {
        var book = new ParticleBook<int>();
        book.Set(7, 0, 1000);
        Assert.False(book.Set(7, 0, 5000));

        Assert.Empty(book.TakeExpired(1000));
        Assert.Equal(new[] { 7 }, book.TakeExpired(5000));
    }

    [Fact]
    public void A_refresh_can_shorten_the_deadline()
    {
        var book = new ParticleBook<int>();
        book.Set(7, 0, 5000);
        Assert.False(book.Set(7, 0, 1000));

        Assert.Equal(new[] { 7 }, book.TakeExpired(1000));
    }

    [Fact]
    public void A_refresh_from_timed_to_persistent_never_expires()
    {
        var book = new ParticleBook<int>();
        book.Set(7, 0, 5000);
        Assert.False(book.Set(7, 0, ParticleBook<int>.Persistent));

        Assert.Empty(book.TakeExpired(ulong.MaxValue - 1));
    }

    [Fact]
    public void A_refresh_from_persistent_to_timed_expires_at_the_new_deadline()
    {
        var book = new ParticleBook<int>();
        book.Set(7, 0, ParticleBook<int>.Persistent);
        Assert.False(book.Set(7, 1000, 5000));

        Assert.Empty(book.TakeExpired(5999));
        Assert.Equal(new[] { 7 }, book.TakeExpired(6000));
    }

    [Fact]
    public void Remove_reports_whether_the_key_was_known()
    {
        var book = new ParticleBook<int>();
        book.Set(7, 0, 1000);

        Assert.True(book.Remove(7));
        Assert.False(book.Remove(7));
        Assert.Empty(book.TakeExpired(5000));
    }

    [Fact]
    public void Keys_are_case_sensitive()
    {
        var book = new ParticleBook<string>();
        book.Set("Fire", 0, 1000);

        Assert.False(book.Remove("fire"));
        Assert.Equal(new[] { "Fire" }, book.TakeExpired(1000));
    }
}
