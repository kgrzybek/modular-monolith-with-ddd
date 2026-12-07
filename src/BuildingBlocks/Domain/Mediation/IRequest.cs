namespace CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation
{
    /// <summary>
    /// A request without a result, handled by exactly one <see cref="IRequestHandler{TRequest}"/>.
    /// </summary>
    public interface IRequest
    {
    }

    /// <summary>
    /// A request with a result, handled by exactly one <see cref="IRequestHandler{TRequest, TResponse}"/>.
    /// </summary>
    /// <typeparam name="TResponse">The result type.</typeparam>
    public interface IRequest<out TResponse>
    {
    }
}
