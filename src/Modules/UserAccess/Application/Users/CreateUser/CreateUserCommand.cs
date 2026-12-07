using CompanyName.MyMeetings.Modules.UserAccess.Application.Configuration.Commands;
using Newtonsoft.Json;

namespace CompanyName.MyMeetings.Modules.UserAccess.Application.Users.CreateUser;

/// <summary>
/// Creates the user account for a confirmed registration. Scheduled as an internal command when
/// <c>UserRegistrationConfirmedIntegrationEvent</c> arrives from the Registrations module.
/// </summary>
public class CreateUserCommand : InternalCommandBase
{
    [JsonConstructor]
    public CreateUserCommand(
        Guid id,
        Guid userId,
        string login,
        string email,
        string firstName,
        string lastName,
        string password)
        : base(id)
    {
        UserId = userId;
        Login = login;
        Email = email;
        FirstName = firstName;
        LastName = lastName;
        Password = password;
    }

    public Guid UserId { get; }

    public string Login { get; }

    public string Email { get; }

    public string FirstName { get; }

    public string LastName { get; }

    public string Password { get; }
}