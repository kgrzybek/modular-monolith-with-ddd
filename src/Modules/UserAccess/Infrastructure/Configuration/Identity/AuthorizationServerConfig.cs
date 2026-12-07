using static OpenIddict.Abstractions.OpenIddictConstants;

namespace CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration.Identity;

/// <summary>
/// The OAuth 2.0 contract that API clients use (see API/RequestExamples/Authentication.http).
/// The values are unchanged from the former IdentityServer4 configuration; the client secret is configured.
/// </summary>
internal static class AuthorizationServerConfig
{
    public const string TokenEndpoint = "connect/token";

    public const string ApiResource = "myMeetingsAPI";

    public const string ApiScope = "all";

    // The client's secret comes from configuration (Identity:ClientSecret), see ConfigureIdentityService.
    public const string ClientId = "ro.client";

    public static readonly string[] AllowedScopes = [ApiScope, Scopes.OpenId, Scopes.Profile];
}
