using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.ServiceNamePascal.Infrastructure;

public sealed class ServiceNamePascalDb(DbContextOptions<ServiceNamePascalDb> options) : CareLoopDbContext(options);
