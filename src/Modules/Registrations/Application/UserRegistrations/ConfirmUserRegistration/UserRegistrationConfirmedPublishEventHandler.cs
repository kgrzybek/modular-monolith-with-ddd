using CompanyName.MyMeetings.BuildingBlocks.Application.Data;
using CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation;
using CompanyName.MyMeetings.BuildingBlocks.Infrastructure.EventBus;
using CompanyName.MyMeetings.Modules.Registrations.Application.UserRegistrations.GetUserRegistration;
using CompanyName.MyMeetings.Modules.Registrations.IntegrationEvents;

namespace CompanyName.MyMeetings.Modules.Registrations.Application.UserRegistrations.ConfirmUserRegistration;

/// <summary>
/// Publishes the confirmed registration, so that the UserAccess module creates the user account.
/// </summary>
public class UserRegistrationConfirmedPublishEventHandler : INotificationHandler<UserRegistrationConfirmedNotification>
{
    private readonly IEventsBus _eventsBus;

    private readonly ISqlConnectionFactory _sqlConnectionFactory;

    public UserRegistrationConfirmedPublishEventHandler(IEventsBus eventsBus, ISqlConnectionFactory sqlConnectionFactory)
    {
        _eventsBus = eventsBus;
        _sqlConnectionFactory = sqlConnectionFactory;
    }

    public async Task Handle(UserRegistrationConfirmedNotification notification, CancellationToken cancellationToken)
    {
        var connection = _sqlConnectionFactory.GetOpenConnection();

        var registration = await UserRegistrationProvider.GetById(
            connection,
            notification.DomainEvent.UserRegistrationId.Value);

        await _eventsBus.Publish(new UserRegistrationConfirmedIntegrationEvent(
            notification.Id,
            notification.DomainEvent.OccurredOn,
            registration.Id,
            registration.Login,
            registration.Password,
            registration.Email,
            registration.FirstName,
            registration.LastName));
    }
}
