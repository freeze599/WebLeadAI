using WebLeadAI.Models;

namespace WebLeadAI.Services;

public static class ProjectAvailabilityService
{
    private static readonly TimeZoneInfo LatviaTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "FLE Standard Time" : "Europe/Riga");

    public sealed record Result(string Label, string Reason, string CssClass, bool BlocksApplication);

    public static Result Evaluate(Lead lead, DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;

        if (lead.IsExternallyClosed == true)
        {
            return new(
                "Projekts slēgts (API)",
                lead.ExternalStatusReason ??
                    "Ārējā platformā projekts vairs nav atvērts pieteikumiem.",
                "warning",
                true);
        }


        if (lead.IsRegionRestricted == true)
        {
            var reason = string.IsNullOrWhiteSpace(lead.RegionRestrictionReason)
                ? "Konstatēts reģionālais ierobežojums."
                : lead.RegionRestrictionReason;
            return new("Reģionāli ierobežots", reason, "warning", BlocksApplication: true);
        }

        if (lead.SubmissionDeadlineUtc is DateTime utcDeadline && utcDeadline <= now)
            return new("Termiņš pagājis", $"Pieteikšanās termiņš bija {utcDeadline:dd.MM.yyyy HH:mm} UTC.", "warning", BlocksApplication: true);

        if (lead.SourceType == "Procurement" &&
            lead.SubmissionDeadline is DateTime localDeadline &&
            localDeadline <= TimeZoneInfo.ConvertTimeFromUtc(now, LatviaTimeZone))
        {
            return new("Termiņš pagājis",
                $"Pieteikšanās termiņš bija {localDeadline:dd.MM.yyyy HH:mm} pēc Latvijas laika.", "warning", BlocksApplication: true);
        }

        return lead.ApplicationAccessStatus switch
        {
            "Closed" => new("Projekts slēgts", "Manuālajā pārbaudē projekts atzīmēts kā slēgts.", "warning", BlocksApplication: true),
            "Unavailable" => new("Nav pieejams", "Manuālajā pārbaudē pieteikšanās šim projektam atzīmēta kā nepieejama.", "warning", BlocksApplication: true),
            "Available" => new("Pieejams pārbaudes brīdī", "Manuālās pārbaudes rezultāts attiecas uz pārbaudīto kontu.", "success", BlocksApplication: false),
            _ => new("Pieejamība nav zināma", "Pirms pieteikšanās pārbaudi projekta pieejamību avotā.", "secondary", BlocksApplication: false)
        };
    }
}
