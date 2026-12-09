using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.EpicIntegration.Infrastructure;

public sealed class EpicIntegrationDb(DbContextOptions<EpicIntegrationDb> options) : CareLoopDbContext(options);
