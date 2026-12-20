using System.Globalization;
using Athenex.Whimclean.Domain.Results;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Microsoft.Extensions.Logging;

namespace Athenex.Whimclean.Auditing.Tests;

public sealed class AuditCommandBehaviorTests
{
    [Fact]
    public async Task Handle_RecordsSuccessWithTheCreatedId()
    {
        var recorder = new RecordingRecorder();
        var behavior = new AuditCommandBehavior<CreateThingCommand, Result<Guid>>(recorder);
        var createdId = Guid.NewGuid();

        var response = await behavior.Handle(
            new CreateThingCommand("thing"),
            (_, _) => ValueTask.FromResult(Result<Guid>.Success(createdId)),
            CancellationToken.None);

        Assert.Equal(createdId, response.Value);
        var record = Assert.Single(recorder.Records);
        Assert.Equal(AuditResult.Success, record.Result);
        Assert.Null(record.ErrorCode);
        Assert.Equal(createdId.ToString(), record.CreatedId);
        Assert.Equal("Thing.Create", record.Descriptor.Action);
    }

    [Fact]
    public async Task Handle_RecordsAFailedResultWithItsErrorCode()
    {
        var recorder = new RecordingRecorder();
        var behavior = new AuditCommandBehavior<RenameThingCommand, Result>(recorder);

        var response = await behavior.Handle(
            new RenameThingCommand(Guid.NewGuid()),
            (_, _) => ValueTask.FromResult(Result.Failure(Error.NotFound("Thing.NotFound", "gone"))),
            CancellationToken.None);

        Assert.True(response.IsFailure);
        var record = Assert.Single(recorder.Records);
        Assert.Equal(AuditResult.Failed, record.Result);
        Assert.Equal("Thing.NotFound", record.ErrorCode);
        Assert.Null(record.CreatedId);
    }

    [Fact]
    public async Task Handle_RecordsAnExceptionAndRethrows()
    {
        var recorder = new RecordingRecorder();
        var behavior = new AuditCommandBehavior<RenameThingCommand, Result>(recorder);

        await Assert.ThrowsAsync<InvalidOperationException>(() => behavior.Handle(
            new RenameThingCommand(Guid.NewGuid()),
            (_, _) => throw new InvalidOperationException("boom"),
            CancellationToken.None).AsTask());

        var record = Assert.Single(recorder.Records);
        Assert.Equal(AuditResult.Failed, record.Result);
        Assert.Equal(nameof(InvalidOperationException), record.ErrorCode);
    }

    [Fact]
    public async Task Handle_IgnoresComplexResultValuesAsCreatedIds()
    {
        var recorder = new RecordingRecorder();
        var behavior = new AuditCommandBehavior<DescribeThingCommand, Result<ThingDto>>(recorder);

        await behavior.Handle(
            new DescribeThingCommand(),
            (_, _) => ValueTask.FromResult(Result<ThingDto>.Success(new ThingDto("x"))),
            CancellationToken.None);

        Assert.Null(Assert.Single(recorder.Records).CreatedId);
    }

    [Fact]
    public async Task Handle_KeepsTheChangesOfEachCommandInAScopeApart()
    {
        var collector = new AuditChangeCollector();
        var recorder = new SnapshotRecorder(collector);
        var behavior = new AuditCommandBehavior<RenameThingCommand, Result>(recorder, collector);

        await behavior.Handle(new RenameThingCommand(Guid.NewGuid()), (_, _) =>
        {
            collector.Add("a", 1, 2);
            collector.SetEntityReference("first");
            return ValueTask.FromResult(Result.Success());
        }, CancellationToken.None);
        await behavior.Handle(new RenameThingCommand(Guid.NewGuid()), (_, _) =>
        {
            collector.Add("b", 1, 2);
            return ValueTask.FromResult(Result.Success());
        }, CancellationToken.None);

        Assert.Collection(
            recorder.Records,
            record =>
            {
                Assert.Equal(["a"], record.Fields);
                Assert.Equal("first", record.EntityReference);
            },
            record =>
            {
                Assert.Equal(["b"], record.Fields);
                Assert.Null(record.EntityReference);
            });
        Assert.Empty(collector.Changes);
    }

