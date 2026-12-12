using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CareLoop.LedgerGateway.Infrastructure;

// dotnet ef builds the model from here, so adding a migration needs neither service configuration nor a database.
internal sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<LedgerGatewayDb>
{
    public LedgerGatewayDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LedgerGatewayDb>();
        CareLoopService.UseDatabase(options, "Host=design-time");
        return new LedgerGatewayDb(options.Options);
    }
}
