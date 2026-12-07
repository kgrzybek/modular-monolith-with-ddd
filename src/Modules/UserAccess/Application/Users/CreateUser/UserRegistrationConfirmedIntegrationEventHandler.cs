using CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation;
using CompanyName.MyMeetings.Modules.Registrations.IntegrationEvents;
using CompanyName.MyMeetings.Modules.UserAccess.Application.Configuration.Commands;

namespace CompanyName.MyMeetings.Modules.UserAccess.Application.Users.CreateUser;

internal class UserRegistrationConfirmedIntegrationEventHandler : INotificationHandler<UserRegistrationConfirmedIntegrationEvent>
{
    private readonly ICommandsScheduler _commandsScheduler;

    public UserRegistrationConfirmedIntegrationEventHandler(ICommandsScheduler commandsScheduler)
    {
        _commandsScheduler = commandsScheduler;
    }

    public async Task Handle(UserRegistrationConfirmedIntegrationEvent notification, CancellationToken cancellationToken)
    {
        await _commandsScheduler.EnqueueAsync(new CreateUserCommand(
            Guid.NewGuid(),
            notification.UserId,
            notification.Login,
            notification.Email,
            notification.FirstName,
            notification.LastName,
            notification.Password));
    }
}
