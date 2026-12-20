using Microsoft.Extensions.Logging;

namespace Athenex.Whimclean.Auditing;

internal static partial class AuditLogMessages
{
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Error,
        Message = "Writing the audit entry for {Action} failed while the command was failing with {CommandException}; the command's exception is rethrown.")]
    public static partial void AuditWriteFailed(
        this ILogger logger,
        Exception exception,
        string action,
        string commandException);
}
