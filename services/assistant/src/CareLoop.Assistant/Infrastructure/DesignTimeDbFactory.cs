using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CareLoop.Assistant.Infrastructure;

// dotnet ef builds the model from here, so adding a migration needs neither service configuration nor a database.
internal sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<AssistantDb>
{
    public AssistantDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AssistantDb>();
        CareLoopService.UseDatabase(options, "Host=design-time");
        return new AssistantDb(options.Options);
    }
}
