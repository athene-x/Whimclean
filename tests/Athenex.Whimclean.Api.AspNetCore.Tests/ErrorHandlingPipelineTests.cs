using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Athenex.Whimclean.Api.AspNetCore.Errors;
using Athenex.Whimclean.Api.AspNetCore.Operations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Athenex.Whimclean.Api.AspNetCore.Tests;

// Runs a real host, so the implicit routing WebApplication adds is in place
// and the middleware order matches an application's.
public sealed class ErrorHandlingPipelineTests
{
    [Fact]
    public async Task UseApiErrorHandling_BeforeAuthentication_GivesAChallengeTheErrorBody()
    {
        await using var host = await StartAsync(app =>
        {
            app.UseApiErrorHandling();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseMinimalApi(openApiRoutePattern: null);
            app.MapGet("secret", () => "ok").RequireAuthorization();
        });

        var response = await host.Client.GetAsync("secret");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("Authentication.Unauthorized", Assert.IsType<ApiErrorResponse>(error).Code);
    }

    [Fact]
    public async Task UseApiErrorHandling_BeforeAuthentication_GivesAForbiddenResponseTheErrorBody()
    {
        await using var host = await StartAsync(app =>
        {
            app.UseApiErrorHandling();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseMinimalApi(openApiRoutePattern: null);
            app.MapGet("admin", () => "ok").RequireAuthorization(policy => policy.RequireRole("admin"));
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "admin");
        request.Headers.Add(TestAuthenticationHandler.UserHeader, "alice");
        var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("Authorization.Forbidden", Assert.IsType<ApiErrorResponse>(error).Code);
    }

    [Fact]
    public async Task UseApiErrorHandling_First_MapsAnExceptionFromLaterMiddleware()
    {
        await using var host = await StartAsync(app =>
        {
            app.UseApiErrorHandling();
            app.UseAuthentication();
            app.Use((HttpContext _, RequestDelegate _) => throw new InvalidOperationException("lookup failed"));
            app.UseMinimalApi(openApiRoutePattern: null);
            app.MapGet("orders", () => "ok");
        });

        var response = await host.Client.GetAsync("orders");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("Server.UnexpectedError", Assert.IsType<ApiErrorResponse>(error).Code);
    }

    [Fact]
    public async Task MalformedJsonBody_InDevelopment_AnswersBadRequest()
    {
        await using var host = await StartAsync(
            app =>
            {
                app.UseApiErrorHandling();
                app.UseMinimalApi(openApiRoutePattern: null);
                app.MapPost("orders", (CreateOrder order) => order.Name);
            },
            Environments.Development);

        using var content = new StringContent("{", System.Text.Encoding.UTF8, "application/json");
        var response = await host.Client.PostAsync("orders", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("Request.Invalid", Assert.IsType<ApiErrorResponse>(error).Code);
    }

    [Fact]
    public async Task WrongContentType_AnswersUnsupportedMediaTypeWithTheErrorBody()
    {
        await using var host = await StartAsync(app =>
        {
            app.UseApiErrorHandling();
            app.UseMinimalApi(openApiRoutePattern: null);
            app.MapPost("orders", (CreateOrder order) => order.Name);
        });

        using var content = new StringContent("name=a", System.Text.Encoding.UTF8, "text/plain");
        var response = await host.Client.PostAsync("orders", content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("Request.UnsupportedMediaType", Assert.IsType<ApiErrorResponse>(error).Code);
    }

    [Fact]
    public async Task RejectedByTheRateLimiter_AnswersWithRetryAfterAndTheErrorBody()
    {
        await using var host = await StartAsync(
            app =>
            {
                app.UseApiErrorHandling();
                app.UseRateLimiter();
                app.UseMinimalApi(openApiRoutePattern: null);
                app.MapGet("orders", () => "ok");
            },
            configureServices: services => services.AddRequestRateLimiting(
                new RequestRateLimitOptions { PermitLimit = 1, WindowSeconds = 60 }));

        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("orders")).StatusCode);
        var response = await host.Client.GetAsync("orders");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        var retryAfter = Assert.IsType<TimeSpan>(response.Headers.RetryAfter?.Delta);
        Assert.InRange(retryAfter.TotalSeconds, 1, 60);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("Request.RateLimited", Assert.IsType<ApiErrorResponse>(error).Code);
    }

    private static async Task<RunningHost> StartAsync(
        Action<WebApplication> configure,
        string environment = "Production",
        Action<IServiceCollection>? configureServices = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddMinimalApi();
        builder.Services
            .AddAuthentication(TestAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                TestAuthenticationHandler.SchemeName,
                _ => { });
        builder.Services.AddAuthorization();
        configureServices?.Invoke(builder.Services);

        var app = builder.Build();
        configure(app);
        await app.StartAsync();

        var address = app.Services
            .GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.First();

        return new RunningHost(app, new HttpClient { BaseAddress = new Uri(address) });
    }

    private sealed record CreateOrder(string Name);

    private sealed class RunningHost(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "Test";
        public const string UserHeader = "X-Test-User";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(UserHeader, out var user))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, user.ToString())], SchemeName);

            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }
}
