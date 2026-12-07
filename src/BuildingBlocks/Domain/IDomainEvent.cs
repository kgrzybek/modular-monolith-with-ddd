using CompanyName.MyMeetings.BuildingBlocks.Domain.Mediation;

namespace CompanyName.MyMeetings.BuildingBlocks.Domain
{
    public interface IDomainEvent : INotification
    {
        Guid Id { get; }

        DateTime OccurredOn { get; }
    }
}