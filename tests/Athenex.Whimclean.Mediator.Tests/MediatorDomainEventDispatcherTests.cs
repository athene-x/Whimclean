using Mediator;
using Xunit;

namespace Athenex.Whimclean.Mediator.Tests;

public sealed class MediatorDomainEventDispatcherTests
{
    private readonly RecordingPublisher _publisher = new();

    [Fact]
    public async Task DispatchAsync_WrapsEventInNotification()
    {
        var dispatcher = new MediatorDomainEventDispatcher(_publisher);
        var domainEvent = new TestEvent();

        await dispatcher.DispatchAsync(domainEvent);

        var notification = Assert.IsType<DomainEventNotification>(
            Assert.Single(_publisher.Published));
        Assert.Same(domainEvent, notification.DomainEvent);
    }

    [Fact]
    public async Task DispatchAsync_NullEvent_Throws()
    {
        var dispatcher = new MediatorDomainEventDispatcher(_publisher);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            dispatcher.DispatchAsync(null!));
    }

    [Fact]
    public async Task DispatchAsync_MissingHandler_IsNoOp()
    {
        _publisher.ThrowMissingHandlerForNotification = true;
        var dispatcher = new MediatorDomainEventDispatcher(_publisher);

        await dispatcher.DispatchAsync(new TestEvent());
    }

    [Fact]
    public async Task DispatchAsync_MissingHandlerForAnotherMessage_Propagates()
    {
        // A handler that sends a message nobody handles fails; that
        // failure must not pass for the event having no handler.
        _publisher.ExceptionToThrow =
            new MissingMessageHandlerException(new TestCommand());
        var dispatcher = new MediatorDomainEventDispatcher(_publisher);

        await Assert.ThrowsAsync<MissingMessageHandlerException>(() =>
            dispatcher.DispatchAsync(new TestEvent()));
    }

    [Fact]
    public async Task DispatchAsync_HandlerFailure_Propagates()
    {
        _publisher.ExceptionToThrow =
            new InvalidOperationException("handler failed");
        var dispatcher = new MediatorDomainEventDispatcher(_publisher);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dispatcher.DispatchAsync(new TestEvent()));
    }
}
