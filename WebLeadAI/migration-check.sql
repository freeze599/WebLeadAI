CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
    "ProductVersion" TEXT NOT NULL
);

BEGIN TRANSACTION;
CREATE TABLE "Leads" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Leads" PRIMARY KEY AUTOINCREMENT,
    "CompanyName" TEXT NOT NULL,
    "Website" TEXT NULL,
    "Email" TEXT NULL,
    "SourceUrl" TEXT NULL,
    "SourceType" TEXT NOT NULL,
    "Description" TEXT NULL,
    "AILeadScore" INTEGER NOT NULL,
    "Status" TEXT NOT NULL,
    "CreatedAt" TEXT NOT NULL,
    "LastContactedAt" TEXT NULL
);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261021050158_InitialCreate', '10.0.0');

COMMIT;

BEGIN TRANSACTION;
ALTER TABLE "Leads" ADD "PublishedAt" TEXT NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261021092625_AddLeadPublishedAt', '10.0.0');

COMMIT;

BEGIN TRANSACTION;
ALTER TABLE "Leads" ADD "ProposalDraft" TEXT NULL;

ALTER TABLE "Leads" ADD "ProposalLanguage" TEXT NULL;

ALTER TABLE "Leads" ADD "ProposalSavedAt" TEXT NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261030140241_AddLeadProposalDraft', '10.0.0');

COMMIT;

BEGIN TRANSACTION;
ALTER TABLE "Leads" ADD "EstimatedBudget" TEXT NULL;

ALTER TABLE "Leads" ADD "SubmissionDeadline" TEXT NULL;

ALTER TABLE "Leads" ADD "BuyerName" TEXT NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261109150000_AddProcurementFields', '10.0.0');

COMMIT;

BEGIN TRANSACTION;
CREATE TABLE "LeadEmailOutbox" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_LeadEmailOutbox" PRIMARY KEY AUTOINCREMENT,
    "SourceUrl" TEXT NOT NULL,
    "Title" TEXT NOT NULL,
    "Score" INTEGER NOT NULL,
    "PublishedAt" TEXT NULL,
    "CreatedAtUtc" TEXT NOT NULL,
    "NextAttemptUtc" TEXT NOT NULL,
    "SentAtUtc" TEXT NULL,
    "Attempts" INTEGER NOT NULL,
    "LastError" TEXT NULL
);

CREATE UNIQUE INDEX "IX_LeadEmailOutbox_SourceUrl" ON "LeadEmailOutbox" ("SourceUrl");

CREATE INDEX "IX_LeadEmailOutbox_SentAtUtc_NextAttemptUtc" ON "LeadEmailOutbox" ("SentAtUtc", "NextAttemptUtc");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261126170000_AddLeadEmailOutbox', '10.0.0');

COMMIT;

BEGIN TRANSACTION;
ALTER TABLE "Leads" ADD "IsBookmarked" INTEGER NOT NULL DEFAULT 0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261130161324_AddLeadBookmark', '10.0.0');

COMMIT;

