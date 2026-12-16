ALTER TABLE equipment ADD COLUMN "Specifications" text NOT NULL DEFAULT '';

CREATE TABLE equipment_attachments (
    "Id" uuid PRIMARY KEY NOT NULL,
    "MachineId" uuid NOT NULL REFERENCES equipment ("Id"),
    "WorkId" uuid REFERENCES maintenance_tasks ("Id"),
    "RepairId" uuid REFERENCES repair_orders ("Id"),
    "Name" text NOT NULL CHECK (length("Name") BETWEEN 1 AND 120),
    "MimeType" text NOT NULL CHECK ("MimeType" IN ('application/pdf', 'image/jpeg', 'image/png')),
    "Added" date NOT NULL,
    "Content" bytea NOT NULL CHECK (octet_length("Content") BETWEEN 1 AND 2097152),
    CHECK ("WorkId" IS NULL OR "RepairId" IS NULL)
);
CREATE INDEX "IX_equipment_attachments_MachineId" ON equipment_attachments ("MachineId");
CREATE INDEX "IX_equipment_attachments_RepairId" ON equipment_attachments ("RepairId");
CREATE INDEX "IX_equipment_attachments_WorkId" ON equipment_attachments ("WorkId");
