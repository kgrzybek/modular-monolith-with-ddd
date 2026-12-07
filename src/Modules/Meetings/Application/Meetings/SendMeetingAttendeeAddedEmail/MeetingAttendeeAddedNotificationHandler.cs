using CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation;
using CompanyName.MyMeetings.Modules.Meetings.Application.Configuration.Commands;

namespace CompanyName.MyMeetings.Modules.Meetings.Application.Meetings.SendMeetingAttendeeAddedEmail
{
    internal class MeetingAttendeeAddedNotificationHandler : INotificationHandler<MeetingAttendeeAddedNotification>
    {
        private readonly ICommandsScheduler _commandsScheduler;

        internal MeetingAttendeeAddedNotificationHandler(ICommandsScheduler commandsScheduler)
        {
            _commandsScheduler = commandsScheduler;
        }

        public async Task Handle(MeetingAttendeeAddedNotification notification, CancellationToken cancellationToken)
        {
            await _commandsScheduler.EnqueueAsync(
                new SendMeetingAttendeeAddedEmailCommand(
                    Guid.NewGuid(),
                    notification.DomainEvent.AttendeeId,
                    notification.DomainEvent.MeetingId));
        }
    }
}