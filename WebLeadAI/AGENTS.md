# YUMEXO / WebLeadAI — repository instructions

Read `YUMEXO_CONTEXT.md` before working. Historical context: `HISTORY_v1.3.md`; product strategy: `PRODUCT_VISION.md`. Actual repository and current user instructions take precedence over historical documents.

- Communicate in Latvian, preserve English technical identifiers. Be critical, specific, and transparent about assumptions and unverified results.
- Work on `yumexo-development`, not master/main. Inspect git status and existing changes first; never discard user edits. One coherent task at a time; don't rewrite working code or broaden scope without reason.
- Use existing ASP.NET Core MVC .NET 10 / EF Core SQLite / Razor conventions. Verify actual paths, symbols and project layout. Build with `dotnet build` from the directory containing the project; run relevant tests if present. Do not claim tests passed without running them. Report changed files, results and remaining risks.
- Before DB schema changes, obtain approval, stop app, back up database, inspect generated migration (Up/Down and snapshot). No destructive DB operations, deployment, DNS changes, commit or push without user's explicit approval. Do not run live import, send emails or submit external applications as part of tests without approval. Use disposable test data when possible.
- Never expose or commit secrets, user secrets, DB files, backups, logs containing tokens, or generated publish output. Preserve auth, anti-forgery, safe local redirects and configuration conventions.
- Keep per-platform application cost distinct from per-project eligibility and project quality. Unknown is not free/available. Never bypass platform restrictions. Manual availability is account-specific; verified dates and automatic closure/restriction matter.
- Primary objective: get one actual paying client using this agent. Prefer useful available projects over volume. No marketplace, billing, rebrand refactor, database engine change or large redesign yet.
- At the end of each task, report concise progress and the next step. Update `YUMEXO_CONTEXT.md` after confirmed milestones, distinguishing implemented vs tested.
