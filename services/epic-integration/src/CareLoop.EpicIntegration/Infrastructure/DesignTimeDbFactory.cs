using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CareLoop.EpicIntegration.Infrastructure;

// dotnet ef builds the model from here, so adding a migration needs neither service configuration nor a database.
internal sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<EpicIntegrationDb>
{
    public EpicIntegrationDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<EpicIntegrationDb>();
        CareLoopService.UseDatabase(options, "Host=design-time");
        return new EpicIntegrationDb(options.Options);
    }
}
