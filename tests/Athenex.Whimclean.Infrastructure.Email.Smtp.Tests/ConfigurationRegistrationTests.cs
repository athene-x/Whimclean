using Athenex.Whimclean.Application.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Athenex.Whimclean.Infrastructure.Email.Smtp.Tests;

public sealed class ConfigurationRegistrationTests
{
    [Fact]
    public void AddSmtpEmailSender_BindsTheEmailSection()
    {
        using var host = BuildHost(
            services => services.AddSmtpEmailSender(Configuration(
                ("Email:Host", "smtp.example.com"),
                ("Email:Port", "2525"),
                ("Email:From", "noreply@example.com"))));

        var options = host.Services.GetRequiredService<IOptions<SmtpEmailOptions>>().Value;

        Assert.Equal("smtp.example.com", options.Host);
        Assert.Equal(2525, options.Port);
        Assert.Equal("noreply@example.com", options.From);

        using var scope = host.Services.CreateScope();
        Assert.IsType<SmtpEmailSender>(scope.ServiceProvider.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public void AddSmtpEmailSender_BindsANamedSection()
    {
        using var host = BuildHost(
            services => services.AddSmtpEmailSender(
                Configuration(
                    ("Mail:Host", "smtp.internal"),
                    ("Mail:From", "ops@example.com")),
                "Mail"));

        var options = host.Services.GetRequiredService<IOptions<SmtpEmailOptions>>().Value;

        Assert.Equal("smtp.internal", options.Host);
    }

    [Fact]
    public async Task AddSmtpEmailSender_FailsWhenTheHostStartsWithInvalidSettings()
    {
        using var host = BuildHost(
            services => services.AddSmtpEmailSender(Configuration(
                ("Email:From", "noreply@example.com"))));

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync());

        Assert.Contains("Email:Host is required.", exception.Message);
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(
                pair => pair.Key,
                pair => (string?)pair.Value))
            .Build();

    private static IHost BuildHost(Action<IServiceCollection> configure)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        configure(builder.Services);

        return builder.Build();
    }
}
