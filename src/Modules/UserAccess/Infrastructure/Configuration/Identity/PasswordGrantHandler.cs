using System.Security.Claims;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Authentication.Authenticate;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Contracts;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration.Identity;

/// <summary>
/// Issues an access token for the resource owner password grant, after the UserAccess module
/// has verified the login and password.
/// </summary>
internal sealed class PasswordGrantHandler : IOpenIddictServerHandler<HandleTokenRequestContext>
{
    private readonly IUserAccessModule _userAccessModule;

    public PasswordGrantHandler(IUserAccessModule userAccessModule)
    {
        _userAccessModule = userAccessModule;
    }

    public async ValueTask HandleAsync(HandleTokenRequestContext context)
    {
        if (!context.Request.IsPasswordGrantType())
        {
            return;
        }

        var result = await _userAccessModule.ExecuteCommandAsync(
            new AuthenticateCommand(context.Request.Username, context.Request.Password));

        if (!result.IsAuthenticated)
        {
            context.Reject(Errors.InvalidGrant, result.AuthenticationError);
            return;
        }

        var identity = new ClaimsIdentity(
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme,
            CustomClaimTypes.Name,
            CustomClaimTypes.Roles);

        identity.SetClaim(Claims.Subject, result.User.Id.ToString());
        identity.AddClaims(result.User.Claims ?? []);

        // As with IdentityServer4, a request without a scope gets every scope the client may use.
        var requestedScopes = context.Request.GetScopes();
        identity.SetScopes(requestedScopes.IsEmpty ? AuthorizationServerConfig.AllowedScopes : requestedScopes);
        identity.SetResources(AuthorizationServerConfig.ApiResource);
        identity.SetDestinations(static _ => [Destinations.AccessToken]);

        context.SignIn(new ClaimsPrincipal(identity));
    }
}
