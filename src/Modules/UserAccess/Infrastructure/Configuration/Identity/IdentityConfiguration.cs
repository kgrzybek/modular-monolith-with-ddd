using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Validation.AspNetCore;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration.Identity;

public static class IdentityConfiguration
{
    /// <summary>
    /// The authentication scheme that validates the bearer access tokens issued by this API.
    /// </summary>
    public const string AuthenticationScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;

    /// <summary>
    /// Registers the OAuth 2.0 token endpoint (POST /connect/token, resource owner password grant)
    /// and the validation of the access tokens it issues.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="requireHttps">Whether the token endpoint rejects requests that are not made over HTTPS.</param>
    /// <param name="clientSecret">The secret of the <c>ro.client</c> client, from configuration (Identity:ClientSecret).</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection ConfigureIdentityService(this IServiceCollection services, bool requireHttps, string clientSecret)
    {
        if (string.IsNullOrWhiteSpace(clientSecret))
        {
            throw new ArgumentException("The client secret must not be empty.", nameof(clientSecret));
        }

        services.AddSingleton(new ClientSecret(clientSecret));

        services.AddOpenIddict()
            .AddServer(options =>
            {
                options.SetTokenEndpointUris(AuthorizationServerConfig.TokenEndpoint);
                options.AllowPasswordFlow();
                options.RegisterScopes(AuthorizationServerConfig.AllowedScopes);

                // No OpenIddict stores: the client is fixed and no tokens are persisted (there are no refresh tokens).
                options.EnableDegradedMode();
                options.DisableTokenStorage();
                options.AddEventHandler<ValidateTokenRequestContext>(handler =>
                    handler.UseScopedHandler<ClientCredentialsValidationHandler>());
                options.AddEventHandler<HandleTokenRequestContext>(handler =>
                    handler.UseScopedHandler<PasswordGrantHandler>());

                // Keys are generated at startup, like IdentityServer4's developer signing credential:
                // tokens do not survive a restart. Production deployments should configure persistent keys.
                options.AddEphemeralEncryptionKey();
                options.AddEphemeralSigningKey();

                // Issue plain signed JWTs, as IdentityServer4 did, rather than encrypted ones.
                options.DisableAccessTokenEncryption();

                var aspNetCore = options.UseAspNetCore();
                if (!requireHttps)
                {
                    aspNetCore.DisableTransportSecurityRequirement();
                }
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.AddAudiences(AuthorizationServerConfig.ApiResource);
                options.UseAspNetCore();
            });

        services.AddAuthentication(AuthenticationScheme);

        return services;
    }
}
