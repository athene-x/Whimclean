namespace Athenex.Whimclean.Auditing;

/// <summary>Outcome of an audited command.</summary>
public enum AuditResult
{
    /// <summary>
    /// The command's changes were committed. An error code alongside it
    /// means the commit succeeded but delivering its domain events failed.
    /// </summary>
    Success = 0,

    /// <summary>
    /// The command returned a failed result or threw; its changes were
    /// not committed.
    /// </summary>
    Failed = 1
}
