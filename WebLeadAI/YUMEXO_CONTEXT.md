# YUMEXO — active handoff to Codex
Date: 2026-12-02 | Current phase: 1.4, step 15.8 (Details form implemented and build verified; interactive save/reset verification pending).

## Repository and environment
- Git: https://github.com/freeze599/WebLeadAI.git; branch `yumexo-development`.
- Local project: `C:\Users\User\Desktop\Coding\SistemuProgrammesana\PT1\WebLeadAI\WebLeadAI`. Use `git rev-parse --show-toplevel` to locate repository root; the project may be a nested folder.
- ASP.NET Core MVC .NET 10, EF Core, SQLite (`webleadai.db`), Razor, existing Bootstrap/custom UI. Windows Visual Studio/PowerShell. `dotnet run` works; VS green button previously failed with exit 0xffffffff.
- Latest confirmed Git output BEFORE 1.4 edits: clean, in sync with origin; `e6d1c4d ymx 1.2`, `69447b9 ymx 1.2`, `10866f1 ymx 1.1`. Commit labels do not establish content. Verify actual code includes 1.3. Current 1.4 edits may be uncommitted. User has a `gsave` PowerShell helper (stage/commit/push), do not call without permission.
- Prior backups: `../webleadai-backup-before-yumexo.db`, `../webleadai-backup-before-regional-migration.db`. Latest requested `../webleadai-backup-before-access-migration.db` — verify exists before any further DB work. Local database and secrets intentionally ignored by Git; do not copy them into handoff or cloud.

## Product and constraints
YUMEXO is the public brand (yumexo.eu active; DNS not changed); WebLeadAI remains internal technical name. First personal agent, later LV/EN freelance aggregator, initially digital services. Budget-friendly, transparent access, no upfront application fees preferred; commissions after successful work acceptable. 14-day experiment, 10–15 hours extra code budget, 10 viable projects and personalized applications, ideally 2 conversations and one paying client. Business pricing €6.99/month tentative, unvalidated. See PRODUCT_VISION.md for wider roadmap. No public launch, billing, marketplace, chat or barter now.

## Confirmed progress through 1.3
See HISTORY_v1.3.md for detailed history and numerical evidence; its Git status is superseded by this document. Active sources SS.com, IUB/EIS, Freelancehunt; FH also automatic, shared import gate. Jobicy disabled, paid sources excluded. API budget, currency, bid count, expiry, project ID and regional flag stored in Lead. UAH used as a practical exclusion rule for current account, not proof of universal restrictions. Other currencies/unknown are not verified. Existing duplicates get metadata refresh in selected paths. Active filter excludes paid platforms, region-restricted and expired deadlines. No guarantee that missing-from-feed means closed. Qualification is rule-based, not AI; added Cyrillic WordPress normalization, multilingual build phrases, extra CMS recognition, Wix skill adjustment (separate test pending). Dynamic priority implemented in ProjectPriorityService and default Index sorting/UI: base + age + competition, clamp 0–100; base <=0 stays 0; unknown age/bids neutral. Age <=1d +15, <=3d +10, <=7d +5, <=14d -5, older -15. Bids <=10 +10, <=30 +5, <=60 0, <=100 -5, <=150 -10, >150 -15. These are experimental. Other sorts, actionability, detail view, email still may use base score; verify before modifying. 80 projects at last score recalculation, 20 active before cleanup; current counts unknown. WordPress FH ID 1667596 (25 EUR, Irish client) previously missed, now imported and user independently submitted application; no client reply confirmed.

