using System.Text;

namespace Athenex.Whimclean.Auditing.Tests;

public sealed class AuditLogTests
{
    [Fact]
    public void Create_TrimsAndTruncatesText()
    {
        var entry = AuditLog<Guid, Guid>.Create(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            new AuditActor<Guid>(null, "  " + new string('a', 300), AuditActorType.Service),
            "  Tenant.Create  ",
            new AuditTarget<Guid>("Tenant", EntityReference: new string('r', 400)),
            AuditResult.Success,
            request: new AuditRequestInfo(UserAgent: new string('u', 600)));

        Assert.Equal(AuditLog<Guid, Guid>.MaximumActorNameLength, entry.ActorName.Length);
        Assert.Equal("Tenant.Create", entry.Action);
        Assert.Equal(AuditLog<Guid, Guid>.MaximumEntityReferenceLength, entry.EntityReference!.Length);
        Assert.Equal(AuditLog<Guid, Guid>.MaximumUserAgentLength, entry.UserAgent!.Length);
        Assert.Null(entry.CorrelationId);
        Assert.Null(entry.EntityId);
    }

    [Fact]
    public void Create_UsesAnonymousForABlankActorName()
    {
        var entry = AuditLog<Guid, Guid>.Create(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            new AuditActor<Guid>(null, " ", AuditActorType.User),
            "A",
            new AuditTarget<Guid>("T"),
            AuditResult.Failed,
            errorCode: "X");

        Assert.Equal(AuditActor<Guid>.AnonymousName, entry.ActorName);
        Assert.Equal("X", entry.ErrorCode);
    }

    [Fact]
    public void Create_RejectsBlankActionOrEntityType()
    {
        Assert.Throws<ArgumentException>(() => AuditLog<Guid, Guid>.Create(
            Guid.NewGuid(), DateTimeOffset.UtcNow, AuditActor<Guid>.System, " ", new AuditTarget<Guid>("T"), AuditResult.Success));
        Assert.Throws<ArgumentException>(() => AuditLog<Guid, Guid>.Create(
            Guid.NewGuid(), DateTimeOffset.UtcNow, AuditActor<Guid>.System, "A", new AuditTarget<Guid>(" "), AuditResult.Success));
    }

    [Fact]
    public void Create_NeverTruncatesBetweenTheHalvesOfASurrogatePair()
    {
        // The emoji takes two chars; the limit falls between them.
        var reason = new string('a', AuditLog<Guid, Guid>.MaximumReasonLength - 1) + "\U0001F600";

        var entry = AuditLog<Guid, Guid>.Create(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            AuditActor<Guid>.System,
            "A",
            new AuditTarget<Guid>("T"),
            AuditResult.Success,
            reason: reason);

        Assert.Equal(new string('a', AuditLog<Guid, Guid>.MaximumReasonLength - 1), entry.Reason);
        // A strict encoder, like Npgsql's, accepts the stored value.
        _ = new UTF8Encoding(false, throwOnInvalidBytes: true).GetBytes(entry.Reason!);
    }

    [Fact]
    public void Create_KeepsASurrogatePairThatFitsWhole()
    {
        var reason = new string('a', AuditLog<Guid, Guid>.MaximumReasonLength - 2) + "\U0001F600" + "tail";

        var entry = AuditLog<Guid, Guid>.Create(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            AuditActor<Guid>.System,
            "A",
            new AuditTarget<Guid>("T"),
            AuditResult.Success,
            reason: reason);

        Assert.Equal(AuditLog<Guid, Guid>.MaximumReasonLength, entry.Reason!.Length);
        Assert.EndsWith("\U0001F600", entry.Reason);
    }
}
