namespace CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation
{
    /// <summary>
    /// Sends requests to their handler and publishes notifications to all their handlers.
    /// Handlers are found by the runtime type of the request or notification.
    /// </summary>
    public interface IMediator
    {
        Task Send(IRequest request, CancellationToken cancellationToken = default);

        Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);

        /// <summary>
        /// Calls every handler of the notification's runtime type, one after another, in registration order.
        /// The first handler that fails stops the others.
        /// </summary>
        /// <param name="notification">The notification.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task.</returns>
        Task Publish(INotification notification, CancellationToken cancellationToken = default);
    }
}
