
using WebLeadAI.Models;

namespace WebLeadAI.Services;

public static class ProjectPriorityService
{
    public static int Calculate(Lead lead)
    {
        int baseScore = lead.AILeadScore;

        if (baseScore <= 0)
            return 0;

        int ageScore = GetAgeScore(lead.PublishedAt);
        int competitionScore = GetCompetitionScore(lead.BidCount);

        return Math.Clamp(
            baseScore + ageScore + competitionScore,
            0, 100);
    }

    public static int GetAgeScore(DateTime? publishedAt)
    {
        if (!publishedAt.HasValue)
            return 0;

        double days = (DateTime.UtcNow -
            publishedAt.Value).TotalDays;

        if (days < 0) return 0;
        if (days <= 1) return 15;
        if (days <= 3) return 10;
        if (days <= 7) return 5;
        if (days <= 14) return -5;

        return -15;
    }

    public static int GetCompetitionScore(int? bidCount)
    {
        if (!bidCount.HasValue || bidCount.Value < 0)
            return 0;

        int bids = bidCount.Value;

        if (bids <= 10) return 10;
        if (bids <= 30) return 5;
        if (bids <= 60) return 0;
        if (bids <= 100) return -5;
        if (bids <= 150) return -10;

        return -15;
    }
}
