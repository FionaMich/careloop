using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CareLoop.Readings.Infrastructure;

// dotnet ef builds the model from here, so adding a migration needs neither service configuration nor a database.
internal sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<ReadingsDb>
{
    public ReadingsDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ReadingsDb>();
        CareLoopService.UseDatabase(options, "Host=design-time");
        return new ReadingsDb(options.Options);
    }
}
