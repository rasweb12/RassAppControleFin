using Npgsql;
using RassAppControleFin.Application.Privacy;

namespace RassAppControleFin.Infrastructure.Privacy;

// Durable preparation. Not registered in API DI and never proof of session enforcement
// until the API/session adapter consumes this barrier. No erasure/provider calls here.
public sealed record PersistedDeletionSafety(DeletionTarget Target, bool LeaseOwned,
    bool AccessBlockRecorded, bool RestoreExclusionConfirmed);

public sealed class PostgresDeletionControls(PostgresDeletionJournal journal, byte[] fingerprintKey)
    : IDeletionAccessBarrier, IRestoreExclusionReader
{
    private readonly byte[] _fingerprintKey = fingerprintKey.Length >= 32 ? fingerprintKey.ToArray()
        : throw new ArgumentException("Invalid deletion fingerprint key.");

    public async Task<bool> IsBlockedAsync(string environmentId, string subject, CancellationToken ct)
    {
        CheckEnvironment(environmentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        await using var connection = await journal.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT EXISTS(SELECT 1 FROM privacy.deletion_access_blocks
              WHERE environment_id=@environment AND subject_fingerprint=@fingerprint)
            """, connection);
        cmd.Parameters.AddWithValue("environment", environmentId);
        cmd.Parameters.AddWithValue("fingerprint", DeletionCheckpointCodec.Fingerprint(environmentId, subject, _fingerprintKey));
        return await cmd.ExecuteScalarAsync(ct) is true;
    }

    public async Task<bool> IsExcludedAsync(string environmentId, string fingerprint, CancellationToken ct)
    {
        CheckEnvironment(environmentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(fingerprint);
        await using var connection = await journal.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT EXISTS(SELECT 1 FROM privacy.restore_exclusions
              WHERE environment_id=@environment AND subject_fingerprint=@fingerprint)
            """, connection);
        cmd.Parameters.AddWithValue("environment", environmentId);
        cmd.Parameters.AddWithValue("fingerprint", fingerprint);
        return await cmd.ExecuteScalarAsync(ct) is true;
    }

    public Task<bool> PersistAccessBlockAsync(DeletionInvocation invocation, CancellationToken ct)
    {
        if (invocation.Step != DeletionPhase.AccessBlocked) throw new InvalidOperationException("Invalid deletion step.");
        return PersistAsync(invocation, false, ct);
    }
    public Task<bool> PersistRestoreExclusionAsync(DeletionInvocation invocation, CancellationToken ct)
    {
        if (invocation.Step != DeletionPhase.RestoreProtected) throw new InvalidOperationException("Invalid deletion step.");
        return PersistAsync(invocation, true, ct);
    }

    private async Task<bool> PersistAsync(DeletionInvocation invocation, bool restore, CancellationToken ct)
    {
        Validate(invocation);
        await using var connection = await journal.OpenAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        if (!await OwnsAsync(connection, tx, invocation, ct)) return false;
        await using var cmd = new NpgsqlCommand(restore ? """
            INSERT INTO privacy.restore_exclusions(environment_id,subject_fingerprint,request_id,policy_id,recorded_at)
            SELECT @environment,@fingerprint,@request,@policy,clock_timestamp()
            WHERE EXISTS(SELECT 1 FROM privacy.deletion_access_blocks
              WHERE environment_id=@environment AND subject_fingerprint=@fingerprint AND request_id=@request)
            ON CONFLICT(environment_id,subject_fingerprint) DO NOTHING;
            SELECT EXISTS(SELECT 1 FROM privacy.restore_exclusions
              WHERE environment_id=@environment AND subject_fingerprint=@fingerprint
                AND request_id=@request AND policy_id=@policy)
            """ : """
            INSERT INTO privacy.deletion_access_blocks(environment_id,subject_fingerprint,request_id,recorded_at)
            VALUES(@environment,@fingerprint,@request,clock_timestamp())
            ON CONFLICT(environment_id,subject_fingerprint) DO NOTHING;
            SELECT EXISTS(SELECT 1 FROM privacy.deletion_access_blocks
              WHERE environment_id=@environment AND subject_fingerprint=@fingerprint AND request_id=@request)
            """, connection, tx);
        Parameters(cmd, invocation);
        if (await cmd.ExecuteScalarAsync(ct) is not true) return false;
        await tx.CommitAsync(ct); // acknowledge only after durable commit
        return true;
    }

    public async Task<PersistedDeletionSafety> ReadPersistedSafetyAsync(DeletionInvocation invocation, CancellationToken ct)
    {
        Validate(invocation);
        await using var connection = await journal.OpenAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        var owned = await OwnsAsync(connection, tx, invocation, ct);
        if (!owned) return new(invocation.Target, false, false, false);
        await using var cmd = new NpgsqlCommand("""
            SELECT EXISTS(SELECT 1 FROM privacy.deletion_access_blocks WHERE environment_id=@environment
                AND subject_fingerprint=@fingerprint AND request_id=@request),
              EXISTS(SELECT 1 FROM privacy.restore_exclusions WHERE environment_id=@environment
                AND subject_fingerprint=@fingerprint AND request_id=@request AND policy_id=@policy)
            """, connection, tx);
        Parameters(cmd, invocation);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return new(invocation.Target, true, reader.GetBoolean(0), reader.GetBoolean(1));
    }

    private static async Task<bool> OwnsAsync(NpgsqlConnection connection, NpgsqlTransaction tx,
        DeletionInvocation invocation, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT request_id FROM privacy.account_deletion_jobs
            WHERE request_id=@request AND environment_id=@environment AND lease_id=@lease AND fence=@fence
              AND revision=@revision AND lease_until>clock_timestamp()
              AND snapshot->>'Subject'=@subject AND snapshot->>'SubjectFingerprint'=@fingerprint
              AND snapshot->>'PolicyId'=@policy AND (snapshot->>'Phase')::int=@previous_phase
            FOR UPDATE
            """, connection, tx);
        Parameters(cmd, invocation);
        cmd.Parameters.AddWithValue("lease", invocation.LeaseId);
        cmd.Parameters.AddWithValue("fence", invocation.Fence);
        cmd.Parameters.AddWithValue("revision", invocation.Revision);
        cmd.Parameters.AddWithValue("previous_phase", (int)invocation.Step - 1);
        return await cmd.ExecuteScalarAsync(ct) is Guid;
    }
    private void Validate(DeletionInvocation invocation)
    {
        CheckEnvironment(invocation.Target.EnvironmentId);
        if (invocation.Target.Fingerprint != DeletionCheckpointCodec.Fingerprint(
            invocation.Target.EnvironmentId, invocation.Target.Subject, _fingerprintKey))
            throw new InvalidOperationException("Deletion fingerprint scope rejected.");
        if (invocation.LeaseId == Guid.Empty || invocation.Fence <= 0 || invocation.Revision < 0
            || invocation.Target.RequestId == Guid.Empty || !Enum.IsDefined(invocation.Step)
            || invocation.Step == DeletionPhase.Pending
            || invocation.OperationId != $"{invocation.Target.RequestId:N}:{invocation.Step}")
            throw new InvalidOperationException("Invalid deletion invocation.");
    }
    private void CheckEnvironment(string environmentId)
    {
        if (string.IsNullOrWhiteSpace(environmentId) || environmentId != journal.EnvironmentId)
            throw new InvalidOperationException("Deletion environment rejected.");
    }
    private static void Parameters(NpgsqlCommand cmd, DeletionInvocation i)
    {
        cmd.Parameters.AddWithValue("environment", i.Target.EnvironmentId);
        cmd.Parameters.AddWithValue("subject", i.Target.Subject);
        cmd.Parameters.AddWithValue("fingerprint", i.Target.Fingerprint);
        cmd.Parameters.AddWithValue("request", i.Target.RequestId);
        cmd.Parameters.AddWithValue("policy", i.Target.PolicyId);
    }
}
