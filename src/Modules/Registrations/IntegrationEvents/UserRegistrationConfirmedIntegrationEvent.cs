using CompanyName.MyMeetings.BuildingBlocks.Infrastructure.EventBus;

namespace CompanyName.MyMeetings.Modules.Registrations.IntegrationEvents
{
    /// <summary>
    /// A user confirmed their registration; the UserAccess module creates the user account from it.
    /// </summary>
    public class UserRegistrationConfirmedIntegrationEvent : IntegrationEvent
    {
        public UserRegistrationConfirmedIntegrationEvent(
            Guid id,
            DateTime occurredOn,
            Guid userId,
            string login,
            string password,
            string email,
            string firstName,
            string lastName)
            : base(id, occurredOn)
        {
            UserId = userId;
            Login = login;
            Password = password;
            Email = email;
            FirstName = firstName;
            LastName = lastName;
        }

        public Guid UserId { get; }

        public string Login { get; }

        /// <summary>
        /// Gets the password hash (never the plain password), in the format UserAccess verifies.
        /// </summary>
        public string Password { get; }

        public string Email { get; }

        public string FirstName { get; }

        public string LastName { get; }
    }
}
