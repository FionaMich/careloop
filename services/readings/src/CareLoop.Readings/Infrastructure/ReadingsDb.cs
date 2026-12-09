using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.Readings.Infrastructure;

public sealed class ReadingsDb(DbContextOptions<ReadingsDb> options) : CareLoopDbContext(options);
