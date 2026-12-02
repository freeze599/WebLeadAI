# YUMEXO — projekta kontrolpunkts

Datums: 2026-12-02. Posms: YUMEXO 1.3, praktiska pārbaude pabeigta; pēdējais Git push vēl nav apstiprināts.

## Mērķis un pieeja
YUMEXO (yumexo.eu, domēns iegādāts un aktīvs) ir topošs starptautisks ārštata projektu katalogs un personalizēts aģents. Esošais WebLeadAI ir tehnoloģiskais pamats un iespējamais administrācijas panelis. ASP.NET Core MVC .NET 10, EF Core, SQLite, Razor; vēlāk iespējams PostgreSQL. Publiskā platforma sākotnēji digitālajiem pakalpojumiem, LV/EN, vienkārša kategoriju izvēle GetaPro stilā, bet savs dizains: provizoriski navy #111E2C, gold #D8BB80, light #F5F7FA, green #16A34A. Tagline: Opportunities without borders. Biznesa hipotēze: bezmaksas katalogs, maksas personalizēts aģents (orientējoši 6.99 EUR/mēn., nav validēts). Vispirms pierādīt vērtību: 14 dienu eksperiments, 10 izmantojami projekti un 10 personalizēti pieteikumi, mērķis 2 sarunas un 1 maksājošs klients. Tikai pēc tam plašāka platformas būvēšana.

## Git un infrastruktūra
- Repo: https://github.com/freeze599/WebLeadAI.git
- Zars: yumexo-development. Lokālā projekta mape: C:\Users\User\Desktop\Coding\SistemuProgrammesana\PT1\WebLeadAI\WebLeadAI.
- Izveidota DB rezerves kopija `../webleadai-backup-before-yumexo.db`, vēlāk `../webleadai-backup-before-regional-migration.db`.
- .gitignore papildināts ar DB, WAL/SHM, deployment/publish, arhīvu, lokālo konfigurāciju izņēmumiem; 1265 ģenerētie faili izņemti no aktīvās Git uzskaites. Vecā vēsture un master var vēl saturēt artefaktus; pilns drošības audits nav veikts. User Secrets atslēgu nosaukumi pārbaudīti, vērtības nav izpaustas.
- Apstiprināts Git push 52172c3 (`yumexo 1.1`), 2 faili, +63/-1. Lietotājs apstiprināja 1.2 saglabāšanu, bet hash nav redzēts. Pēdējā ieteiktā komanda: `gsave "yumexo 1.3 - improved qualification and dynamic priority"`; lietotājs vēl nav apstiprinājis tās izpildi. Nākamreiz pārbaudīt `git status` un `git log -5 --oneline` un vai migrācijas ir uzskaitītas Git. LF/CRLF brīdinājumi nebija kļūdas.

## Sākotnējais audits
Izskatīti Program.cs, Models/Lead.cs, Data/AppDbContext.cs, Services/LeadDiscoveryService.cs, Services/LeadQualificationService.cs, Controllers/LeadsController.cs; papildus FreelancehuntLeadSourceService.cs, RssLeadSourceService.cs un Views/Leads/Index.cshtml. Esošais aģents ir viena lietotāja rīks ar autentifikāciju, CSRF aizsardzību, manuālu un automātisku importu, kvalifikāciju, melnrakstiem, statusiem, e-pasta outbox. Nākotnē nodalīt kopīgos projektu datus no lietotāja darbībām (UserProject), ieviest kategorijas, lapošanu, DB indeksus, publisko katalogu un lomas. Pašlaik neieviešam mikropakalpojumus vai jaunu DB dzini.

