using CareLoop.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CareLoop.CareRecord.Infrastructure;

// dotnet ef builds the model from here, so adding a migration needs neither service configuration nor a database.
internal sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<CareRecordDb>
{
    public CareRecordDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CareRecordDb>();
        CareLoopService.UseDatabase(options, "Host=design-time");
        return new CareRecordDb(options.Options);
    }
}
