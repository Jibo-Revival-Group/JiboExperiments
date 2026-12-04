namespace Jibo.Cloud.Application.Abstractions;

public sealed record ScheduledBackupUploadManifest(Guid UploadId, long Bytes, string Sha256);

/// <summary>Issues a short-lived, one-use upload token for a current reservation and exact manifest.</summary>
public interface IScheduledBackupUploadAuthorizer
{
    public const string ProtocolTarget = "OpenJiboBackup_1.AuthorizeUpload";
    public const int MaximumManifestBytes = 256;

    Task<string?> AuthorizeAsync(Guid authenticatedRobotId, ScheduledBackupUploadManifest manifest,
        CancellationToken cancellationToken);
}
