ALTER TABLE repair_orders ADD COLUMN "Severity" integer NOT NULL DEFAULT 1 CHECK ("Severity" BETWEEN 0 AND 3);
ALTER TABLE repair_orders ADD COLUMN "ReportedBy" uuid REFERENCES employees ("Id");
ALTER TABLE repair_orders ADD COLUMN "Started" date;
ALTER TABLE repair_orders ADD COLUMN "Cause" text NOT NULL DEFAULT '';
ALTER TABLE repair_orders ADD COLUMN "Result" text NOT NULL DEFAULT '';
ALTER TABLE repair_orders ADD COLUMN "DowntimeHours" numeric;
ALTER TABLE repair_orders ADD COLUMN "SuspectedCause" text NOT NULL DEFAULT '';
CREATE INDEX "IX_repair_orders_ReportedBy" ON repair_orders ("ReportedBy");

ALTER TABLE spare_parts ADD COLUMN "Category" text NOT NULL DEFAULT '';
ALTER TABLE spare_parts ADD COLUMN "Location" text NOT NULL DEFAULT '';
ALTER TABLE spare_parts ADD COLUMN "CompatibleModels" text NOT NULL DEFAULT '';

ALTER TABLE maintenance_tasks ADD COLUMN "PlannedCost" bigint;
