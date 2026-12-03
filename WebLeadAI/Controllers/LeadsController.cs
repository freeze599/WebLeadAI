
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WebLeadAI.Data;
using WebLeadAI.Models;
using WebLeadAI.Services;
using Microsoft.AspNetCore.Authorization;

namespace WebLeadAI.Controllers
{
    [Authorize(Policy = "AdminOnly")]
    public class LeadsController : Controller
    {
        private readonly AppDbContext _context;
        private readonly LeadDiscoveryService _discoveryService;
        private readonly DiscoveryRunState _runState;

        public LeadsController(
            AppDbContext context,
            LeadDiscoveryService discoveryService, DiscoveryRunState runState)
        {
            _context = context;
            _discoveryService = discoveryService;
            _runState = runState;
        }

        [HttpGet]
        public IActionResult Sources() => View();

        [HttpGet]
        public IActionResult JobicyDiagnostics(string? reason) => View(JobicyLeadSourceService.GetDiagnostics(reason));

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? status,
            string? source,
            string? sort,
            string? age,
            string? budget,
            string? deadline,
            string? soloFit,
            string? actionable,
            string? access,
            string? kind,
            string? saved)
        {
            ViewBag.AutoDiscovery = _runState.Snapshot();
            var allLeads = await _context.Leads
                .AsNoTracking()
                .ToListAsync();

            // Active queue includes projects with confirmed free access AND unverified access.
            // Paid sources stay excluded; unknown does not imply the user can apply.
            access = access is "active" or "all" or "paid" or "unknown" or "free" ? access : "active";
            ViewBag.FreeCount = allLeads.Count(l => SourceAccessService.Evaluate(l).NoUpfrontPayment);
            ViewBag.PaidCount = allLeads.Count(l => SourceAccessService.Evaluate(l).Code == "paid");
            ViewBag.UnknownCount = allLeads.Count(l => SourceAccessService.Evaluate(l).Code == "unknown");
            ViewBag.TotalCount = allLeads.Count;
            ViewBag.ReviewCount = allLeads.Count(l =>
                l.Status == "NeedsReview" || l.Status == "New");
            ViewBag.QualifiedCount = allLeads.Count(l =>
                l.Status == "Qualified");
            ViewBag.RejectedCount = allLeads.Count(l =>
                l.Status == "Rejected");
            ViewBag.BookmarkedCount = allLeads.Count(l => l.IsBookmarked && l.Status != "Rejected");

            ViewBag.Sources = allLeads
                .Select(GetSource)
                .Distinct()
                .OrderBy(x => x)
                .ToList();

            ViewBag.Search = search ?? "";
            // Empty status means the active queue; 'all' explicitly includes rejected leads.
            status = status is "all" or "New" or "NeedsReview" or "Qualified" or "Rejected" or "Contacted" ? status : "";
            ViewBag.Status = status ?? "";
            ViewBag.Source = source ?? "";
            ViewBag.Sort = sort ?? "score";
            ViewBag.Age = age ?? "";
            ViewBag.Budget = budget ?? "";
            ViewBag.Deadline = deadline ?? "";
            ViewBag.SoloFit = soloFit ?? "";
            ViewBag.Actionable = actionable ?? "";
            ViewBag.Access = access ?? "";
            ViewBag.Kind = kind ?? "";
            saved = saved == "yes" ? "yes" : "";
            ViewBag.Saved = saved;

            IEnumerable<Lead> leads = allLeads;
            if (saved == "yes")
                leads = leads.Where(l => l.IsBookmarked && l.Status != "Rejected");
            leads = kind switch
            {
                "contract" => leads.Where(l => l.SourceType == JobicyLeadSourceService.ContractType),
                "procurement" => leads.Where(l => l.SourceType == "Procurement"),
                "project" => leads.Where(l => l.SourceType != JobicyLeadSourceService.ContractType && l.SourceType != "Procurement"),
                _ => leads
            };


            if (access == "active")
            {
                var utcNow = DateTime.UtcNow;

                leads = leads.Where(l =>
                    SourceAccessService.Evaluate(l).Code != "paid" &&
                    !ProjectAvailabilityService.Evaluate(l, utcNow).BlocksApplication);
            }


            else if (access is "free" or "paid" or "unknown")
                leads = leads.Where(l => access == "free" ? SourceAccessService.Evaluate(l).NoUpfrontPayment
                    : SourceAccessService.Evaluate(l).Code == access);

            if (!string.IsNullOrWhiteSpace(search))
            {
                leads = leads.Where(l =>
                    l.CompanyName.Contains(
                        search,
                        StringComparison.OrdinalIgnoreCase)
                    ||
                    (l.Description?.Contains(
                        search,
                        StringComparison.OrdinalIgnoreCase) ?? false));
            }

            // Rejected rows remain in SQLite for deduplication and auditing, but are
            // hidden from day-to-day lists. 'Rejected' and 'all' override that default.
            if (status == "Rejected")
                leads = leads.Where(l => l.Status == "Rejected");
            else if (status == "all")
            {
                // Explicit historical view: no status restriction.
            }
            else if (!string.IsNullOrWhiteSpace(status))
                leads = leads.Where(l => l.Status == status);
            else
                leads = leads.Where(l => l.Status != "Rejected");

            if (!string.IsNullOrWhiteSpace(source))
            {
                leads = leads.Where(l =>
                    GetSource(l).Equals(
                        source,
                        StringComparison.OrdinalIgnoreCase));
            }

            DateTime now = DateTime.UtcNow;

            leads = age switch
            {
                "7" => leads.Where(l =>
                    l.PublishedAt.HasValue &&
                    l.PublishedAt.Value >= now.AddDays(-7) &&
                    l.PublishedAt.Value <= now),

                "30" => leads.Where(l =>
                    l.PublishedAt.HasValue &&
                    l.PublishedAt.Value >= now.AddDays(-30) &&
                    l.PublishedAt.Value <= now),

                "unknown" => leads.Where(l =>
                    !l.PublishedAt.HasValue),

                _ => leads
            };

            // Budžeta un termiņa filtri ir piemērojami tikai IUB iepirkumiem.
            if (!string.IsNullOrWhiteSpace(budget))
            {
                leads = leads.Where(l => l.SourceType == "Procurement");
                leads = budget switch
                {
                    "under5000" => leads.Where(l => l.EstimatedBudget is > 0 and <= 5000),
                    "5000to20000" => leads.Where(l => l.EstimatedBudget is > 5000 and <= 20000),
                    "over20000" => leads.Where(l => l.EstimatedBudget > 20000),
                    "unknown" => leads.Where(l => !l.EstimatedBudget.HasValue),
                    _ => leads
                };
            }

            if (!string.IsNullOrWhiteSpace(deadline))
            {
                leads = leads.Where(l => l.SourceType == "Procurement");
                var zone = TimeZoneInfo.FindSystemTimeZoneById(
                    OperatingSystem.IsWindows() ? "FLE Standard Time" : "Europe/Riga");
                var nowInLatvia = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone);
                leads = deadline switch
                {
                    "open" => leads.Where(l => l.SubmissionDeadline.HasValue && l.SubmissionDeadline.Value >= nowInLatvia),
                    "expired" => leads.Where(l => l.SubmissionDeadline.HasValue && l.SubmissionDeadline.Value < nowInLatvia),
                    "unknown" => leads.Where(l => !l.SubmissionDeadline.HasValue),
                    _ => leads
                };
            }

