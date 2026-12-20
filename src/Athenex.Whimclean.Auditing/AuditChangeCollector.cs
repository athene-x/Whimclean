namespace Athenex.Whimclean.Auditing;

/// <summary>
/// Default scoped <see cref="IAuditChangeCollector" />. The audit behavior
/// opens a separate frame for each audited command, so every entry holds
/// only what was reported while its own command ran, even when one scope
/// sends several commands or a command is sent from a domain event
/// handler. Outside an audited command the members read and write a
/// frame of their own.
/// </summary>
public sealed class AuditChangeCollector : IAuditChangeCollector
{
    private readonly Stack<Frame> _frames = new([new Frame()]);

    private Frame Current => _frames.Peek();

    /// <inheritdoc />
    public IReadOnlyList<AuditChange> Changes => Current.Changes;

    /// <inheritdoc />
    public string? EntityReference => Current.EntityReference;

    /// <inheritdoc />
    public object? TenantId => Current.TenantId;

    /// <inheritdoc />
    public void Add(string field, object? oldValue, object? newValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);

        Current.Changes.Add(new AuditChange(field, oldValue, newValue));
    }

    /// <inheritdoc />
    public void SetEntityReference(string reference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);

        Current.EntityReference = reference;
    }

    /// <inheritdoc />
    public void SetTenantId(object tenantId)
    {
        ArgumentNullException.ThrowIfNull(tenantId);

        Current.TenantId = tenantId;
    }

    /// <summary>
    /// Starts an empty frame for one command; disposing the returned
    /// handle restores the frame that was current before.
    /// </summary>
    internal IDisposable BeginCommand()
    {
        var frame = new Frame();
        _frames.Push(frame);

        return new FrameHandle(this, frame);
    }

    private void End(Frame frame)
    {
        if (!_frames.Contains(frame))
        {
            return;
        }

        // Frames close in reverse order; popping down to this one also
        // closes any frame a nested command left open.
        while (!ReferenceEquals(_frames.Pop(), frame))
        {
        }
    }

    private sealed class Frame
    {
        public List<AuditChange> Changes { get; } = [];

        public string? EntityReference { get; set; }

        public object? TenantId { get; set; }
    }

    private sealed class FrameHandle(AuditChangeCollector owner, Frame frame) : IDisposable
    {
        public void Dispose() => owner.End(frame);
    }
}
