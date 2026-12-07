using static OpenIddict.Abstractions.OpenIddictConstants;

namespace CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration.Identity;

/// <summary>
/// The OAuth 2.0 contract that API clients use (see API/RequestExamples/Authentication.http).
/// The values are unchanged from the former IdentityServer4 configuration.
/// </summary>
internal static class AuthorizationServerConfig
{
    public const string TokenEndpoint = "connect/token";

    public const string ApiResource = "myMeetingsAPI";

    public const string ApiScope = "all";

    public const string ClientId = "ro.client";

    // Sample credentials for the resource owner password client, as documented in the README.
    public const string ClientSecret = "secret";

    public static readonly string[] AllowedScopes = [ApiScope, Scopes.OpenId, Scopes.Profile];
}