            // Solo piemērotība ir orientējošs aprēķins; statusi un prioritātes netiek mainītas.
            // Novērtējumu aprēķinām vienreiz katram kandidātam, lai šķirošana
            // un filtrēšana izmantotu tieši to pašu rezultātu kā detaļu skats.
            var withSolo = leads.Select(l => new
            {
                Lead = l,
                Assessment = SoloFitService.Evaluate(l)
            }).ToList();

            if (soloFit is "possible" or "review" or "low")
            {
                withSolo = withSolo.Where(x => SoloCategory(x.Assessment.Level) == soloFit).ToList();
            }

            // Ieteikumu aprēķina atsevišķi; neietekmē datubāzē saglabāto AILeadScore.
            var assessed = withSolo.Select(x => new
            {
                x.Lead,
                x.Assessment,
                Action = ActionabilityService.Evaluate(x.Lead)
            }).ToList();
            if (actionable is "recommended" or "review" or "skip")
                assessed = assessed.Where(x => x.Action.Category == actionable).ToList();
            withSolo = assessed.Select(x => new { x.Lead, x.Assessment }).ToList();
            if (sort == "actionable")
            {
                leads = assessed.OrderBy(x => x.Action.Rank)
                    .ThenByDescending(x => x.Lead.AILeadScore)
                    .ThenByDescending(x => x.Lead.CreatedAt)
                    .Select(x => x.Lead);
            }
            else
                if (sort == "solo")
                {
                    leads = withSolo
                        .OrderBy(x => SoloRank(x.Assessment.Level))
                        .ThenByDescending(x => x.Lead.AILeadScore)
                        .ThenByDescending(x => x.Lead.CreatedAt)
                        .Select(x => x.Lead);
                }
                else
                {
                    leads = withSolo.Select(x => x.Lead);
                }

