using Athenex.Whimclean.Identity.Keycloak.Administration;

namespace Athenex.Whimclean.Identity.Keycloak.Tests;

public sealed class OptionsValidationTests
{
    [Theory]
    [InlineData("keycloak:8080")]
    [InlineData("/realms/app")]
    [InlineData("ftp://keycloak/realms/app")]
    public void KeycloakOptions_RejectsAnAuthorityThatIsNotHttp(string authority)
    {
        var failure = new KeycloakOptions { Authority = authority, Audience = "api" }.Validate();

        Assert.Equal("Keycloak:Authority must be an absolute http or https URL.", failure);
    }

    [Fact]
    public void KeycloakOptions_RejectsAMetadataAddressThatIsNotHttp()
    {
        var failure = new KeycloakOptions
        {
            Authority = "https://auth.example.com/realms/app",
            Audience = "api",
            MetadataAddress = "keycloak:8080/realms/app/.well-known/openid-configuration"
        }.Validate();

        Assert.Equal("Keycloak:MetadataAddress must be an absolute http or https URL.", failure);
    }

    [Theory]
    [InlineData("keycloak:8080")]
    [InlineData("/keycloak")]
    public void KeycloakAdminOptions_RejectsABaseUrlThatIsNotHttp(string baseUrl)
    {
        Assert.Equal(
            "KeycloakAdmin:BaseUrl must be an absolute http or https URL.",
            Admin(options => options.BaseUrl = baseUrl).Validate());
    }

    [Theory]
    [InlineData("https://app.example.com/", true)]
    [InlineData("myapp://auth", true)]
    [InlineData("/welcome", false)]
    [InlineData("file:///welcome", false)]
    public void KeycloakAdminOptions_AcceptsAWebOrAppRedirectButNotAPath(string redirectUrl, bool valid)
    {
        var failure = Admin(options =>
        {
            options.PasswordSetupClientId = "web";
            options.PasswordSetupRedirectUrl = redirectUrl;
        }).Validate();

        Assert.Equal(valid, failure is null);
    }

    private static KeycloakAdminOptions Admin(Action<KeycloakAdminOptions> change)
    {
        var options = new KeycloakAdminOptions
        {
            BaseUrl = "http://keycloak:8080",
            Realm = "app",
            ClientId = "api",
            ClientSecret = "secret"
        };
        change(options);
        return options;
    }
}
