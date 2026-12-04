namespace Jibo.Cloud.Application.Abstractions;

/// <summary>
/// Supplies a scheduled backup command for an authenticated robot. A retry of
/// the same lease returns its existing upload ID. No ID means no work is due.
/// </summary>
public interface IScheduledBackupCommandSource
{
    public const string ProtocolTarget = "OpenJiboBackup_1.Poll";

    Task<Guid?> PollAsync(Guid authenticatedRobotId, CancellationToken cancellationToken);
}
