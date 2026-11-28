namespace ClusterJAM.Desktop.Business.Authentication;

public enum SessionEndReason
{
    None,
    ManualLogout,
    SessionExpired,
    IdleTimeout,
    RoleRestricted
}