## 1.4 progress since previous checkpoint
1. User reported clean Git and synced branch (above).
2. User reported manually rejecting Riga Tourism, Baltic Design SIA, Testa uzņēmums SIA and old Lemon.io job listings. No bulk deletion. Verify only if needed.
3. SourceAccessService.cs audited: Evaluate(Lead) delegates to ForUrl(lead.SourceUrl); source-level cost/policy via hostname; codes free/limited/paid/unknown, NoUpfrontPayment for free/limited. Keep this logic separate from per-project availability. Some source descriptions/limits are dated, do not treat as current verified policy. IUB/EIS source mapping and metadata may need later review.
4. Models/Lead.cs: user added `[StringLength(20)] public string? ApplicationAccessStatus { get; set; }`, `public DateTime? ApplicationAccessCheckedAtUtc { get; set; }`, `[StringLength(500)] public string? ApplicationAccessNote { get; set; }` after LastVerifiedAtUtc; build confirmed by user.
5. EF migration `AddApplicationAccessVerification` created. User pasted Up(): three nullable TEXT columns in Leads, maxLength 20/500 on strings, DateTime for timestamp. User confirmed database update/build. Down/snapshot and actual Git tracking not yet inspected.
6. LeadsController.cs: added POST `UpdateApplicationAccess(int id, string? accessStatus, string? note, string? returnUrl)` with antiforgery, validates null/empty/Available/Unavailable/Closed only; trims note, max 500, FindAsync by id via `_context`, updates status/timestamp UTC/note, clears all three on reset, SaveChangesAsync, checks Url.IsLocalUrl, otherwise redirects Index. User confirmed build. Existing auth fallback protects app. Verify actual implementation and tests.
7. Views/Leads/Details.cshtml: last assistant instructed inserting form directly below `<h5 class="mb-3">Projekta izvērtēšana</h5>` (verified present in uploaded PRE-change view line 212, outside subsequent forms). User has NOT confirmed insertion/build. Do not assume done, inspect first. Form spec below.

## Step 15.8 verification (2026-12-02)
- Existing working-tree form and POST action reviewed and preserved. The availability verification migration is tracked in Git. The local branch and its remote-tracking ref both point to de7a0b6.
- Compiled with .NET SDK 10.0.402 using an isolated artifacts path: 0 warnings, 0 errors. No application startup or database writes were performed. Saving, reloading and resetting through the UI remain to be verified.

## Step 15.8 specification
Inspect git status, current branch and current Lead model, migration, UpdateApplicationAccess action, Details.cshtml. Determine whether the form already exists. If missing, add once below existing heading, retaining current UI and all other forms. Use POST asp-action UpdateApplicationAccess, antiforgery (avoid redundant tokens if tag helper already provides it), hidden id and local returnUrl to Details. Select values empty (Nav pārbaudīts), Available (Pieejams), Unavailable (Nav pieejams), Closed (Projekts slēgts); reflect stored selection correctly (no literal selected=false HTML bug). Note textarea name `note`, maxlength 500, stored content, timestamp UTC display. If region restriction true, show warning and reason; do not imply manual status overrides it. Avoid nesting forms. Match existing CSS. Build and report actual output; test with disposable data if safe, otherwise ask user to test existing WordPress project manually and confirm after reload. Test valid save, reset, invalid status, overlong note, invalid id, local redirect. No live DB manipulation or migration rerun without permission. Stop after this coherent task; don't implement entire backlog yet.

## Effective project availability (2026-12-02)
- Implemented in ProjectAvailabilityService and shown in Details above the existing manual form. Precedence: regional restriction, expired deadline (UTC or Latvia local time for procurement), manual Closed/Unavailable/Available, Unknown. A manual Available result describes the checked account at the time of the check.
- Build verified with 0 warnings and 0 errors. An isolated check passed 11 scenarios covering precedence, deadline boundaries, saved statuses and reset. Browser interaction and live persistence remain pending.

## Active project filter (2026-12-02)
Index now uses the same project availability rules as Details for the active queue and still excludes paid sources. Saved, archive and all-records links use access=all. Build passed with zero warnings/errors; all 11 isolated availability cases checked the blocking flag. Browser navigation remains untested.

## Next steps

- Keep qualification status independent. Show badges and verification dates in Index and Details; align filters/counts and distinguish cost from availability. Existing paid filter should not be silently loosened.
- Check automatic verification: refresh known projects when possible; absence from limited API results is not closure. Never circumvent limits or region restrictions.
- Evaluate dynamic priority for email outbox, avoid suppressing unknown data or sending duplicate notifications; preserve email safety, no external sends without approval. Review score_asc, solo/actionable sort and details consistency. Tests for score bounds, zero base, date boundaries and Wix (not yet verified).
- Add quality sources only after verifying official access/API rules, practical Latvia application eligibility and no upfront cost. Reduce dependence on FH high competition. No paid scraping/403 bypass. Update outdated source documentation after evidence.
- Keep personal progress and test notes. Multiuser later: per-account application status belongs on user-project relation, not shared Lead; do not implement now.

## Limitations
This bundle is documentation, not a clone or live database backup. Uploaded source snapshots in ChatGPT predate some changes, so do not restore them over working code. All user-reported builds/migrations are reports, not independently executed by ChatGPT. Latest working tree, migration tracking, and actual form status must be inspected locally. No credentials included.
