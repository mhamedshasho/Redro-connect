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
