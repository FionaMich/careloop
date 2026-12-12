using System.Security.Cryptography;
using CareLoop.LedgerGateway.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CareLoop.LedgerGateway.Domain;

/// <summary>One random salt per patient. Only ledger-gateway holds it; the ledger only ever sees SHA-256(salt || id).</summary>
public sealed class PatientSalt
{
    public Guid PatientId { get; init; }

    public byte[] Salt { get; init; } = [];

    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>
/// Turns a CareLoop patient id into the reference written on the ledger. Deleting the salt is how erasure works: the
/// ledger keeps its hashes, but nobody can link them to the patient again, and no consent check matches them.
/// </summary>
public sealed class PatientRefs(LedgerGatewayDb db, TimeProvider clock)
{
    public async Task<string> RefAsync(Guid patientId, CancellationToken ct)
    {
        if (await ExistingRefAsync(patientId, ct) is { } existing)
        {
            return existing;
        }

        db.PatientSalts.Add(new PatientSalt { PatientId = patientId, Salt = RandomNumberGenerator.GetBytes(32), CreatedAt = clock.GetUtcNow() });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear(); // another request created the salt first; use theirs
        }

        return await ExistingRefAsync(patientId, ct) ?? throw new InvalidOperationException("salt was not stored");
    }

    /// <summary>The reference only if a salt exists; reads never create one, so an unknown patient has no consent.</summary>
    public async Task<string?> ExistingRefAsync(Guid patientId, CancellationToken ct)
    {
        var salt = await db.PatientSalts.AsNoTracking().Where(s => s.PatientId == patientId).Select(s => s.Salt).SingleOrDefaultAsync(ct);
        return salt is null ? null : Ref(salt, patientId);
    }

    public async Task<bool> EraseAsync(Guid patientId, CancellationToken ct) =>
        await db.PatientSalts.Where(s => s.PatientId == patientId).ExecuteDeleteAsync(ct) > 0;

    internal static string Ref(byte[] salt, Guid patientId) =>
        Convert.ToHexStringLower(SHA256.HashData([.. salt, .. patientId.ToByteArray()]));
}
