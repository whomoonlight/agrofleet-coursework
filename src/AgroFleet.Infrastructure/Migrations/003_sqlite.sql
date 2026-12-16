ALTER TABLE maintenance_rules ADD COLUMN "EstimatedMinutes" integer NOT NULL DEFAULT 60 CHECK ("EstimatedMinutes" BETWEEN 1 AND 1440);
ALTER TABLE maintenance_tasks ADD COLUMN "StartMinute" integer CHECK ("StartMinute" BETWEEN 0 AND 1439);
ALTER TABLE maintenance_tasks ADD COLUMN "PlannedMinutes" integer NOT NULL DEFAULT 60 CHECK ("PlannedMinutes" BETWEEN 1 AND 1440);
ALTER TABLE maintenance_tasks ADD COLUMN "ActualMinutes" integer CHECK ("ActualMinutes" BETWEEN 1 AND 20160);
ALTER TABLE maintenance_tasks ADD COLUMN "ChecklistSnapshot" TEXT;
ALTER TABLE maintenance_tasks ADD COLUMN "ChecklistEvidence" TEXT NOT NULL DEFAULT '';

CREATE TABLE planning_settings (
    "Id" TEXT PRIMARY KEY NOT NULL,
    "AveragingDays" integer NOT NULL CHECK ("AveragingDays" BETWEEN 2 AND 366),
    "WarningDays" integer NOT NULL CHECK ("WarningDays" BETWEEN 1 AND 90),
    "WarningPercent" integer NOT NULL CHECK ("WarningPercent" BETWEEN 1 AND 50),
    "DowntimeKopecksPerHour" INTEGER NOT NULL CHECK ("DowntimeKopecksPerHour" >= 0)
);