    [Fact]
    public async Task Handle_CollectsANestedCommandInAFrameOfItsOwn()
    {
        var collector = new AuditChangeCollector();
        var recorder = new SnapshotRecorder(collector);
        var outer = new AuditCommandBehavior<RenameThingCommand, Result>(recorder, collector);
        var inner = new AuditCommandBehavior<CreateThingCommand, Result<Guid>>(recorder, collector);

        await outer.Handle(new RenameThingCommand(Guid.NewGuid()), async (_, _) =>
        {
            collector.Add("outer-before", 1, 2);
            await inner.Handle(new CreateThingCommand("x"), (_, _) =>
            {
                collector.Add("inner", 1, 2);
                return ValueTask.FromResult(Result<Guid>.Success(Guid.NewGuid()));
            }, CancellationToken.None);
            collector.Add("outer-after", 1, 2);
            return Result.Success();
        }, CancellationToken.None);

        Assert.Collection(
            recorder.Records,
            record =>
            {
                Assert.Equal("Thing.Create", record.Action);
                Assert.Equal(["inner"], record.Fields);
            },
            record =>
            {
                Assert.Equal("Thing.Rename", record.Action);
                Assert.Equal(["outer-before", "outer-after"], record.Fields);
            });
    }

    [Fact]
    public async Task Handle_ClosesTheFrameWhenTheCommandThrows()
    {
        var collector = new AuditChangeCollector();
        var behavior = new AuditCommandBehavior<RenameThingCommand, Result>(new SnapshotRecorder(collector), collector);

        await Assert.ThrowsAsync<InvalidOperationException>(() => behavior.Handle(
            new RenameThingCommand(Guid.NewGuid()),
            (_, _) =>
            {
                collector.Add("a", 1, 2);
                throw new InvalidOperationException("boom");
            },
            CancellationToken.None).AsTask());

        Assert.Empty(collector.Changes);
    }

    [Fact]
    public async Task Handle_RecordsADispatchFailureAfterTheCommitAsSuccessAndRethrows()
    {
        var collector = new AuditChangeCollector();
        var recorder = new SnapshotRecorder(collector);
        var behavior = new AuditCommandBehavior<RenameThingCommand, Result>(recorder, collector);

        await Assert.ThrowsAsync<DomainEventDispatchException>(() => behavior.Handle(
            new RenameThingCommand(Guid.NewGuid()),
            (_, _) =>
            {
                collector.Add("name", "old", "new");
                throw new DomainEventDispatchException([], new InvalidOperationException("handler"));
            },
            CancellationToken.None).AsTask());

        var record = Assert.Single(recorder.Records);
        Assert.Equal(AuditResult.Success, record.Result);
        Assert.Equal(nameof(DomainEventDispatchException), record.ErrorCode);
        Assert.Equal(["name"], record.Fields);
    }

    [Fact]
    public async Task Handle_KeepsTheCommandsExceptionWhenTheAuditWriteFailsToo()
    {
        var logger = new RecordingLogger<AuditCommandBehavior<RenameThingCommand, Result>>();
        var behavior = new AuditCommandBehavior<RenameThingCommand, Result>(
            new ThrowingRecorder(),
            new AuditChangeCollector(),
            logger);

        await Assert.ThrowsAsync<InvalidOperationException>(() => behavior.Handle(
            new RenameThingCommand(Guid.NewGuid()),
            (_, _) => throw new InvalidOperationException("boom"),
            CancellationToken.None).AsTask());

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<TimeoutException>(entry.Exception);
        Assert.Contains("Thing.Rename", entry.Message);
        Assert.Contains(nameof(InvalidOperationException), entry.Message);
    }

    [Fact]
    public async Task Handle_KeepsTheCommandsExceptionWithoutALogger()
    {
        var behavior = new AuditCommandBehavior<RenameThingCommand, Result>(new ThrowingRecorder());

        await Assert.ThrowsAsync<InvalidOperationException>(() => behavior.Handle(
            new RenameThingCommand(Guid.NewGuid()),
            (_, _) => throw new InvalidOperationException("boom"),
            CancellationToken.None).AsTask());
    }

    [Fact]
    public async Task Handle_ThrowsTheAuditWriteFailureAfterASuccessfulCommand()
    {
        var behavior = new AuditCommandBehavior<RenameThingCommand, Result>(
            new ThrowingRecorder(),
            new AuditChangeCollector());

        await Assert.ThrowsAsync<TimeoutException>(() => behavior.Handle(
            new RenameThingCommand(Guid.NewGuid()),
            (_, _) => ValueTask.FromResult(Result.Success()),
            CancellationToken.None).AsTask());
    }

    [Fact]
    public async Task Handle_FormatsANumericCreatedIdWithTheInvariantCulture()
    {
        var recorder = new RecordingRecorder();
        var behavior = new AuditCommandBehavior<MeasureThingCommand, Result<double>>(recorder);
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

        try
        {
            await behavior.Handle(
                new MeasureThingCommand(),
                (_, _) => ValueTask.FromResult(Result<double>.Success(1.5)),
                CancellationToken.None);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.Equal("1.5", Assert.Single(recorder.Records).CreatedId);
    }
}
