namespace CompanyName.MyMeetings.API.Configuration.Cors
{
    /// <summary>
    /// Cross-origin requests are allowed only from the origins in the Cors:AllowedOrigins setting.
    /// With no origins configured, browsers may call the API only from its own origin.
    /// </summary>
    public static class CorsConfiguration
    {
        public const string AllowedOriginsSetting = "Cors:AllowedOrigins";

        public static IServiceCollection AddConfiguredCors(this IServiceCollection services, IReadOnlyCollection<string> allowedOrigins)
        {
            var origins = Validate(allowedOrigins);

            services.AddCors(options => options.AddDefaultPolicy(policy =>
            {
                // The API authenticates with bearer tokens, not cookies, so no credentials are allowed.
                policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
            }));

            return services;
        }

        public static string[] GetAllowedOrigins(IConfiguration configuration)
        {
            return configuration.GetSection(AllowedOriginsSetting).Get<string[]>() ?? [];
        }

        private static string[] Validate(IReadOnlyCollection<string> allowedOrigins)
        {
            ArgumentNullException.ThrowIfNull(allowedOrigins);

            var invalid = allowedOrigins.Where(origin => !IsOrigin(origin)).ToList();
            if (invalid.Count > 0)
            {
                throw new InvalidOperationException(
                    $"{AllowedOriginsSetting} must contain origins such as http://localhost:3000 (scheme, host and port, " +
                    $"no path or wildcard). Invalid: {string.Join(", ", invalid.Select(origin => $"'{origin}'"))}.");
            }

            return allowedOrigins.Select(origin => origin.TrimEnd('/')).ToArray();
        }

        private static bool IsOrigin(string origin)
        {
            return Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                   uri.AbsolutePath == "/" &&
                   string.IsNullOrEmpty(uri.Query) &&
                   string.IsNullOrEmpty(uri.Fragment) &&
                   string.IsNullOrEmpty(uri.UserInfo) &&
                   !origin.Contains('*', StringComparison.Ordinal);
        }
    }
}
