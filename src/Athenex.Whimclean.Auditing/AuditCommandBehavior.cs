using System.Globalization;
using System.Linq.Expressions;
using Athenex.Whimclean.Domain.Results;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Athenex.Whimclean.Auditing;

/// <summary>
/// Wraps every <see cref="IAuditedCommand" /> and records its outcome:
/// success, a failed <see cref="Result" /> with its error code, or an
/// exception with its type name (which is rethrown). A
/// <see cref="DomainEventDispatchException" /> means the commit succeeded
/// and only delivering its domain events failed, so it is recorded as
/// <see cref="AuditResult.Success" /> with the collected changes and the
/// exception type name as the error code, then rethrown. It must run outside
/// the unit-of-work behavior to see the committed outcome;
/// <c>AddAuditing</c> places it ahead of every pipeline behavior already
/// registered.
/// </summary>
/// <typeparam name="TMessage">Command being handled.</typeparam>
/// <typeparam name="TResponse">Handler response type.</typeparam>
public sealed class AuditCommandBehavior<TMessage, TResponse>
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IAuditedCommand, ICommand<TResponse>
{
    private static readonly Func<TResponse, string?> CreatedId = BuildCreatedIdAccessor();

    private readonly IAuditLogRecorder _recorder;
    private readonly AuditChangeCollector? _changes;
    private readonly ILogger _logger = NullLogger.Instance;

    /// <summary>
    /// Creates the behavior without a change collector: entries are
    /// recorded, but changes reported by earlier commands in the same
    /// scope are not kept apart.
    /// </summary>
    public AuditCommandBehavior(IAuditLogRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(recorder);

        _recorder = recorder;
    }

    /// <summary>
    /// Creates the behavior. When <paramref name="changes" /> is the
    /// default <see cref="AuditChangeCollector" />, each command collects
    /// its changes in a frame of its own. <paramref name="logger" />
    /// receives audit writes that fail while the command itself is
    /// failing; without one they are dropped.
    /// </summary>
    public AuditCommandBehavior(
        IAuditLogRecorder recorder,
        IAuditChangeCollector changes,
        ILogger<AuditCommandBehavior<TMessage, TResponse>>? logger = null)
        : this(recorder)
    {
        ArgumentNullException.ThrowIfNull(changes);

        _changes = changes as AuditChangeCollector;
        _logger = logger ?? (ILogger)NullLogger.Instance;
    }

    /// <summary>
    /// Runs the rest of the pipeline, then writes the entry. The write
    /// is not cancellable: an outcome that happened must be recorded.
    /// When the command throws and the write fails too, the command's
    /// exception is rethrown and the write failure is logged; when the
    /// command succeeds and the write fails, the write failure is thrown.
    /// </summary>
    public async ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken)
    {
        var descriptor = message.Describe();
        using var frame = _changes?.BeginCommand();
        TResponse response;

        try
        {
            response = await next(message, cancellationToken);
        }
        catch (DomainEventDispatchException exception)
        {
            // The data is already committed; only event delivery failed.
            await RecordKeepingTheExceptionAsync(descriptor, AuditResult.Success, exception);
            throw;
        }
        catch (Exception exception)
        {
            await RecordKeepingTheExceptionAsync(descriptor, AuditResult.Failed, exception);
            throw;
        }

        if (response is Result { IsFailure: true } failure)
        {
            await _recorder.RecordAsync(
                descriptor,
                AuditResult.Failed,
                failure.Error.Code,
                createdId: null,
                CancellationToken.None);
        }
        else
        {
            await _recorder.RecordAsync(
                descriptor,
                AuditResult.Success,
                errorCode: null,
                CreatedId(response),
                CancellationToken.None);
        }

        return response;
    }

    /// <summary>
    /// Records the outcome of a command that threw. A failing write is
    /// logged instead of thrown, so the caller still sees the command's own
    /// exception and maps it to the right response.
    /// </summary>
    private async ValueTask RecordKeepingTheExceptionAsync(
        AuditDescriptor descriptor,
        AuditResult result,
        Exception exception)
    {
        try
        {
            await _recorder.RecordAsync(
                descriptor,
                result,
                exception.GetType().Name,
                createdId: null,
                CancellationToken.None);
        }
        catch (Exception auditException)
        {
            _logger.AuditWriteFailed(auditException, descriptor.Action, exception.GetType().Name);
        }
    }

    private static Func<TResponse, string?> BuildCreatedIdAccessor()
    {
        var type = typeof(TResponse);

        if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(Result<>))
        {
            return _ => null;
        }

        var valueType = type.GetGenericArguments()[0];

        if (!valueType.IsPrimitive && valueType != typeof(Guid) && valueType != typeof(string))
        {
            return _ => null;
        }

        // Compile the Value read once per closed type instead of reflecting
        // on every command.
        var response = Expression.Parameter(type, "response");
        var readValue = Expression.Lambda<Func<TResponse, object?>>(
            Expression.Convert(
                Expression.Property(response, nameof(Result<object>.Value)),
                typeof(object)),
            response).Compile();

        return response => response is Result { IsSuccess: true }
            ? Format(readValue(response))
            : null;
    }

    // Invariant, so a number reads the same whatever the server culture.
    private static string? Format(object? value) =>
        value is IFormattable formattable
            ? formattable.ToString(null, CultureInfo.InvariantCulture)
            : value?.ToString();
}
