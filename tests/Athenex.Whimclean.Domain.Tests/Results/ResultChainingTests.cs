using Athenex.Whimclean.Domain.Results;

namespace Athenex.Whimclean.Domain.Tests.Results;

public sealed class ResultChainingTests
{
    private static readonly Error TestError =
        Error.Failure("Test.Failure", "Operation failed.");

    private static readonly Error OtherError =
        Error.Conflict("Test.Conflict", "Already exists.");

    [Fact]
    public void Map_OnSuccessfulResult_ProducesValue()
    {
        var result = Result.Success().Map(() => 42);

        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void Map_OnFailedResult_SkipsMapAndKeepsError()
    {
        var called = false;

        var result = Result.Failure(TestError).Map(() =>
        {
            called = true;
            return 42;
        });

        Assert.False(called);
        Assert.Equal(TestError, result.Error);
    }

    [Fact]
    public void Bind_OnSuccessfulResult_ReturnsNextResult()
    {
        Assert.Equal(OtherError, Result.Success().Bind(() => Result.Failure(OtherError)).Error);
        Assert.Equal("next", Result.Success().Bind(() => Result<string>.Success("next")).Value);
    }

    [Fact]
    public void Bind_OnFailedResult_SkipsBinderAndKeepsError()
    {
        var called = false;
        var failed = Result.Failure(TestError);

        var untyped = failed.Bind(() =>
        {
            called = true;
            return Result.Success();
        });
        var typed = failed.Bind(() =>
        {
            called = true;
            return Result<int>.Success(1);
        });

        Assert.False(called);
        Assert.Same(failed, untyped);
        Assert.Equal(TestError, typed.Error);
    }

    [Fact]
    public void TypedBind_ToUntypedResult_PassesValueOrError()
    {
        int? seen = null;

        var success = Result<int>.Success(5).Bind(value =>
        {
            seen = value;
            return Result.Success();
        });
        var failure = Result<int>.Failure(TestError).Bind(_ => Result.Success());

        Assert.Equal(5, seen);
        Assert.True(success.IsSuccess);
        Assert.IsNotType<Result<int>>(failure);
        Assert.Equal(TestError, failure.Error);
    }

    [Fact]
    public void TypedBind_OverloadResolution_PicksTheTypedOverloadWhenItCan()
    {
        var start = Result<int>.Success(5);

        // A lambda returning Result<T> keeps the value type.
        Result<string> fromLambda = start.Bind(value => Result<string>.Success(value.ToString()));

        // A method group returning Result<T> keeps the value type.
        Result<string> fromMethodGroup = start.Bind(Describe);

        // A lambda returning an Error binds to the untyped overload.
        Result fromError = start.Bind(_ => OtherError);

        Assert.Equal("5", fromLambda.Value);
        Assert.Equal("5", fromMethodGroup.Value);
        Assert.Equal(OtherError, fromError.Error);
    }

    [Fact]
    public void ParameterlessSteps_OnTypedResult_IgnoreTheValue()
    {
        var start = Result<int>.Success(5);

        Result<string> mapped = start.Map(() => "replaced");
        Result bound = start.Bind(() => Result.Success());

        Assert.Equal("replaced", mapped.Value);
        Assert.True(bound.IsSuccess);
        Assert.IsNotType<Result<int>>(bound);
    }

    [Fact]
    public async Task AsyncForms_OnSuccess_AwaitTheNextStep()
    {
        var mapped = await Result.Success().MapAsync(() => Task.FromResult(1));
        var bound = await Result.Success().BindAsync(() => Task.FromResult(Result.Failure(OtherError)));
        var boundTyped = await Result.Success().BindAsync(() => Task.FromResult(Result<int>.Success(2)));
        var typedMapped = await Result<int>.Success(3).MapAsync(value => Task.FromResult(value * 2));
        var typedBound = await Result<int>.Success(3).BindAsync(value => Task.FromResult(Result<string>.Success($"{value}")));
        var typedToUntyped = await Result<int>.Success(3).BindAsync(_ => Task.FromResult(Result.Failure(OtherError)));

        Assert.Equal(1, mapped.Value);
        Assert.Equal(OtherError, bound.Error);
        Assert.Equal(2, boundTyped.Value);
        Assert.Equal(6, typedMapped.Value);
        Assert.Equal("3", typedBound.Value);
        Assert.Equal(OtherError, typedToUntyped.Error);
    }

    [Fact]
    public async Task AsyncForms_OnFailure_NeverInvokeTheNextStep()
    {
        var untyped = Result.Failure(TestError);
        var typed = Result<int>.Failure(TestError);

        Assert.Equal(TestError, (await untyped.MapAsync<int>(Unreachable<int>)).Error);
        Assert.Equal(TestError, (await untyped.BindAsync(Unreachable<Result>)).Error);
        Assert.Equal(TestError, (await untyped.BindAsync(Unreachable<Result<int>>)).Error);
        Assert.Equal(TestError, (await typed.MapAsync(_ => Unreachable<int>())).Error);
        Assert.Equal(TestError, (await typed.BindAsync(_ => Unreachable<Result<int>>())).Error);
        Assert.Equal(TestError, (await typed.BindAsync(_ => Unreachable<Result>())).Error);
    }

    [Fact]
    public async Task TaskExtensions_ChainFromAPendingResult()
    {
        var message = await LoadAsync(4)
            .Bind(value => value > 0 ? Result<int>.Success(value) : OtherError)
            .Map(value => value * 10)
            .MapAsync(value => Task.FromResult($"saved {value}"))
            .Match(saved => saved, error => error.Code);

        var untyped = await Task.FromResult(Result.Success())
            .Bind(() => Result.Success())
            .BindAsync(() => Task.FromResult(Result<int>.Success(7)))
            .Bind(_ => Result.Failure(OtherError))
            .Match(() => "ok", error => error.Code);

        Assert.Equal("saved 40", message);
        Assert.Equal(OtherError.Code, untyped);
    }

    [Fact]
    public async Task TaskExtensions_CoverEveryShape()
    {
        var mapped = await Task.FromResult(Result.Success()).Map(() => 1);
        var boundTyped = await Task.FromResult(Result.Success()).Bind(() => Result<int>.Success(2));
        var mappedAsync = await Task.FromResult(Result.Success()).MapAsync(() => Task.FromResult(3));
        var boundAsync = await Task.FromResult(Result.Success())
            .BindAsync(() => Task.FromResult(Result.Failure(OtherError)));
        var typedBoundAsync = await LoadAsync(4)
            .BindAsync(value => Task.FromResult(Result<string>.Success($"{value}")));
        var typedToUntypedAsync = await LoadAsync(4)
            .BindAsync(_ => Task.FromResult(Result.Failure(OtherError)));

        Assert.Equal(1, mapped.Value);
        Assert.Equal(2, boundTyped.Value);
        Assert.Equal(3, mappedAsync.Value);
        Assert.Equal(OtherError, boundAsync.Error);
        Assert.Equal("4", typedBoundAsync.Value);
        Assert.Equal(OtherError, typedToUntypedAsync.Error);
    }

    [Fact]
    public async Task TaskExtensions_OnFailure_StopTheChain()
    {
        var called = false;

        var result = await LoadAsync(-1)
            .Bind(_ => Result<int>.Failure(OtherError))
            .Map(value =>
            {
                called = true;
                return value;
            });

        Assert.False(called);
        Assert.Equal(TestError, result.Error);
    }

    [Fact]
    public async Task TaskExtensions_WithNullTask_ThrowArgumentNullException()
    {
        Task<Result> missing = null!;

        await Assert.ThrowsAsync<ArgumentNullException>(() => missing.Bind(() => Result.Success()));
    }

    private static Result<string> Describe(int value) => Result<string>.Success(value.ToString());

    private static Task<Result<int>> LoadAsync(int value) =>
        Task.FromResult(value < 0 ? Result<int>.Failure(TestError) : Result<int>.Success(value));

    private static Task<T> Unreachable<T>() =>
        throw new InvalidOperationException("The next step must not run after a failure.");
}
