using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CareLoop.CareCoordination.Infrastructure;

// dotnet ef builds the model from here, so adding a migration needs neither service configuration nor a database.
internal sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<CareCoordinationDb>
{
    public CareCoordinationDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CareCoordinationDb>();
        CareLoopService.UseDatabase(options, "Host=design-time");
        return new CareCoordinationDb(options.Options);
    }
}
