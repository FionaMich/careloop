using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CareLoop.ServiceNamePascal.Infrastructure;

// dotnet ef builds the model from here, so adding a migration needs neither service configuration nor a database.
internal sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<ServiceNamePascalDb>
{
    public ServiceNamePascalDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ServiceNamePascalDb>();
        CareLoopService.UseDatabase(options, "Host=design-time");
        return new ServiceNamePascalDb(options.Options);
    }
}
