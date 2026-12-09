using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.CareCoordination.Infrastructure;

public sealed class CareCoordinationDb(DbContextOptions<CareCoordinationDb> options) : CareLoopDbContext(options);