            leads = sort is "solo" or "actionable" ? leads : sort switch
            {
                "newest" => leads
                    .OrderByDescending(l => l.CreatedAt),

                "oldest" => leads
                    .OrderBy(l => l.CreatedAt),

                "published" => leads
                    .OrderByDescending(l => l.PublishedAt.HasValue)
                    .ThenByDescending(l => l.PublishedAt),

                "score_asc" => leads
    .OrderBy(l => ProjectPriorityService.Calculate(l))
    .ThenByDescending(l => l.PublishedAt)
    .ThenByDescending(l => l.CreatedAt),

                _ => leads
    .OrderByDescending(l => ProjectPriorityService.Calculate(l))
    .ThenByDescending(l => l.PublishedAt)
    .ThenByDescending(l => l.CreatedAt)
            };

            var reportJson =
                TempData.Peek("DiscoveryStatistics") as string;

            if (!string.IsNullOrEmpty(reportJson))
            {
                ViewBag.DiscoveryStatistics =
                    JsonSerializer.Deserialize<List<LeadSourceStatistics>>(
                        reportJson);
            }

            return View(leads.ToList());
        }

        private static string SoloCategory(string level) => level switch
        {
            "Iespējams piemērots" => "possible",
            "Zema solo piemērotība" => "low",
            _ => "review"
        };

        [HttpGet]
        public async Task<IActionResult> RecommendationDiagnostics(string? reason)
        {
            var leads = await _context.Leads.AsNoTracking().ToListAsync();
            return View(RecommendationDiagnosticsViewModel.Create(leads, DateTime.UtcNow, reason));
        }

        private static int SoloRank(string level) => SoloCategory(level) switch
        {
            "possible" => 0,
            "review" => 1,
            _ => 2
        };

        private static string GetSource(Lead lead)
        {
            if (string.IsNullOrWhiteSpace(lead.SourceUrl))
                return "Manual";

            if (Uri.TryCreate(
                lead.SourceUrl,
                UriKind.Absolute,
                out var uri))
            {
                return uri.Host
                    .Replace("www.", "")
                    .ToLowerInvariant();
            }

            return "Unknown";
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var lead = await _context.Leads
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == id);

            if (lead == null)
                return NotFound();

            return View(lead);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveProposal(
            int id, string? proposalDraft, string? proposalLanguage)
        {
            if (!ModelState.IsValid ||
                string.IsNullOrWhiteSpace(proposalDraft) ||
                proposalDraft.Length > 20000)
                return BadRequest(new { message = "Ievadi melnrakstu līdz 20 000 rakstzīmēm." });

            if (proposalLanguage != "lv" && proposalLanguage != "en" && proposalLanguage != "fr")
                return BadRequest(new { message = "Izvēlies atbalstītu valodu." });

            var lead = await _context.Leads.FirstOrDefaultAsync(l => l.Id == id);
            if (lead == null)
                return NotFound(new { message = "Projekts nav atrasts." });

            lead.ProposalDraft = proposalDraft;
            lead.ProposalLanguage = proposalLanguage;
            lead.ProposalSavedAt = DateTime.UtcNow;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                return StatusCode(500, new { message = "Neizdevās saglabāt datubāzē. Teksts paliek redaktorā; mēģini vēlreiz." });
            }

            return Json(new
            {
                message = "Melnraksts saglabāts.",
                savedAt = lead.ProposalSavedAt
            });
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View(new Lead());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind("CompanyName,Website,Email,SourceUrl,SourceType,Description")]
            Lead lead)
        {
            if (!ModelState.IsValid)
                return View(lead);

            lead.Status = "New";
            lead.AILeadScore = 0;
            lead.CreatedAt = DateTime.UtcNow;

            _context.Leads.Add(lead);
            await _context.SaveChangesAsync();

            TempData["Success"] =
                "Klients veiksmīgi pievienots!";

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Discover()
        {
            // Manual and background discoveries must not race SQLite or URL deduplication.
            if (!await _runState.Gate.WaitAsync(0))
            {
                TempData["Success"] = "Meklēšana jau notiek fonā. Atver lapu vēlreiz pēc tās pabeigšanas.";
                return RedirectToAction(nameof(Index));
            }
            try
            {
                var report = await _discoveryService.DiscoverWithStatisticsAsync();
                int added = report.Sum(x => x.Added);
                TempData["DiscoveryStatistics"] = JsonSerializer.Serialize(report);
                TempData["Success"] = $"Meklēšana pabeigta. Pievienoti {added} jauni projekti.";
            }
            finally { _runState.Gate.Release(); }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkContacted(int id)
        {
            if (!await _context.Leads.AnyAsync(l => l.Id == id))
                return NotFound();

            var now = DateTime.UtcNow;
            // One atomic update: repeated requests preserve the recorded contact time.
            int updated = await _context.Leads
                .Where(l => l.Id == id &&
                    (l.Status != "Contacted" || l.LastContactedAt == null))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(l => l.Status, "Contacted")
                    .SetProperty(l => l.LastContactedAt, l => l.LastContactedAt ?? now));

            TempData["Success"] = updated > 0
                ? "Projekts atzīmēts kā uzrunāts. Ziņa klientam netika sūtīta."
                : "Projekts jau ir atzīmēts kā uzrunāts. Datums nav mainīts.";

            return RedirectToAction(nameof(Details), new { id });
        }

        // Saglabā/izņem projektu no personīgā atlasīto saraksta, nemainot tā vērtējumu.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleBookmark(int id, string? returnUrl)
        {
            var lead = await _context.Leads.FirstOrDefaultAsync(l => l.Id == id);
            if (lead == null) return NotFound();

            if (lead.Status == "Rejected")
            {
                TempData["Success"] = "Noraidītu projektu nevar atlasīt. Vispirms maini tā statusu.";
            }
            else
            {
                lead.IsBookmarked = !lead.IsBookmarked;
                await _context.SaveChangesAsync();
                TempData["Success"] = lead.IsBookmarked
                    ? "Projekts pievienots atlasītajiem."
                    : "Projekts izņemts no atlasītajiem.";
            }

            return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction(nameof(Index), new { access = "all", saved = "yes" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(
            int id,
            string status)
        {
            string[] allowedStatuses =
            {
                "NeedsReview",
                "Qualified",
                "Rejected"
            };

            if (!allowedStatuses.Contains(status))
                return BadRequest("Nederīgs statuss.");

            var lead = await _context.Leads
                .FirstOrDefaultAsync(l => l.Id == id);

            if (lead == null)
                return NotFound();

            lead.Status = status;
            if (status == "Rejected") lead.IsBookmarked = false;

            await _context.SaveChangesAsync();

            TempData["Success"] =
                "Projekta statuss veiksmīgi atjaunināts.";

            return RedirectToAction(
                nameof(Details),
                new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RecalculateScores(
            [FromServices] LeadQualificationService qualification)
        {
            var leads = await _context.Leads.ToListAsync();

            foreach (var lead in leads)
            {
                var result = qualification.EvaluateV2(
                    lead.CompanyName,
                    lead.Description ?? "", lead.SourceType);

                lead.AILeadScore = result.Score;
            }

            await _context.SaveChangesAsync();

            TempData["Success"] =
                $"Pārvērtēti {leads.Count} projekti ar algoritmu 2.3. Statusi saglabāti.";

            return RedirectToAction(nameof(Index));
        }

        // JAUNS: vērtēšanas algoritma pārbaude
        // Neveic nekādas datubāzes izmaiņas.

        [HttpGet]
        public IActionResult TestQualification()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult TestQualification(
            string? title,
            string? description,
            [FromServices] LeadQualificationService qualification)
        {
            title ??= "";
            description ??= "";

            ViewBag.TestTitle = title;
            ViewBag.TestDescription = description;

            if (string.IsNullOrWhiteSpace(title) &&
                string.IsNullOrWhiteSpace(description))
            {
                ModelState.AddModelError(
                    "",
                    "Ievadi projekta nosaukumu vai aprakstu.");

                return View();
            }

            if (title.Length > 500 ||
                description.Length > 10000)
            {
                ModelState.AddModelError(
                    "",
                    "Teksts pārsniedz atļauto garumu.");

                return View();
            }

            var result = qualification.EvaluateV2(
                title,
                description);

            ViewBag.TestResult = result;

            return View();
        }


        [HttpGet]
        public async Task<IActionResult> QualificationAudit(
            [FromServices] LeadQualificationService qualification)
        {
            var leads = await _context.Leads
                .AsNoTracking()
                .OrderByDescending(l => l.AILeadScore)
                .ToListAsync();

            var results = leads.Select(lead =>
            {
                // Esošais algoritms
                var evaluation = qualification.Evaluate(
                    lead.CompanyName,
                    lead.Description ?? "");

                // Jaunais algoritms 2.3
                var evaluationV2 = qualification.EvaluateV2(
                    lead.CompanyName,
                    lead.Description ?? "", lead.SourceType);

                return new LeadAuditItem
                {
                    LeadId = lead.Id,
                    Title = lead.CompanyName,
                    OldScore = lead.AILeadScore,
                    NewScore = evaluation.Score,
                    IsQualified = evaluation.IsQualified,
                    Reason = evaluation.Reason,
                    CurrentStatus = lead.Status,

                    OrderConfidence = evaluationV2.OrderConfidence,
                    SkillMatch = evaluationV2.SkillMatch,
                    PriorityScore = evaluationV2.Score,
                    IsQualifiedV2 = evaluationV2.IsQualified,
                    OrderReason = evaluationV2.OrderReason,
                    SkillReason = evaluationV2.SkillReason
                };
            }).ToList();

            return View(results);
        }


    

    
[HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateApplicationAccess(
    int id,
    string? accessStatus,
    string? note,
    string? returnUrl)
        {
            if (accessStatus is not (null or "" or
                "Available" or "Unavailable" or "Closed"))
            {
                return BadRequest("Nederīgs pieejamības statuss.");
            }

            note = note?.Trim();

            if (note?.Length > 500)
            {
                return BadRequest("Piezīme nedrīkst pārsniegt 500 rakstzīmes.");
            }

            var lead = await _context.Leads.FindAsync(id);

            if (lead == null)
                return NotFound();

            lead.ApplicationAccessStatus =
                string.IsNullOrEmpty(accessStatus) ? null : accessStatus;

            lead.ApplicationAccessCheckedAtUtc =
                lead.ApplicationAccessStatus == null
                    ? null
                    : DateTime.UtcNow;

            lead.ApplicationAccessNote =
                lead.ApplicationAccessStatus == null
                    ? null
                    : note;

            await _context.SaveChangesAsync();

            if (!string.IsNullOrWhiteSpace(returnUrl) &&
                Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }

            return RedirectToAction(nameof(Index));
        }

    }
}