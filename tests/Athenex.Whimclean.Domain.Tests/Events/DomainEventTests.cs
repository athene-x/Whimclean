using Athenex.Whimclean.Domain.Events;

namespace Athenex.Whimclean.Domain.Tests.Events;

public sealed class DomainEventTests
{
    [Fact]
    public void NewEvents_GetDistinctVersion7EventIds()
    {
        var first = new TestDomainEvent("payload");
        var second = new TestDomainEvent("payload");

        Assert.NotEqual(first.EventId, second.EventId);
        Assert.Equal(7, first.EventId.Version);
    }

    [Fact]
    public void Events_WithSamePayload_AreDistinctOccurrences()
    {
        var first = new TestDomainEvent("payload");
        var second = new TestDomainEvent("payload");

        Assert.NotEqual(first, second);
        Assert.Equal(first, second with { EventId = first.EventId });
    }

    private sealed record TestDomainEvent(string Name) : DomainEvent;
}
