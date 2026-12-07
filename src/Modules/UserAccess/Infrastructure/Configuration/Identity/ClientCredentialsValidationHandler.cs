using System.Security.Cryptography;
using System.Text;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration.Identity;

/// <summary>
/// Authenticates the client of a token request. The server runs without client stores
/// (degraded mode), so the single known client is checked here.
/// </summary>
internal sealed class ClientCredentialsValidationHandler : IOpenIddictServerHandler<ValidateTokenRequestContext>
{
    private readonly byte[] _expectedSecret;

    public ClientCredentialsValidationHandler(ClientSecret clientSecret)
    {
        _expectedSecret = Encoding.UTF8.GetBytes(clientSecret.Value);
    }

    public ValueTask HandleAsync(ValidateTokenRequestContext context)
    {
        var secret = Encoding.UTF8.GetBytes(context.ClientSecret ?? string.Empty);

        if (!string.Equals(context.ClientId, AuthorizationServerConfig.ClientId, StringComparison.Ordinal) ||
            !CryptographicOperations.FixedTimeEquals(secret, _expectedSecret))
        {
            context.Reject(Errors.InvalidClient, "The client credentials are invalid.");
        }

        return default;
    }
}
