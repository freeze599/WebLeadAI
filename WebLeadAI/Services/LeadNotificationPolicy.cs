
using WebLeadAI.Models;

namespace WebLeadAI.Services;

public static class LeadNotificationPolicy
{
    public sealed record Result(
        bool ShouldNotify,
        int Priority,
        string Reason);

    public static Result Evaluate(
        Lead lead,
        int minimumScore)
    {
        minimumScore = Math.Clamp(minimumScore, 0, 100);

        int priority = ProjectPriorityService.Calculate(lead);

        var availability = ProjectAvailabilityService.Evaluate(lead);

        if (availability.BlocksApplication)
        {
            return new Result(
                false,
                priority,
                availability.Reason);
        }

        if (priority < minimumScore)
        {
            return new Result(
                false,
                priority,
                $"Prioritāte {priority} nesasniedz slieksni {minimumScore}.");
        }

        return new Result(
            true,
            priority,
            $"Prioritāte {priority} sasniedz nepieciešamo slieksni.");
    }
}
