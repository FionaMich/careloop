using Npgsql;

namespace CareLoop.Platform.Tests;

public sealed class PoolCapTests
{
    [Fact]
    public void Caps_the_pool_when_the_connection_string_does_not_say()
    {
        var capped = new NpgsqlConnectionStringBuilder(CareLoopService.WithPoolCap("Host=db;Database=readings;Username=u;Password=p"));

        Assert.Equal(CareLoopService.DefaultMaxPoolSize, capped.MaxPoolSize);
    }

    [Fact]
    public void Keeps_an_explicit_pool_size()
    {
        var kept = new NpgsqlConnectionStringBuilder(CareLoopService.WithPoolCap("Host=db;Database=readings;Username=u;Password=p;Maximum Pool Size=50"));

        Assert.Equal(50, kept.MaxPoolSize);
    }
}
