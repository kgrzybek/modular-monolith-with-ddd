namespace CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation
{
    public interface INotificationHandler<in TNotification>
        where TNotification : INotification
    {
        Task Handle(TNotification notification, CancellationToken cancellationToken);
    }
}
