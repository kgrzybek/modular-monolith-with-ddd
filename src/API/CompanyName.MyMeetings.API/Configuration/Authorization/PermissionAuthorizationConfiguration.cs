using CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration.Identity;
using Microsoft.AspNetCore.Authorization;

namespace CompanyName.MyMeetings.API.Configuration.Authorization
{
    public static class PermissionAuthorizationConfiguration
    {
        /// <summary>
        /// Registers the policy behind [HasPermission]: the caller must present a valid access token
        /// (otherwise 401) and hold the endpoint's permission (otherwise 403).
        /// </summary>
        /// <param name="services">The service collection.</param>
        /// <returns>The same service collection.</returns>
        public static IServiceCollection AddPermissionAuthorization(this IServiceCollection services)
        {
            services.AddAuthorization(options =>
            {
                options.AddPolicy(HasPermissionAttribute.HasPermissionPolicyName, policyBuilder =>
                {
                    policyBuilder.AddAuthenticationSchemes(IdentityConfiguration.AuthenticationScheme);
                    policyBuilder.RequireAuthenticatedUser();
                    policyBuilder.Requirements.Add(new HasPermissionAuthorizationRequirement());
                });
            });

            services.AddScoped<IAuthorizationHandler, HasPermissionAuthorizationHandler>();

            return services;
        }
    }
}
