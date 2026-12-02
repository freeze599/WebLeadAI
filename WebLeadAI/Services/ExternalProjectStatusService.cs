
using Microsoft.EntityFrameworkCore;
using WebLeadAI.Data;

namespace WebLeadAI.Services;

public sealed class ExternalProjectStatusService(
    AppDbContext context,
    FreelancehuntLeadSourceService freelancehunt,
    ILogger<ExternalProjectStatusService> logger)
{
    private const int MaxProjectsPerCycle = 5;

    private static readonly TimeSpan VerificationInterval =
        TimeSpan.FromHours(6);

    public async Task<int> VerifyAsync(
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var cutoff = now - VerificationInterval;

        var projects = await context.Leads
            .Where(x =>
                x.ExternalProjectId != null &&
                x.ExternalProjectId > 0 &&
                x.SourceUrl != null &&
                x.SourceUrl.StartsWith("https://freelancehunt.com/") &&
                x.Status != "Rejected" &&
                x.IsRegionRestricted != true &&
                x.ApplicationAccessStatus != "Closed" &&
                x.ApplicationAccessStatus != "Unavailable" &&
                (x.SubmissionDeadlineUtc == null ||
                 x.SubmissionDeadlineUtc > now) &&
                (x.ExternalStatusCheckedAtUtc == null ||
                 x.ExternalStatusCheckedAtUtc <= cutoff))
            .OrderBy(x => x.ExternalStatusCheckedAtUtc)
            .ThenBy(x => x.Id)
            .Take(MaxProjectsPerCycle)
            .ToListAsync(cancellationToken);

        int verified = 0;
        int closed = 0;

        foreach (var project in projects)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = await freelancehunt.CheckProjectStatusAsync(
                project.ExternalProjectId!.Value,
                cancellationToken);

            if (!result.Success)
            {
                logger.LogWarning(
                    "YUMEXO_STATUS: projekta {Id} pārbaude neizdevās. {Reason}",
                    project.ExternalProjectId,
                    result.Reason);

                // Stop the batch after an API failure.
                // Preserve previously verified project data.
                break;
            }

            project.ExternalStatusId = result.StatusId;
            project.IsExternallyClosed = result.IsClosed;
            project.ExternalStatusCheckedAtUtc = DateTime.UtcNow;
            project.ExternalStatusReason = result.Reason;

            await context.SaveChangesAsync(cancellationToken);

            verified++;

            if (result.IsClosed == true)
                closed++;

            logger.LogInformation(
                "YUMEXO_STATUS: ID={Id} | Status={Status} | Closed={Closed}",
                project.ExternalProjectId,
                result.StatusId,
                result.IsClosed);
        }

        logger.LogInformation(
            "YUMEXO_STATUS: atlasīti={Selected}, pārbaudīti={Verified}, slēgti={Closed}",
            projects.Count,
            verified,
            closed);

        return verified;
    }
}
