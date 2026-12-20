using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Athenex.Whimclean.Identity.Keycloak.Tests;

public sealed class AccessTokenTypeTests
{
    [Theory]
    [InlineData("Bearer", true)]
    [InlineData(null, true)]
    [InlineData("ID", false)]
    [InlineData("Refresh", false)]
    public async Task AddKeycloakAuthentication_AcceptsOnlyAccessTokens(string? type, bool accepted)
    {
        var context = await ValidateAsync(type, new KeycloakOptions());

        Assert.Equal(accepted, context.Result?.Failure is null);
    }

    [Fact]
    public async Task AddKeycloakAuthentication_WithTheCheckOff_AcceptsAnIdToken()
    {
        var context = await ValidateAsync("ID", new KeycloakOptions { RequireAccessTokenType = false });

        Assert.Null(context.Result?.Failure);
    }

    [Fact]
    public async Task AddKeycloakAuthentication_KeepsEventsTheApplicationSets()
    {
        var called = false;

        var context = await ValidateAsync(
            "Bearer",
            new KeycloakOptions(),
            services => services.Configure<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme,
                jwt => jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = _ =>
                    {
                        called = true;
                        return Task.CompletedTask;
                    }
                }));

        Assert.True(called);
        Assert.Null(context.Result?.Failure);
    }

    private static async Task<TokenValidatedContext> ValidateAsync(
        string? type,
        KeycloakOptions options,
        Action<IServiceCollection>? configure = null)
    {
        options.Authority = "https://auth.example.com/realms/app";
        options.Audience = "app-api";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKeycloakAuthentication(options);
        configure?.Invoke(services);
        using var provider = services.BuildServiceProvider();
        var jwt = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        Claim[] claims = type is null ? [new Claim("sub", "u1")] : [new Claim("sub", "u1"), new Claim("typ", type)];
        var context = new TokenValidatedContext(
            new DefaultHttpContext(),
            new AuthenticationScheme(JwtBearerDefaults.AuthenticationScheme, null, typeof(JwtBearerHandler)),
            jwt)
        {
            Principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"))
        };

        await jwt.Events.OnTokenValidated(context);

        return context;
    }
}
