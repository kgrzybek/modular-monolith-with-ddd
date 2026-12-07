namespace CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation
{
    /// <summary>
    /// A notification, handled by any number of <see cref="INotificationHandler{TNotification}"/>.
    /// Domain events are notifications, which is why these contracts live in the domain building block.
    /// </summary>
    public interface INotification
    {
    }
}
