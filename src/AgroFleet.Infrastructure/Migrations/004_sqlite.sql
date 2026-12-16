ALTER TABLE repair_orders ADD COLUMN "Severity" integer NOT NULL DEFAULT 1 CHECK ("Severity" BETWEEN 0 AND 3);
ALTER TABLE repair_orders ADD COLUMN "ReportedBy" TEXT REFERENCES employees ("Id");
ALTER TABLE repair_orders ADD COLUMN "Started" TEXT;
ALTER TABLE repair_orders ADD COLUMN "Cause" TEXT NOT NULL DEFAULT '';
ALTER TABLE repair_orders ADD COLUMN "Result" TEXT NOT NULL DEFAULT '';
ALTER TABLE repair_orders ADD COLUMN "DowntimeHours" TEXT;
ALTER TABLE repair_orders ADD COLUMN "SuspectedCause" TEXT NOT NULL DEFAULT '';
CREATE INDEX "IX_repair_orders_ReportedBy" ON repair_orders ("ReportedBy");

ALTER TABLE spare_parts ADD COLUMN "Category" TEXT NOT NULL DEFAULT '';
ALTER TABLE spare_parts ADD COLUMN "Location" TEXT NOT NULL DEFAULT '';
ALTER TABLE spare_parts ADD COLUMN "CompatibleModels" TEXT NOT NULL DEFAULT '';

ALTER TABLE maintenance_tasks ADD COLUMN "PlannedCost" INTEGER;
