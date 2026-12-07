using CompanyName.MyMeetings.BuildingBlocks.IntegrationTests.Probing;
using CompanyName.MyMeetings.IntegrationTests.SeedWork;
using CompanyName.MyMeetings.Modules.Registrations.Application.UserRegistrations.ConfirmUserRegistration;
using CompanyName.MyMeetings.Modules.Registrations.Application.UserRegistrations.RegisterNewUser;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Authentication.Authenticate;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Contracts;
using NUnit.Framework;

namespace CompanyName.MyMeetings.IntegrationTests.UserRegistrations
{
    public class UserRegistrationTests : TestBase
    {
        private const string Login = "jane.doe@mail.com";
        private const string Password = "Secret-Pass-123";

        [Test]
        public async Task ConfirmedRegistration_CreatesUserAccount_ThatCanAuthenticate()
        {
            // Registrations and UserAccess communicate only through UserRegistrationConfirmedIntegrationEvent.
            var registrationId = await RegistrationsModule.ExecuteCommandAsync(new RegisterNewUserCommand(
                Login,
                Password,
                Login,
                "Jane",
                "Doe",
                "http://localhost/confirm"));

            await RegistrationsModule.ExecuteCommandAsync(new ConfirmUserRegistrationCommand(registrationId));

            await AssertEventually(new UserCanAuthenticateProbe(Login, Password, UserAccessModule), 20000);
        }

        private class UserCanAuthenticateProbe : IProbe
        {
            private readonly string _login;

            private readonly string _password;

            private readonly IUserAccessModule _userAccessModule;

            private AuthenticationResult _result;

            public UserCanAuthenticateProbe(string login, string password, IUserAccessModule userAccessModule)
            {
                _login = login;
                _password = password;
                _userAccessModule = userAccessModule;
            }

            public bool IsSatisfied() => _result is { IsAuthenticated: true };

            public async Task SampleAsync()
            {
                _result = await _userAccessModule.ExecuteCommandAsync(new AuthenticateCommand(_login, _password));
            }

            public string DescribeFailureTo()
                => $"User {_login} cannot authenticate: {_result?.AuthenticationError ?? "no result"}";
        }
    }
}
