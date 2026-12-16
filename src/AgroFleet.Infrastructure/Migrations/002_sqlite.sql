ALTER TABLE equipment ADD COLUMN "Specifications" TEXT NOT NULL DEFAULT '';

CREATE TABLE equipment_attachments (
    "Id" TEXT PRIMARY KEY NOT NULL,
    "MachineId" TEXT NOT NULL REFERENCES equipment ("Id"),
    "WorkId" TEXT REFERENCES maintenance_tasks ("Id"),
    "RepairId" TEXT REFERENCES repair_orders ("Id"),
    "Name" TEXT NOT NULL CHECK (length("Name") BETWEEN 1 AND 120),
    "MimeType" TEXT NOT NULL CHECK ("MimeType" IN ('application/pdf', 'image/jpeg', 'image/png')),
    "Added" TEXT NOT NULL,
    "Content" BLOB NOT NULL CHECK (length("Content") BETWEEN 1 AND 2097152),
    CHECK ("WorkId" IS NULL OR "RepairId" IS NULL)
);
CREATE INDEX "IX_equipment_attachments_MachineId" ON equipment_attachments ("MachineId");
CREATE INDEX "IX_equipment_attachments_RepairId" ON equipment_attachments ("RepairId");
CREATE INDEX "IX_equipment_attachments_WorkId" ON equipment_attachments ("WorkId");
