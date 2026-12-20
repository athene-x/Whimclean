namespace Athenex.Whimclean.Domain.Results;

/// <summary>
/// Composition members for a result that is still being computed, so an
/// asynchronous chain reads the same as a synchronous one:
/// <c>await LoadAsync(id).Bind(Validate).MapAsync(SaveAsync)</c>. Each
/// member awaits the result and then applies the member of the same name
/// on <see cref="Result" /> or <see cref="Result{TValue}" />.
/// </summary>
public static class ResultTaskExtensions
{
    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result.Map{TValue}(Func{TValue})" />.
    /// </summary>
    /// <typeparam name="TValue">The produced value type.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="map">Produces the value; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="map" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result<TValue>> Map<TValue>(
        this Task<Result> result,
        Func<TValue> map)
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return (await result.ConfigureAwait(false)).Map(map);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result.Bind(Func{Result})" />.
    /// </summary>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="bind">The next operation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="bind" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result> Bind(
        this Task<Result> result,
        Func<Result> bind)
    {
        ArgumentNullException.ThrowIfNull(result);

        return (await result.ConfigureAwait(false)).Bind(bind);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result.Bind{TValue}(Func{Result{TValue}})" />.
    /// </summary>
    /// <typeparam name="TValue">The value type of the chained result.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="bind">The next operation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="bind" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result<TValue>> Bind<TValue>(
        this Task<Result> result,
        Func<Result<TValue>> bind)
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return (await result.ConfigureAwait(false)).Bind(bind);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result.MapAsync{TValue}(Func{Task{TValue}})" />.
    /// </summary>
    /// <typeparam name="TValue">The produced value type.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="map">Produces the value; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="map" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result<TValue>> MapAsync<TValue>(
        this Task<Result> result,
        Func<Task<TValue>> map)
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return await (await result.ConfigureAwait(false))
            .MapAsync(map)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result.BindAsync(Func{Task{Result}})" />.
    /// </summary>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="bind">The next operation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="bind" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result> BindAsync(
        this Task<Result> result,
        Func<Task<Result>> bind)
    {
        ArgumentNullException.ThrowIfNull(result);

        return await (await result.ConfigureAwait(false))
            .BindAsync(bind)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result.BindAsync{TValue}(Func{Task{Result{TValue}}})" />.
    /// </summary>
    /// <typeparam name="TValue">The value type of the chained result.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="bind">The next operation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="bind" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result<TValue>> BindAsync<TValue>(
        this Task<Result> result,
        Func<Task<Result<TValue>>> bind)
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return await (await result.ConfigureAwait(false))
            .BindAsync(bind)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result.Match{TResult}(Func{TResult}, Func{Error, TResult})" />.
    /// </summary>
    /// <typeparam name="TResult">The type both branches produce.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="onSuccess">Branch invoked on success; must not be null.</param>
    /// <param name="onFailure">Branch invoked on failure; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" />, <paramref name="onSuccess" /> or
    /// <paramref name="onFailure" /> is <see langword="null" />.
    /// </exception>
    public static async Task<TResult> Match<TResult>(
        this Task<Result> result,
        Func<TResult> onSuccess,
        Func<Error, TResult> onFailure)
    {
        ArgumentNullException.ThrowIfNull(result);

        return (await result.ConfigureAwait(false)).Match(onSuccess, onFailure);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result{TValue}.Map{TResult}(Func{TValue, TResult})" />.
    /// </summary>
    /// <typeparam name="TValue">The value type of the pending result.</typeparam>
    /// <typeparam name="TResult">The transformed value type.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="map">The transformation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="map" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result<TResult>> Map<TValue, TResult>(
        this Task<Result<TValue>> result,
        Func<TValue, TResult> map)
        where TValue : notnull
        where TResult : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return (await result.ConfigureAwait(false)).Map(map);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result{TValue}.Bind{TResult}(Func{TValue, Result{TResult}})" />.
    /// </summary>
    /// <typeparam name="TValue">The value type of the pending result.</typeparam>
    /// <typeparam name="TResult">The value type of the chained result.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="bind">The next operation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="bind" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result<TResult>> Bind<TValue, TResult>(
        this Task<Result<TValue>> result,
        Func<TValue, Result<TResult>> bind)
        where TValue : notnull
        where TResult : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return (await result.ConfigureAwait(false)).Bind(bind);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result{TValue}.Bind(Func{TValue, Result})" />.
    /// </summary>
    /// <typeparam name="TValue">The value type of the pending result.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="bind">The next operation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="bind" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result> Bind<TValue>(
        this Task<Result<TValue>> result,
        Func<TValue, Result> bind)
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return (await result.ConfigureAwait(false)).Bind(bind);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result{TValue}.MapAsync{TResult}(Func{TValue, Task{TResult}})" />.
    /// </summary>
    /// <typeparam name="TValue">The value type of the pending result.</typeparam>
    /// <typeparam name="TResult">The transformed value type.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="map">The transformation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="map" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result<TResult>> MapAsync<TValue, TResult>(
        this Task<Result<TValue>> result,
        Func<TValue, Task<TResult>> map)
        where TValue : notnull
        where TResult : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return await (await result.ConfigureAwait(false))
            .MapAsync(map)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result{TValue}.BindAsync{TResult}(Func{TValue, Task{Result{TResult}}})" />.
    /// </summary>
    /// <typeparam name="TValue">The value type of the pending result.</typeparam>
    /// <typeparam name="TResult">The value type of the chained result.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="bind">The next operation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="bind" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result<TResult>> BindAsync<TValue, TResult>(
        this Task<Result<TValue>> result,
        Func<TValue, Task<Result<TResult>>> bind)
        where TValue : notnull
        where TResult : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return await (await result.ConfigureAwait(false))
            .BindAsync(bind)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result{TValue}.BindAsync(Func{TValue, Task{Result}})" />.
    /// </summary>
    /// <typeparam name="TValue">The value type of the pending result.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="bind">The next operation; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" /> or <paramref name="bind" /> is
    /// <see langword="null" />.
    /// </exception>
    public static async Task<Result> BindAsync<TValue>(
        this Task<Result<TValue>> result,
        Func<TValue, Task<Result>> bind)
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return await (await result.ConfigureAwait(false))
            .BindAsync(bind)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Awaits <paramref name="result" />, then applies
    /// <see cref="Result{TValue}.Match{TResult}(Func{TValue, TResult}, Func{Error, TResult})" />.
    /// </summary>
    /// <typeparam name="TValue">The value type of the pending result.</typeparam>
    /// <typeparam name="TResult">The type both branches produce.</typeparam>
    /// <param name="result">The pending result; must not be null.</param>
    /// <param name="onSuccess">Branch invoked on success; must not be null.</param>
    /// <param name="onFailure">Branch invoked on failure; must not be null.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result" />, <paramref name="onSuccess" /> or
    /// <paramref name="onFailure" /> is <see langword="null" />.
    /// </exception>
    public static async Task<TResult> Match<TValue, TResult>(
        this Task<Result<TValue>> result,
        Func<TValue, TResult> onSuccess,
        Func<Error, TResult> onFailure)
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(result);

        return (await result.ConfigureAwait(false)).Match(onSuccess, onFailure);
    }
}