## 1.1 — reģionālā pieejamība un metadati
Aktīvie avoti SS.com, IUB, Freelancehunt; Freelancehunt automātiski ik 10 min. Jobicy deaktivizēts, Codeur/Freelancer/Freelance.ua izslēgti piekļuves politikas dēļ. FH API kategorijas 96, 99, status 11; 5 lapas katrai prasmei, 250 ieraksti, 35 detaļu pieprasījumi; 10 min kešatmiņa. API atgriež budget.amount, budget.currency, bid_count, expired_at, ID.
- RssLeadItem papildināts: ExternalProjectId, BudgetAmount, BudgetCurrency, SubmissionDeadlineUtc, BidCount, IsRegionRestricted, RegionRestrictionReason.
- FreelancehuntLeadSourceService.cs: ReadBudget(), ParseProject metadati, YUMEXO_FH diagnostika. UAH atzīmēts kā ierobežots pašreizējam Latvijas kontam; citas vai nezināmas valūtas paliek nepārbaudītas, nevis garantēti pieejamas.
- LeadDiscoveryService.cs: reģionālais filtrs un YUMEXO_REGION diagnostika, UpdateProjectMetadata() jaunajiem un atkārtoti atrastajiem kvalificētajiem vai reģionāli ierobežotajiem esošajiem projektiem. Ierobežotie jaunie netiek importēti; esošie netiek dzēsti. Ne visi noraidītie esošie ieraksti tiek aktualizēti.
- Lead.cs: tie paši septiņi lauki + LastVerifiedAtUtc; migrācija AddRegionalAccessAndProjectMetadata. Sākumā migrācija bija tukša nesaglabāta Lead.cs dēļ; noņemta un izveidota atkārtoti, lietotājs apstiprināja DB update/build.
- LeadsController.cs: active filtrs izslēdz paid, IsRegionRestricted == true, beigušos SubmissionDeadlineUtc un Procurement SubmissionDeadline pēc Latvijas laika.
- Praktiskais tests: 52 FH projekti, 10 UAH izslēgti, 32 kvalifikācijā noraidīti, 10 kvalificēti (visi dublikāti), 0 jauni, bez API kļūdām; manuālais un automātiskais režīms vienāds. Aktīvie 21 → 19, IVAN.FIT un beidzies IUB iepirkums pazuda no aktīvā saraksta.

## 1.2 — budžets un konkurence UI
Views/Leads/Index.cshtml zem projekta nosaukuma rāda budžetu/valūtu, IUB EstimatedBudget EUR, nezināmu budžetu un BidCount (>=100 dzeltenā krāsā), reģionālo ierobežojumu, ja tāds redzams. Praktiski pārbaudīts: Website for a medical clinic 1000 USD, 200 piedāvājumi; HubSpot 107 piedāvājumi. Metadatu saglabāšana un attēlošana darbojas šiem ierakstiem.

