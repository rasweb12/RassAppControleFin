using Npgsql;
using NpgsqlTypes;
using RassAppControleFin.Application.Privacy;

namespace RassAppControleFin.Infrastructure.Privacy;

public sealed record DeletionJournalTarget(string Host, string Database, string Role, string EnvironmentId);

// Not wired into API DI. No database execution without explicit approval and a
// separate scoped identity; credentials are never resolved from runtime defaults.
public sealed class PostgresDeletionJournal(NpgsqlDataSource source, DeletionJournalTarget target,
    bool executionApproved = false) : IDeletionJournal
{
    internal string EnvironmentId => target.EnvironmentId;
    internal async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        if (!executionApproved) throw new DeletionDependencyUnavailableException();
        var settings = new NpgsqlConnectionStringBuilder(source.ConnectionString);
        var prohibited = new[] { "rass_app_runtime_v2", "neondb_owner", "rass_platform_admin_v1", "rass_platform_executor_owner_v1" };
        if (string.IsNullOrWhiteSpace(target.EnvironmentId) || string.IsNullOrWhiteSpace(target.Role)
            || prohibited.Contains(target.Role) || settings.Host != target.Host
            || settings.Database != target.Database || settings.Username != target.Role
            || (settings.Host is not ("localhost" or "127.0.0.1" or "::1") && settings.SslMode != SslMode.VerifyFull))
            throw new InvalidOperationException("Deletion journal destination rejected.");
        var connection = await source.OpenConnectionAsync(ct);
        try
        {
            await using var check = connection.CreateCommand();
            check.CommandText = """
                SELECT current_database() = @database AND current_user = @role
                  AND NOT (r.rolsuper OR r.rolbypassrls OR r.rolcreaterole OR r.rolcreatedb OR r.rolreplication OR r.rolinherit)
                  AND NOT EXISTS (SELECT 1 FROM pg_auth_members m WHERE m.member = r.oid)
                FROM pg_roles r WHERE r.rolname = current_user
                """;
            check.Parameters.AddWithValue("database", target.Database);
            check.Parameters.AddWithValue("role", target.Role);
            if (await check.ExecuteScalarAsync(ct) is not true)
                throw new InvalidOperationException("Deletion journal identity rejected.");
            return connection;
        }
        catch { await connection.DisposeAsync(); throw; }
    }
    public async Task<bool> EnqueueAsync(DeletionJob job, CancellationToken ct)
    {
        job.Validate();
        if (job.EnvironmentId != target.EnvironmentId || job.Phase != DeletionPhase.Pending || job.Status != DeletionStatus.Pending || job.Revision != 0)
            throw new InvalidOperationException("Deletion intake rejected.");
        await using var connection = await OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO privacy.account_deletion_jobs(request_id, environment_id, revision, snapshot)
            VALUES (@id, @environment, 0, @snapshot) ON CONFLICT (request_id) DO NOTHING
            """;
        cmd.Parameters.AddWithValue("id", job.RequestId);
        cmd.Parameters.AddWithValue("environment", target.EnvironmentId);
        cmd.Parameters.AddWithValue("snapshot", NpgsqlDbType.Jsonb, DeletionCheckpointCodec.Serialize(job));
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }
    public async Task<DeletionLease?> AcquireAsync(Guid requestId, string environmentId, DateTimeOffset now,
        TimeSpan duration, CancellationToken ct)
    {
        if (environmentId != target.EnvironmentId || duration <= TimeSpan.Zero || now.Offset != TimeSpan.Zero)
            throw new InvalidOperationException("Deletion lease rejected.");
        await using var connection = await OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        var leaseId = Guid.NewGuid();
        cmd.CommandText = """
            UPDATE privacy.account_deletion_jobs SET lease_id=@lease, lease_until=@until, fence=fence+1
            WHERE request_id=@id AND environment_id=@environment
              AND (lease_id IS NULL OR lease_until<=@now)
            RETURNING snapshot::text, fence, revision
            """;
        cmd.Parameters.AddWithValue("lease", leaseId);
        cmd.Parameters.AddWithValue("until", now + duration);
        cmd.Parameters.AddWithValue("now", now);
        cmd.Parameters.AddWithValue("id", requestId);
        cmd.Parameters.AddWithValue("environment", environmentId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var job = DeletionCheckpointCodec.Deserialize(reader.GetString(0));
        if (job.RequestId != requestId || job.EnvironmentId != environmentId || job.Revision != reader.GetInt64(2))
            throw new InvalidOperationException("Deletion checkpoint scope rejected.");
        return new(job, leaseId, reader.GetInt64(1));
    }
    public async Task<bool> RenewAsync(DeletionLease lease, long revision, DateTimeOffset now,
        TimeSpan duration, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var cmd = LeaseCommand(connection, lease);
        cmd.CommandText = """
            UPDATE privacy.account_deletion_jobs SET lease_until=@until
            WHERE request_id=@id AND environment_id=@environment AND lease_id=@lease AND fence=@fence
              AND revision=@revision AND lease_until>@now
            """;
        cmd.Parameters.AddWithValue("revision", revision);
        cmd.Parameters.AddWithValue("now", now);
        cmd.Parameters.AddWithValue("until", now + duration);
        return duration > TimeSpan.Zero && await cmd.ExecuteNonQueryAsync(ct) == 1;
    }
    public async Task<bool> SaveAsync(DeletionLease lease, long expectedRevision, DeletionJob next,
        DateTimeOffset now, CancellationToken ct)
    {
        next.Validate();
        if (next.RequestId != lease.Job.RequestId || next.EnvironmentId != target.EnvironmentId
            || next.Revision != checked(expectedRevision + 1) || next.PolicyId != lease.Job.PolicyId
            || next.SubjectFingerprint != lease.Job.SubjectFingerprint || next.RequestedAt != lease.Job.RequestedAt
            || (next.Phase != DeletionPhase.Completed && next.Subject != lease.Job.Subject))
            throw new InvalidOperationException("Deletion checkpoint update rejected.");
        await using var connection = await OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // Validate the persisted state under the same row lock as its CAS update.
        // A lease/revision alone must not permit skipping durable safety phases.
        await using (var current = LeaseCommand(connection, lease))
        {
            current.Transaction = transaction;
            current.CommandText = """
                SELECT snapshot::text FROM privacy.account_deletion_jobs
                WHERE request_id=@id AND environment_id=@environment AND lease_id=@lease AND fence=@fence
                  AND revision=@revision AND lease_until>@now FOR UPDATE
                """;
            current.Parameters.AddWithValue("revision", expectedRevision);
            current.Parameters.AddWithValue("now", now);
            if (await current.ExecuteScalarAsync(ct) is not string persisted) return false;
            DeletionCheckpointCodec.ValidateTransition(DeletionCheckpointCodec.Deserialize(persisted), next);
        }
        await using var cmd = LeaseCommand(connection, lease);
        cmd.Transaction = transaction;
        cmd.CommandText = """
            UPDATE privacy.account_deletion_jobs SET snapshot=@snapshot, revision=@next_revision
            WHERE request_id=@id AND environment_id=@environment AND lease_id=@lease AND fence=@fence
              AND revision=@revision AND lease_until>@now
            """;
        cmd.Parameters.AddWithValue("snapshot", NpgsqlDbType.Jsonb, DeletionCheckpointCodec.Serialize(next));
        cmd.Parameters.AddWithValue("next_revision", next.Revision);
        cmd.Parameters.AddWithValue("revision", expectedRevision);
        cmd.Parameters.AddWithValue("now", now);
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) return false;
        await transaction.CommitAsync(ct);
        return true;
    }
    public async Task ReleaseAsync(DeletionLease lease, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var cmd = LeaseCommand(connection, lease);
        cmd.CommandText = """
            UPDATE privacy.account_deletion_jobs SET lease_id=NULL, lease_until=NULL
            WHERE request_id=@id AND environment_id=@environment AND lease_id=@lease AND fence=@fence
            """;
        await cmd.ExecuteNonQueryAsync(ct);
    }
    private NpgsqlCommand LeaseCommand(NpgsqlConnection connection, DeletionLease lease)
    {
        if (lease.Job.EnvironmentId != target.EnvironmentId) throw new InvalidOperationException("Deletion lease scope rejected.");
        var cmd = connection.CreateCommand();
        cmd.Parameters.AddWithValue("id", lease.Job.RequestId);
        cmd.Parameters.AddWithValue("environment", target.EnvironmentId);
        cmd.Parameters.AddWithValue("lease", lease.LeaseId);
        cmd.Parameters.AddWithValue("fence", lease.Fence);
        return cmd;
    }
}
