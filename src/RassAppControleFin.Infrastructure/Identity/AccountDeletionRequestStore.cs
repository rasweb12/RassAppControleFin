using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RassAppControleFin.Application.Abstractions.Identity;
using RassAppControleFin.Infrastructure.Configuration;
using RassAppControleFin.Infrastructure.Persistence;
using RassAppControleFin.SharedKernel.Results;

namespace RassAppControleFin.Infrastructure.Identity;

public sealed class AccountDeletionRequestStore(AppDbContext db, IOptions<DatabaseOptions> options)
    : IAccountDeletionRequestStore
{
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> Scope(string subject, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        if (subject.Length > 256) throw new ArgumentException("Invalid identity.");
        var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            if (!await DatabaseSafety.VerifyAsync(db, options.Value.RuntimeRole, ct))
                throw new InvalidOperationException("Unsafe database role or schema.");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT set_config('app.user_id', {subject}, true), set_config('app.tenant_id', '', true)
                """, ct);
            return tx;
        }
        catch { await tx.DisposeAsync(); throw; }
    }
    private Task<RequestRow?> FindAsync(string subject, CancellationToken ct) => db.Database.SqlQuery<RequestRow>($"""
        SELECT "ResourceId" AS "Id", "CreatedAt" FROM app."AuditEntries"
        WHERE "UserId"={subject} AND "TenantId" IS NULL
          AND "Action"='account.deletion.requested' AND "Outcome"='pending'
        ORDER BY "CreatedAt" DESC, "Id" DESC LIMIT 1
        """).SingleOrDefaultAsync(ct);

    public async Task<Result<AccountDeletionRequestInfo?>> CurrentAsync(string subject, CancellationToken ct)
    {
        await using var tx = await Scope(subject, ct);
        var row = await FindAsync(subject, ct);
        return Result<AccountDeletionRequestInfo?>.SuccessOptional(row is null ? null : new(row.Id, "Pending", row.CreatedAt));
    }
    public async Task<Result<AccountDeletionRequestInfo>> RequestAsync(string subject, CancellationToken ct)
    {
        await using var tx = await Scope(subject, ct);
        // Serialize requests for this identity without changing roles or ACLs.
        var requestLockKey = "account-deletion:" + subject;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT pg_advisory_xact_lock(hashtextextended({requestLockKey}, 0))
            """, ct);
        var existing = await FindAsync(subject, ct);
        if (existing is not null)
            return Result<AccountDeletionRequestInfo>.Success(new(existing.Id, "Pending", existing.CreatedAt));
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var correlation = System.Diagnostics.Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO app."AuditEntries" ("Id","UserId","TenantId","Action","ResourceId","Outcome","CorrelationId","CreatedAt")
            VALUES ({id},{subject},NULL,'account.deletion.requested',{id},'pending',{correlation},{now})
            """, ct);
        await tx.CommitAsync(ct);
        return Result<AccountDeletionRequestInfo>.Success(new(id, "Pending", now));
    }
    private sealed class RequestRow { public Guid Id { get; set; } public DateTimeOffset CreatedAt { get; set; } }
}
