using System.Collections.Concurrent;
using CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation;

namespace CompanyName.MyMeetings.BuildingBlocks.Infrastructure.Mediation
{
    /// <summary>
    /// Resolves handlers from the service provider of the current scope. Replaces MediatR, whose versions
    /// from 13 on require a commercial licence; the contracts keep MediatR 12's shapes and semantics.
    /// </summary>
    public sealed class Mediator : IMediator
    {
        private static readonly ConcurrentDictionary<Type, RequestDispatcher> RequestDispatchers = new();

        // Keyed by response type too: IRequest<out TResponse> is covariant, so one request type can be sent
        // with different response types.
        private static readonly ConcurrentDictionary<(Type Request, Type Response), object> ResponseDispatchers = new();

        private static readonly ConcurrentDictionary<Type, NotificationDispatcher> NotificationDispatchers = new();

        private readonly IServiceProvider _serviceProvider;

        public Mediator(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public Task Send(IRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var dispatcher = RequestDispatchers.GetOrAdd(
                request.GetType(),
                type => (RequestDispatcher)Activator.CreateInstance(typeof(RequestDispatcher<>).MakeGenericType(type)));

            return dispatcher.Send(request, _serviceProvider, cancellationToken);
        }

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var dispatcher = (RequestDispatcherWithResponse<TResponse>)ResponseDispatchers.GetOrAdd(
                (request.GetType(), typeof(TResponse)),
                key => Activator.CreateInstance(typeof(RequestDispatcher<,>).MakeGenericType(key.Request, key.Response)));

            return dispatcher.Send(request, _serviceProvider, cancellationToken);
        }

        public Task Publish(INotification notification, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(notification);

            var dispatcher = NotificationDispatchers.GetOrAdd(
                notification.GetType(),
                type => (NotificationDispatcher)Activator.CreateInstance(typeof(NotificationDispatcher<>).MakeGenericType(type)));

            return dispatcher.Publish(notification, _serviceProvider, cancellationToken);
        }

        private static THandler GetRequiredHandler<THandler>(IServiceProvider serviceProvider, Type requestType)
        {
            return (THandler)serviceProvider.GetService(typeof(THandler))
                   ?? throw new InvalidOperationException($"No handler is registered for {requestType.FullName}.");
        }

        private abstract class RequestDispatcher
        {
            public abstract Task Send(IRequest request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
        }

        private abstract class RequestDispatcherWithResponse<TResponse>
        {
            public abstract Task<TResponse> Send(IRequest<TResponse> request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
        }

        private sealed class RequestDispatcher<TRequest> : RequestDispatcher
            where TRequest : IRequest
        {
            public override Task Send(IRequest request, IServiceProvider serviceProvider, CancellationToken cancellationToken)
            {
                var handler = GetRequiredHandler<IRequestHandler<TRequest>>(serviceProvider, typeof(TRequest));
                return handler.Handle((TRequest)request, cancellationToken);
            }
        }

        private sealed class RequestDispatcher<TRequest, TResponse> : RequestDispatcherWithResponse<TResponse>
            where TRequest : IRequest<TResponse>
        {
            public override Task<TResponse> Send(IRequest<TResponse> request, IServiceProvider serviceProvider, CancellationToken cancellationToken)
            {
                var handler = GetRequiredHandler<IRequestHandler<TRequest, TResponse>>(serviceProvider, typeof(TRequest));
                return handler.Handle((TRequest)request, cancellationToken);
            }
        }

        private abstract class NotificationDispatcher
        {
            public abstract Task Publish(INotification notification, IServiceProvider serviceProvider, CancellationToken cancellationToken);
        }

        private sealed class NotificationDispatcher<TNotification> : NotificationDispatcher
            where TNotification : INotification
        {
            public override async Task Publish(INotification notification, IServiceProvider serviceProvider, CancellationToken cancellationToken)
            {
                var handlers = (IEnumerable<INotificationHandler<TNotification>>)serviceProvider.GetService(
                    typeof(IEnumerable<INotificationHandler<TNotification>>));

                foreach (var handler in handlers ?? [])
                {
                    await handler.Handle((TNotification)notification, cancellationToken);
                }
            }
        }
    }
}