## 1.3 — kvalifikācija un dinamiskā prioritāte
- Reāls testa projekts ID 1667596 `Натягнути шаблон вордпрес` (Stretch the WordPress template), 25 EUR, publicēts 01.12.2026., Īrijas klients. Lietotājs iesniedza piedāvājumu tieši Freelancehunt, saņemot platformas paziņojumu. Sākumā aģents to saņēma no API, bet noraidīja kvalifikācijā. Oriģināltekstā jaukti latīņu/kirilicas burti, drukas kļūdas, `ворд прес`, subdomēns, WordPress veidne, Miro, 200 preces CSV (tekstā CVS), Stripe, pārcelšana un testi. 25 EUR par visu darbu būtu ļoti zems budžets. Klienta atbilde nav zināma.
- LeadQualificationService.cs: Regex normalizē WordPress rakstību kirilicā un word press; buildWords papildināti ar ukraiņu/krievu veidņu uzstādīšanas un vietnes izstrādes frāzēm. TestQualification: 0 → 37/100, atbilstošs projekts. CMS sarakstā pievienoti HubSpot, Drupal, Magento, Bitrix. Wix, ja nav citu CMS, prasmju minimums 65 (marketplace ierobežojumi saglabāti); Wix atsevišķs praktiskais tests vēl nav veikts. Esošais algoritms ir noteikumu sistēma, nevis LLM.
- RecalculateScores: 80 projekti pārvērtēti, statusi saglabāti. UI tekstā joprojām 2.3; versijas marķējums jāatjaunina. HubSpot skill 55 → 25, pamata prioritāte 68 → 48.
- Jauns Services/ProjectPriorityService.cs: static Calculate(Lead), GetAgeScore(DateTime?), GetCompetitionScore(int?). Pamata AILeadScore <=0 dod 0; pārējiem Math.Clamp(base+age+competition,0,100). Vecums: <=1d +15; <=3d +10; <=7d +5; <=14d -5; >14d -15; nezināms/nākotne 0. Konkurence: <=10 +10; <=30 +5; <=60 0; <=100 -5; <=150 -10; >150 -15; nezināms/negatīvs 0. Eksperimentāli sliekšņi, nevis validēta prognoze.
- LeadsController.cs noklusējuma sort: OrderByDescending(ProjectPriorityService.Calculate), ThenByDescending(PublishedAt), ThenByDescending(CreatedAt).
- Index.cshtml prioritātes šūna rāda koriģēto skaitli, joslu un izvēršamu pamatojumu (pamata vērtējums, aktualitāte, konkurence); saglabāts brīdinājums par pamata vērtējuma pārrēķinu.
- Gala ekrānuzņēmumi: 20 aktīvie projekti, Website Manager 66, LMS 51, Mental Health 49, vietnes izstrāde 48, E-Commerce 47, vecais Сделать сайт 47, HubSpot 43. WordPress ID 1667596 beidzot redzams sarakstā: 25 EUR, 138 piedāvājumi, prioritāte 42. Importa uzlabojums un dinamiska šķirošana praktiski apstiprināti. Izvērstā pamatojuma saturs nav atsevišķi demonstrēts.

## Nākamā sesija — 1.4
1. Pārbaudīt/saglabāt 1.3 Git kontrolpunktu, ja vēl nav izdarīts; pārbaudīt migrācijas un modeļa izmaiņu uzskaiti.
2. Sakārtot vecos testa ierakstus (Riga Tourism, Baltic Design SIA, Testa uzņēmums SIA) un Lemon.io vakances. Nedzēst masveidā, saglabāt vēsturi; pārbaudīt konkrēto statusu/filtru loģiku.
3. Uzlabot faktiskās pieteikšanās pieejamības pārbaudi. UAH filtrs darbojas, bet nezināma valūta un citu valūtu projekti nav garantēti pieejami. Projekti, ko API vairs neatgriež, vēl var būt novecojuši.
4. Izvērtēt dinamiskās prioritātes izmantošanu e-pasta paziņojumiem (pašlaik pamata score; neieviest nepārbaudītu slieksni). Saskaņot prioritātes attēlojumu, alternatīvos filtrus un detaļu skatu; pārbaudīt 0 punktu pamatojumu un Wix testus.
5. Datu avotu kvalitāte un klāsts: FH dominance un 100–200 konkurenti daudziem projektiem. Meklēt legālus, bez priekšapmaksas izmantojamus, praktiski pieejamus avotus, vispirms validējot pieteikšanos. Nepievienot avotus tikai skaita pēc.
6. Turpināt reālo pieteikumu eksperimentu. Publiskais dizains, tulkošana, AI personalizētie melnraksti, lietotāju sistēma un monetizācija vēl nav realizēti.

## Darba stils
Viens konkrēts uzdevums vienā solī, precīzs fails un meklējamais fragments, uzreiz pilns aizvietojamais gala kods. Saglabāt visus failus Ctrl+Shift+S, dotnet build, tad pārbaudīt. Nepārrakstīt vienu un to pašu fragmentu vairākos secīgos soļos. Priekšroka reāliem rezultātiem, nevis teorijai. Lietotājs vēlas kritisku, nevis automātiski piekrītošu vērtējumu.

Piezīme: kontrolpunkts apkopo sarunas laikā apstiprināto progresu; tas nav pirmkoda vai datubāzes rezerves kopija un neapstiprina neapskatītu Git vēsturi.
