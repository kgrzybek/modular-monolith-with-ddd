using Autofac;
using Autofac.Extensions.DependencyInjection;
using CompanyName.MyMeetings.API.Configuration.Authorization;
using CompanyName.MyMeetings.API.Configuration.Cors;
using CompanyName.MyMeetings.API.Configuration.ExecutionContext;
using CompanyName.MyMeetings.API.Configuration.Extensions;
using CompanyName.MyMeetings.API.Configuration.HealthChecks;
using CompanyName.MyMeetings.API.Configuration.Validation;
using CompanyName.MyMeetings.API.Modules.Administration;
using CompanyName.MyMeetings.API.Modules.Meetings;
using CompanyName.MyMeetings.API.Modules.Payments;
using CompanyName.MyMeetings.API.Modules.Registrations;
using CompanyName.MyMeetings.API.Modules.UserAccess;
using CompanyName.MyMeetings.BuildingBlocks.Application;
using CompanyName.MyMeetings.BuildingBlocks.Domain;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure.Emails;
using CompanyName.MyMeetings.Modules.Administration.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.Meetings.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.Payments.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.Registrations.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration;
using CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration.Identity;
using Hellang.Middleware.ProblemDetails;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Server.HttpSys;
using Serilog;
using Serilog.Formatting.Compact;
using ILogger = Serilog.ILogger;

namespace CompanyName.MyMeetings.API
{
    public class Startup
    {
        private const string MeetingsConnectionString = "MeetingsConnectionString";

        // Not in appsettings.json: Development gets demo values from appsettings.Development.json,
        // every other environment must supply them (user-secrets or Meetings_ environment variables).
        private const string ClientSecretSetting = "Identity:ClientSecret";

        private const string TextEncryptionKeySetting = "Security:TextEncryptionKey";
        private static ILogger _logger;
        private static ILogger _loggerForApi;
        private readonly IConfiguration _configuration;
        private readonly bool _requireHttps;

        public Startup(IWebHostEnvironment env)
        {
            ConfigureLogger();

            _configuration = new ConfigurationBuilder()
                .AddJsonFile("appsettings.json")
                .AddJsonFile($"appsettings.{env.EnvironmentName}.json")
                .AddUserSecrets<Startup>()
                .AddEnvironmentVariables("Meetings_")
                .Build();

            // Local development and the Docker Compose stack serve plain HTTP.
            _requireHttps = !env.IsDevelopment() && !_configuration.GetValue<bool>("Identity:AllowInsecureHttp");

            AuthorizationChecker.CheckAllEndpoints();
        }

        public void ConfigureServices(IServiceCollection services)
        {
            services.AddControllers();

            var allowedOrigins = CorsConfiguration.GetAllowedOrigins(_configuration);
            services.AddConfiguredCors(allowedOrigins);
            _loggerForApi.Information(
                "CORS allowed origins: {AllowedOrigins}",
                allowedOrigins.Length == 0 ? "none (same origin only)" : string.Join(", ", allowedOrigins));

            services.AddSwaggerDocumentation();

            services.ConfigureIdentityService(_requireHttps, GetRequiredSetting(ClientSecretSetting));

            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
            services.AddSingleton<IExecutionContextAccessor, ExecutionContextAccessor>();

            services.AddProblemDetails(x =>
            {
                x.Map<InvalidCommandException>(ex => new InvalidCommandProblemDetails(ex));
                x.Map<BusinessRuleValidationException>(ex => new BusinessRuleValidationExceptionProblemDetails(ex));
            });

            services.AddPermissionAuthorization();

            services.AddHealthChecks()
                .AddCheck("database", new SqlServerHealthCheck(_configuration.GetConnectionString(MeetingsConnectionString)));
        }

        public void ConfigureContainer(ContainerBuilder containerBuilder)
        {
            containerBuilder.RegisterModule(new MeetingsAutofacModule());
            containerBuilder.RegisterModule(new AdministrationAutofacModule());
            containerBuilder.RegisterModule(new UserAccessAutofacModule());
            containerBuilder.RegisterModule(new RegistrationsAutofacModule());
            containerBuilder.RegisterModule(new PaymentsAutofacModule());
        }

        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env, IServiceProvider serviceProvider)
        {
            var container = app.ApplicationServices.GetAutofacRoot();

            app.UseCors();

            InitializeModules(container);

            app.UseMiddleware<CorrelationMiddleware>();

            app.UseSwaggerDocumentation();

            // Maps InvalidCommandException to 400 and BusinessRuleValidationException to 409 in every environment.
            // Exception details (stack traces) are only included in Development.
            app.UseProblemDetails();

            if (!env.IsDevelopment())
            {
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();

            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();
                endpoints.MapHealthChecks("/health");
            });
        }

        private static void ConfigureLogger()
        {
            _logger = new LoggerConfiguration()
                .Enrich.FromLogContext()
                .WriteTo.Console(
                    outputTemplate:
                    "[{Timestamp:HH:mm:ss} {Level:u3}] [{Module}] [{Context}] {Message:lj}{NewLine}{Exception}")
                .WriteTo.File(new CompactJsonFormatter(), "logs/logs")
                .CreateLogger();

            _loggerForApi = _logger.ForContext("Module", "API");

            _loggerForApi.Information("Logger configured");
        }

        private void InitializeModules(ILifetimeScope container)
        {
            var httpContextAccessor = container.Resolve<IHttpContextAccessor>();
            var executionContextAccessor = new ExecutionContextAccessor(httpContextAccessor);

            var emailsConfiguration = new EmailsConfiguration(_configuration["EmailsConfiguration:FromEmail"]);

            MeetingsStartup.Initialize(
                _configuration.GetConnectionString(MeetingsConnectionString),
                executionContextAccessor,
                _logger,
                emailsConfiguration,
                null);

            AdministrationStartup.Initialize(
                _configuration.GetConnectionString(MeetingsConnectionString),
                executionContextAccessor,
                _logger,
                null);

            UserAccessStartup.Initialize(
                _configuration.GetConnectionString(MeetingsConnectionString),
                executionContextAccessor,
                _logger,
                emailsConfiguration,
                GetRequiredSetting(TextEncryptionKeySetting),
                null,
                null);

            PaymentsStartup.Initialize(
                _configuration.GetConnectionString(MeetingsConnectionString),
                executionContextAccessor,
                _logger,
                emailsConfiguration,
                null);

            RegistrationsStartup.Initialize(
                _configuration.GetConnectionString(MeetingsConnectionString),
                executionContextAccessor,
                _logger,
                emailsConfiguration,
                GetRequiredSetting(TextEncryptionKeySetting),
                null,
                null);
        }

        private string GetRequiredSetting(string key)
        {
            var value = _configuration[key];
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException(
                    $"The setting '{key}' is not configured. Set it with user-secrets " +
                    $"(dotnet user-secrets set \"{key}\" <value>) or the environment variable " +
                    $"Meetings_{key.Replace(":", "__", StringComparison.Ordinal)}.");
            }

            return value;
        }
    }
}