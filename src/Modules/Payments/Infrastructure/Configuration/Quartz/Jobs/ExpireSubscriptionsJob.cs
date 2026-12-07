using CompanyName.MyMeetings.Modules.Payments.Application.Subscriptions.ExpireSubscriptions;
using CompanyName.MyMeetings.Modules.Payments.Infrastructure.Configuration.Processing;
using Quartz;

namespace CompanyName.MyMeetings.Modules.Payments.Infrastructure.Configuration.Quartz.Jobs
{
    public class ExpireSubscriptionsJob : IJob
    {
        public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
        {
            await CommandsExecutor.Execute(new ExpireSubscriptionsCommand());
        }
    }
}