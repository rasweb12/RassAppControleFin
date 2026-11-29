using System.Security.Cryptography;
using Npgsql;
using RassAppControleFin.Application.Privacy;
using RassAppControleFin.Infrastructure.Privacy;
using Xunit;

namespace RassAppControleFin.IntegrationTests.Database;

[Collection(PostgresCollection.Name)]
public sealed class PostgresDeletionControlsTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Journal_persists_replays_and_resumes_from_a_separate_connection()
    {
        await using var c = await LocalCase.CreateAsync(fixture);
        var job = c.Job();
        Assert.True(await c.Journal.EnqueueAsync(job, default));
        Assert.False(await c.Journal.EnqueueAsync(job, default));
        var lease = Assert.IsType<DeletionLease>(await c.Journal.AcquireAsync(job.RequestId, c.Environment, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(2), default));
        var next = job with {Phase=DeletionPhase.AccessBlocked, Revision=1, UpdatedAt=DateTimeOffset.UtcNow};
        Assert.True(await c.Journal.SaveAsync(lease, 0, next, DateTimeOffset.UtcNow, default));
        Assert.False(await c.Journal.SaveAsync(lease, 0, next, DateTimeOffset.UtcNow, default));
        await c.Journal.ReleaseAsync(lease, default);
        var resumed = Assert.IsType<DeletionLease>(await c.NewJournal().AcquireAsync(job.RequestId,c.Environment,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(2),default));
        Assert.Equal(next, resumed.Job);
        Assert.True(resumed.Fence > lease.Fence);
    }

    [Fact]
    public async Task Concurrent_acquisition_has_one_owner_only()
    {
        await using var c = await LocalCase.CreateAsync(fixture); var job=c.Job();
        Assert.True(await c.Journal.EnqueueAsync(job,default));
        var leases=await Task.WhenAll(c.Journal.AcquireAsync(job.RequestId,c.Environment,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(2),default),
            c.NewJournal().AcquireAsync(job.RequestId,c.Environment,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(2),default));
        Assert.Single(leases,x=>x is not null); Assert.Single(leases,x=>x is null);
    }

    [Fact]
    public async Task Expired_worker_cannot_save_renew_release_or_apply_an_effect_after_takeover()
    {
        await using var c = await LocalCase.CreateAsync(fixture); var job=c.Job();
        Assert.True(await c.Journal.EnqueueAsync(job,default));
        var expired=Assert.IsType<DeletionLease>(await c.Journal.AcquireAsync(job.RequestId,c.Environment,DateTimeOffset.UtcNow.AddMinutes(-10),TimeSpan.FromMinutes(1),default));
        var current=Assert.IsType<DeletionLease>(await c.Journal.AcquireAsync(job.RequestId,c.Environment,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(2),default));
        Assert.True(current.Fence>expired.Fence);
        Assert.False(await c.Controls.PersistAccessBlockAsync(c.Invocation(expired,DeletionPhase.AccessBlocked),default));
        Assert.False(await c.Journal.RenewAsync(expired,0,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(1),default));
        Assert.False(await c.Journal.SaveAsync(expired,0,job with{Phase=DeletionPhase.AccessBlocked,Revision=1,UpdatedAt=DateTimeOffset.UtcNow},DateTimeOffset.UtcNow,default));
        await c.Journal.ReleaseAsync(expired,default);
        Assert.True(await c.Journal.RenewAsync(current,0,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(2),default));
        Assert.False(await c.Controls.IsBlockedAsync(c.Environment,job.Subject!,default));
    }

    [Fact]
    public async Task Journal_rejects_skipping_durable_safety_phases()
    {
        await using var c=await LocalCase.CreateAsync(fixture);var job=c.Job();
        Assert.True(await c.Journal.EnqueueAsync(job,default));
        var lease=Assert.IsType<DeletionLease>(await c.Journal.AcquireAsync(job.RequestId,c.Environment,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(2),default));
        var skipped=job with{Phase=DeletionPhase.DataErased,Revision=1,UpdatedAt=DateTimeOffset.UtcNow};
        await Assert.ThrowsAsync<InvalidOperationException>(()=>c.Journal.SaveAsync(lease,0,skipped,DateTimeOffset.UtcNow,default));
        await c.Journal.ReleaseAsync(lease,default);
        var intact=Assert.IsType<DeletionLease>(await c.Journal.AcquireAsync(job.RequestId,c.Environment,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(2),default));
        Assert.Equal(DeletionPhase.Pending,intact.Job.Phase);Assert.Equal(0,intact.Job.Revision);
    }

    [Fact]
    public async Task Restore_registration_is_committed_before_safety_confirmation_and_is_idempotent()
    {
        await using var c=await LocalCase.CreateAsync(fixture);var job=c.Job();
        Assert.True(await c.Journal.EnqueueAsync(job,default));
        var lease=Assert.IsType<DeletionLease>(await c.Journal.AcquireAsync(job.RequestId,c.Environment,DateTimeOffset.UtcNow,TimeSpan.FromMinutes(2),default));
        Assert.False(await c.Controls.PersistRestoreExclusionAsync(c.Invocation(lease,DeletionPhase.RestoreProtected),default));
        Assert.False(await c.Controls.IsExcludedAsync(c.Environment,job.SubjectFingerprint,default));
        var correct=c.Invocation(lease,DeletionPhase.AccessBlocked);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>c.Controls.PersistAccessBlockAsync(correct with {Target=correct.Target with{Subject="forged-synthetic-user"}},default));
        await Assert.ThrowsAsync<InvalidOperationException>(()=>c.Controls.PersistAccessBlockAsync(correct with {Target=correct.Target with{Fingerprint=new string('0',64)}},default));
        Assert.True(await c.Controls.PersistAccessBlockAsync(c.Invocation(lease,DeletionPhase.AccessBlocked),default));
        var gate=new DeletionOperationGate(c.Controls);
        foreach(var operation in Enum.GetValues<DeletionProtectedOperation>())
            Assert.False(await gate.CanExecuteAsync(c.Environment,job.Subject!,operation));
        Assert.True(await gate.CanExecuteAsync(c.Environment,"another-synthetic-user",DeletionProtectedOperation.FinancialMutation));
        var blocked=job with{Phase=DeletionPhase.AccessBlocked,Revision=1,UpdatedAt=DateTimeOffset.UtcNow};
        Assert.True(await c.Journal.SaveAsync(lease,0,blocked,DateTimeOffset.UtcNow,default));
        var restore=c.Invocation(lease,DeletionPhase.RestoreProtected,1);
        Assert.True(await c.Controls.PersistRestoreExclusionAsync(restore,default));
        Assert.True(await c.Controls.PersistRestoreExclusionAsync(restore,default));
        Assert.True(await new PostgresDeletionControls(c.NewJournal(),c.FingerprintKey).IsExcludedAsync(c.Environment,job.SubjectFingerprint,default));
        Assert.True(await c.Journal.SaveAsync(lease,1,blocked with{Phase=DeletionPhase.RestoreProtected,Revision=2,UpdatedAt=DateTimeOffset.UtcNow},DateTimeOffset.UtcNow,default));
        var safety=await c.Controls.ReadPersistedSafetyAsync(c.Invocation(lease,DeletionPhase.DataErased,2),default);
        Assert.True(safety.LeaseOwned);Assert.True(safety.AccessBlockRecorded);Assert.True(safety.RestoreExclusionConfirmed);
        // This proves durable preparation, not real HTTP/session revocation or erasure.
    }

    [Fact]
    public async Task Worker_rls_isolates_environments_and_restore_records_are_append_only()
    {
        await using var a=await LocalCase.CreateAsync(fixture);await using var b=await LocalCase.CreateAsync(fixture);
        var first=a.Job();var other=b.Job();Assert.True(await a.Journal.EnqueueAsync(first,default));Assert.True(await b.Journal.EnqueueAsync(other,default));
        await using var connection=await a.Source.OpenConnectionAsync();
        await using(var cmd=new NpgsqlCommand("SELECT count(*) FROM privacy.account_deletion_jobs WHERE request_id=@id",connection)){
            cmd.Parameters.AddWithValue("id",other.RequestId);Assert.Equal(0L,await cmd.ExecuteScalarAsync());}
        await Assert.ThrowsAsync<InvalidOperationException>(()=>a.Controls.IsBlockedAsync(b.Environment,other.Subject!,default));
        await using(var cmd=new NpgsqlCommand("DELETE FROM privacy.restore_exclusions WHERE environment_id=@environment",connection)){
            cmd.Parameters.AddWithValue("environment",a.Environment);var denied=await Assert.ThrowsAsync<PostgresException>(()=>cmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege,denied.SqlState);}
        await using var runtime=new NpgsqlConnection(fixture.RuntimeConnection);await runtime.OpenAsync();
        await using var forbidden=new NpgsqlCommand("DELETE FROM privacy.account_deletion_jobs WHERE request_id=@id",runtime);
        forbidden.Parameters.AddWithValue("id",first.RequestId);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege,(await Assert.ThrowsAsync<PostgresException>(()=>forbidden.ExecuteNonQueryAsync())).SqlState);
    }

    private sealed class LocalCase : IAsyncDisposable
    {
        public string Environment {get;}="qa-deletion-"+Guid.NewGuid().ToString("N");
        private readonly string _role="deletion_qa_"+Guid.NewGuid().ToString("N")[..12];
        private readonly string _password=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        private readonly string _admin;
        public byte[] FingerprintKey {get;}=RandomNumberGenerator.GetBytes(32);
        public NpgsqlDataSource Source {get;private set;}=null!;
        public PostgresDeletionJournal Journal {get;private set;}=null!;
        public PostgresDeletionControls Controls {get;private set;}=null!;
        private LocalCase(string admin)=>_admin=admin;
        public static async Task<LocalCase> CreateAsync(PostgresFixture fixture)
        {
            var target=new NpgsqlConnectionStringBuilder(fixture.AdminConnection);
            if(target.Host is not ("localhost" or "127.0.0.1" or "::1") || target.Database!="rass_sprint1_tests")
                throw new InvalidOperationException("Deletion integration provisioning requires the local disposable database.");
            var c=new LocalCase(fixture.AdminConnection);
            await using var admin=new NpgsqlConnection(c._admin);await admin.OpenAsync();
            var folder=new DirectoryInfo(AppContext.BaseDirectory);
            while(folder is not null && !Directory.Exists(Path.Combine(folder.FullName,"infra","privacy","review")))folder=folder.Parent;
            if(folder is null)throw new InvalidOperationException("Privacy review SQL unavailable.");
            var review=Path.Combine(folder.FullName,"infra","privacy","review");
            var sql=File.ReadAllText(Path.Combine(review,"023_account_deletion_journal.sql"))
                .Replace("CREATE SCHEMA privacy;","CREATE SCHEMA IF NOT EXISTS privacy;")
                .Replace("CREATE TABLE privacy.","CREATE TABLE IF NOT EXISTS privacy.");
            await using(var setup=new NpgsqlCommand(sql,admin))await setup.ExecuteNonQueryAsync();
            await using(var setup=new NpgsqlCommand(File.ReadAllText(Path.Combine(review,"024_account_deletion_controls.sql")),admin))await setup.ExecuteNonQueryAsync();
            await using(var format=new NpgsqlCommand("SELECT format('CREATE ROLE %I LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS NOINHERIT PASSWORD %L',@role,@password)",admin)){
                format.Parameters.AddWithValue("role",c._role);format.Parameters.AddWithValue("password",c._password);
                var create=(string)(await format.ExecuteScalarAsync())!;
                await using var role=new NpgsqlCommand(create,admin);await role.ExecuteNonQueryAsync();}
            // Identifiers/environment below consist only of fixed prefixes and random hex.
            var grants=$"""
                GRANT USAGE ON SCHEMA privacy TO {c._role};
                GRANT SELECT,INSERT,UPDATE ON privacy.account_deletion_jobs TO {c._role};
                GRANT SELECT,INSERT ON privacy.restore_exclusions,privacy.deletion_access_blocks TO {c._role};
                CREATE POLICY jobs_{c._role} ON privacy.account_deletion_jobs TO {c._role}
                  USING(environment_id='{c.Environment}') WITH CHECK(environment_id='{c.Environment}');
                CREATE POLICY restore_{c._role} ON privacy.restore_exclusions TO {c._role}
                  USING(environment_id='{c.Environment}') WITH CHECK(environment_id='{c.Environment}');
                CREATE POLICY blocks_{c._role} ON privacy.deletion_access_blocks TO {c._role}
                  USING(environment_id='{c.Environment}') WITH CHECK(environment_id='{c.Environment}');
                """;
            await using(var setup=new NpgsqlCommand(grants,admin))await setup.ExecuteNonQueryAsync();
            target.Username=c._role;target.Password=c._password;target.Pooling=false;target.IncludeErrorDetail=false;target.LogParameters=false;
            c.Source=NpgsqlDataSource.Create(target.ConnectionString);c.Journal=c.NewJournal();c.Controls=new(c.Journal,c.FingerprintKey);return c;
        }
        public PostgresDeletionJournal NewJournal(){var settings=new NpgsqlConnectionStringBuilder(_admin);
            return new(Source,new(settings.Host!,settings.Database!,_role,Environment),executionApproved:true);}
        public DeletionJob Job(){var now=DateTimeOffset.UtcNow;var subject="synthetic-"+Guid.NewGuid().ToString("N");return new(Guid.NewGuid(),Environment,subject,
            DeletionCheckpointCodec.Fingerprint(Environment,subject,FingerprintKey),"synthetic-policy-only",DeletionPhase.Pending,DeletionStatus.Pending,0,now,now);}
        public DeletionInvocation Invocation(DeletionLease l,DeletionPhase step,long revision=0)=>new(
            new(l.Job.RequestId,l.Job.EnvironmentId,l.Job.Subject!,l.Job.SubjectFingerprint,l.Job.PolicyId),step,
            $"{l.Job.RequestId:N}:{step}",l.Fence,l.LeaseId,revision);
        public async ValueTask DisposeAsync(){if(Source is not null)await Source.DisposeAsync();
            await using var admin=new NpgsqlConnection(_admin);await admin.OpenAsync();
            var cleanup=$"""
                DROP POLICY IF EXISTS jobs_{_role} ON privacy.account_deletion_jobs;
                DROP POLICY IF EXISTS restore_{_role} ON privacy.restore_exclusions;
                DROP POLICY IF EXISTS blocks_{_role} ON privacy.deletion_access_blocks;
                REVOKE ALL ON privacy.account_deletion_jobs,privacy.restore_exclusions,privacy.deletion_access_blocks FROM {_role};
                REVOKE ALL ON SCHEMA privacy FROM {_role};
                DROP ROLE {_role};
                """;
            await using var cmd=new NpgsqlCommand(cleanup,admin);await cmd.ExecuteNonQueryAsync();}
    }
}
