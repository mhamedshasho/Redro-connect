namespace RedroConnect.Host.Models;

public enum SessionPermission
{
    ViewOnly,
    RemoteControl
}

public sealed record SessionRequest(
    string DeviceName,
    string DeviceId,
    DateTimeOffset RequestedAt,
    SessionPermission RequestedPermission
);

public enum SessionState
{
    Active,
    Paused
}

public sealed record ApprovedSession(
    Guid SessionId,
    string DeviceName,
    string DeviceId,
    SessionPermission Permission,
    DateTimeOffset ApprovedAt,
    SessionState State
);
