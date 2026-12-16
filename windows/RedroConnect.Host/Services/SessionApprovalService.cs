using RedroConnect.Host.Models;

namespace RedroConnect.Host.Services;

public enum SessionApprovalResult
{
    Accepted,
    NotFound,
    AlreadyActive,
    PermissionEscalationDenied,
    InvalidRequest
}

public sealed class SessionApprovalService
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, SessionRequest> _pending = new();
    private ApprovedSession? _activeSession;

    public ApprovedSession? ActiveSession
    {
        get
        {
            lock (_sync)
                return _activeSession;
        }
    }

    public IReadOnlyList<KeyValuePair<Guid, SessionRequest>> PendingRequests
    {
        get
        {
            lock (_sync)
                return _pending.ToArray();
        }
    }

    public SessionApprovalResult SubmitRequest(SessionRequest? request, out Guid requestId)
    {
        requestId = Guid.Empty;
        if (request is null ||
            string.IsNullOrWhiteSpace(request.DeviceName) ||
            request.DeviceName.Trim().Length > 80 ||
            string.IsNullOrWhiteSpace(request.DeviceId) ||
            request.DeviceId.Trim().Length > 128 ||
            !Enum.IsDefined(request.RequestedPermission))
            return SessionApprovalResult.InvalidRequest;

        lock (_sync)
        {
            if (_activeSession is not null)
                return SessionApprovalResult.AlreadyActive;

            requestId = Guid.NewGuid();
            _pending.Add(requestId, request with
            {
                DeviceName = request.DeviceName.Trim(),
                DeviceId = request.DeviceId.Trim()
            });
            return SessionApprovalResult.Accepted;
        }
    }

    public SessionApprovalResult Approve(Guid requestId, SessionPermission permission)
    {
        lock (_sync)
        {
            if (!_pending.TryGetValue(requestId, out var request))
                return SessionApprovalResult.NotFound;

            if (_activeSession is not null)
                return SessionApprovalResult.AlreadyActive;

            if (!Enum.IsDefined(permission) || (int)permission > (int)request.RequestedPermission)
                return SessionApprovalResult.PermissionEscalationDenied;

            _pending.Remove(requestId);
            _activeSession = new ApprovedSession(
                Guid.NewGuid(),
                request.DeviceName,
                request.DeviceId,
                permission,
                DateTimeOffset.UtcNow,
                SessionState.Active);
            return SessionApprovalResult.Accepted;
        }
    }

    public SessionApprovalResult Reject(Guid requestId)
    {
        lock (_sync)
            return _pending.Remove(requestId)
                ? SessionApprovalResult.Accepted
                : SessionApprovalResult.NotFound;
    }

    public bool PauseActiveSession()
    {
        lock (_sync)
        {
            if (_activeSession is null || _activeSession.State == SessionState.Paused)
                return false;

            _activeSession = _activeSession with { State = SessionState.Paused };
            return true;
        }
    }

    public bool ResumeActiveSession()
    {
        lock (_sync)
        {
            if (_activeSession is null || _activeSession.State == SessionState.Active)
                return false;

            _activeSession = _activeSession with { State = SessionState.Active };
            return true;
        }
    }

    public bool EndActiveSession()
    {
        lock (_sync)
        {
            if (_activeSession is null)
                return false;

            _activeSession = null;
            return true;
        }
    }

    public void ClearPendingRequests()
    {
        lock (_sync)
            _pending.Clear();
    }
}
