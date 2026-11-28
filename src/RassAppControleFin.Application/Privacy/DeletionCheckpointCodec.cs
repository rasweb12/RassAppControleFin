using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RassAppControleFin.Application.Privacy;

public static class DeletionCheckpointCodec
{
    public static string Serialize(DeletionJob job) { job.Validate(); return JsonSerializer.Serialize(job); }
    public static DeletionJob Deserialize(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty(nameof(DeletionJob.FormatVersion), out var version)
            || !version.TryGetInt32(out var number) || number != 2)
            throw new InvalidOperationException("Unsupported deletion checkpoint format.");
        var job = JsonSerializer.Deserialize<DeletionJob>(json) ?? throw new InvalidOperationException("Missing checkpoint.");
        job.Validate(); return job;
    }
    public static void ValidateTransition(DeletionJob current, DeletionJob next)
    {
        current.Validate(); next.Validate();
        if (current.Phase == DeletionPhase.Completed || next.RequestId != current.RequestId
            || next.EnvironmentId != current.EnvironmentId || next.PolicyId != current.PolicyId
            || next.SubjectFingerprint != current.SubjectFingerprint || next.RequestedAt != current.RequestedAt
            || next.Revision != checked(current.Revision + 1) || next.UpdatedAt < current.UpdatedAt
            || (int)next.Phase < (int)current.Phase || (int)next.Phase > (int)current.Phase + 1
            || (next.Phase != DeletionPhase.Completed && next.Subject != current.Subject))
            throw new InvalidOperationException("Deletion checkpoint transition rejected.");
    }
    // A tombstone is pseudonymous, not anonymous. Key provisioning, retention and
    // restore integration require approval; no production key is generated here.
    public static string Fingerprint(string environmentId, string subject, byte[] secret)
    {
        if (secret.Length < 32 || string.IsNullOrWhiteSpace(environmentId) || string.IsNullOrWhiteSpace(subject))
            throw new ArgumentException("Invalid fingerprint configuration.");
        return Convert.ToHexString(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(
            $"{environmentId.Length}:{environmentId}{subject.Length}:{subject}")));
    }
}
