using System.Net;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using Athenex.Whimclean.Api.AspNetCore;
using Athenex.Whimclean.Api.AspNetCore.Errors;
using FastEndpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Athenex.Whimclean.Api.FastEndpoints.Tests;

public sealed class SecretEndpoint : EndpointWithoutRequest<string>
{
    public override void Configure() => Get("secret");

    public override Task HandleAsync(CancellationToken ct) => Send.OkAsync("ok", ct);
}

public sealed class ErrorHandlingPipelineTests
{
    [Fact]
    public async Task UseApiErrorHandling_BeforeAuthentication_GivesAChallengeTheErrorBody()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services
            .AddAuthentication(NoUserAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, NoUserAuthenticationHandler>(
                NoUserAuthenticationHandler.SchemeName,
                _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddFastEndpointsApi();
        var app = builder.Build();
        app.UseApiErrorHandling();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseFastEndpointsApi();
        await app.StartAsync();

        try
        {
            using var client = new HttpClient
            {
                BaseAddress = new Uri(app.Services
                    .GetRequiredService<IServer>()
                    .Features.Get<IServerAddressesFeature>()!
                    .Addresses.First())
            };

            var response = await client.GetAsync("api/v1/secret");

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
            Assert.Equal("Authentication.Unauthorized", Assert.IsType<ApiErrorResponse>(error).Code);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private sealed class NoUserAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "Test";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(AuthenticateResult.NoResult());
    }
}
