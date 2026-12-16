-- Схема AgroFleet 0.1.0, принятие новой или существующей базы.
CREATE TABLE IF NOT EXISTS "audit_log" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_audit_log" PRIMARY KEY,
    "Time" TEXT NOT NULL,
    "Actor" TEXT NOT NULL,
    "Command" TEXT NOT NULL
);


CREATE TABLE IF NOT EXISTS "departments" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_departments" PRIMARY KEY,
    "Name" TEXT NOT NULL
);


CREATE TABLE IF NOT EXISTS "fleet_checkpoint" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_fleet_checkpoint" PRIMARY KEY AUTOINCREMENT,
    "Version" INTEGER NOT NULL
);


CREATE TABLE IF NOT EXISTS "maintenance_rules" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_maintenance_rules" PRIMARY KEY,
    "Name" TEXT NOT NULL,
    "Category" TEXT NOT NULL,
    "Model" TEXT NOT NULL,
    "Hours" TEXT NULL,
    "Kilometers" TEXT NULL,
    "Days" INTEGER NULL,
    "SeasonMonth" INTEGER NULL,
    "SeasonDay" INTEGER NULL,
    "Checklist" TEXT NOT NULL,
    "PlannedCost" INTEGER NOT NULL,
    "Source" TEXT NOT NULL
);


CREATE TABLE IF NOT EXISTS "suppliers" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_suppliers" PRIMARY KEY,
    "Name" TEXT NOT NULL,
    "Contact" TEXT NOT NULL
);


CREATE TABLE IF NOT EXISTS "sync_operations" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_sync_operations" PRIMARY KEY,
    "Version" INTEGER NOT NULL,
    "Body" TEXT NOT NULL,
    "Actor" TEXT NOT NULL,
    "Pending" INTEGER NOT NULL
);


CREATE TABLE IF NOT EXISTS "employees" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_employees" PRIMARY KEY,
    "Name" TEXT NOT NULL,
    "Position" TEXT NOT NULL,
    "DepartmentId" TEXT NOT NULL,
    "Phone" TEXT NOT NULL,
    CONSTRAINT "FK_employees_departments_DepartmentId" FOREIGN KEY ("DepartmentId") REFERENCES "departments" ("Id")
);


CREATE TABLE IF NOT EXISTS "spare_parts" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_spare_parts" PRIMARY KEY,
    "Code" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Unit" TEXT NOT NULL,
    "Opening" INTEGER NOT NULL,
    "Minimum" INTEGER NOT NULL,
    "UnitPrice" INTEGER NOT NULL,
    "SupplierId" TEXT NULL,
    CONSTRAINT "FK_spare_parts_suppliers_SupplierId" FOREIGN KEY ("SupplierId") REFERENCES "suppliers" ("Id")
);


CREATE TABLE IF NOT EXISTS "equipment" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_equipment" PRIMARY KEY,
    "Inventory" TEXT NOT NULL,
    "Category" TEXT NOT NULL,
    "Manufacturer" TEXT NOT NULL,
    "Model" TEXT NOT NULL,
    "Year" INTEGER NOT NULL,
    "InitialHours" TEXT NOT NULL,
    "InitialKm" TEXT NOT NULL,
    "Commissioned" TEXT NOT NULL,
    "Status" INTEGER NOT NULL,
    "DepartmentId" TEXT NULL,
    "EmployeeId" TEXT NULL,
    "Serial" TEXT NOT NULL,
    "Registration" TEXT NOT NULL,
    "Location" TEXT NOT NULL,
    "Notes" TEXT NOT NULL,
    "Purchased" TEXT NULL,
    "PurchasePrice" INTEGER NOT NULL,
    CONSTRAINT "FK_equipment_departments_DepartmentId" FOREIGN KEY ("DepartmentId") REFERENCES "departments" ("Id"),
    CONSTRAINT "FK_equipment_employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "employees" ("Id")
);


CREATE TABLE IF NOT EXISTS "expenses" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_expenses" PRIMARY KEY,
    "MachineId" TEXT NOT NULL,
    "Day" TEXT NOT NULL,
    "Category" TEXT NOT NULL,
    "Amount" INTEGER NOT NULL,
    "FuelLiters" TEXT NOT NULL,
    CONSTRAINT "FK_expenses_equipment_MachineId" FOREIGN KEY ("MachineId") REFERENCES "equipment" ("Id")
);


CREATE TABLE IF NOT EXISTS "maintenance_tasks" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_maintenance_tasks" PRIMARY KEY,
    "MachineId" TEXT NOT NULL,
    "RuleId" TEXT NULL,
    "EmployeeId" TEXT NULL,
    "Title" TEXT NOT NULL,
    "Status" INTEGER NOT NULL,
    "Assigned" TEXT NULL,
    "Completed" TEXT NULL,
    "CompletionHours" TEXT NULL,
    "CompletionKm" TEXT NULL,
    "Cost" INTEGER NOT NULL,
    "Notes" TEXT NOT NULL,
    CONSTRAINT "FK_maintenance_tasks_employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "employees" ("Id"),
    CONSTRAINT "FK_maintenance_tasks_equipment_MachineId" FOREIGN KEY ("MachineId") REFERENCES "equipment" ("Id"),
    CONSTRAINT "FK_maintenance_tasks_maintenance_rules_RuleId" FOREIGN KEY ("RuleId") REFERENCES "maintenance_rules" ("Id")
);


CREATE TABLE IF NOT EXISTS "repair_orders" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_repair_orders" PRIMARY KEY,
    "MachineId" TEXT NOT NULL,
    "EmployeeId" TEXT NULL,
    "Description" TEXT NOT NULL,
    "Opened" TEXT NOT NULL,
    "Closed" TEXT NULL,
    "Status" INTEGER NOT NULL,
    "Cost" INTEGER NOT NULL,
    CONSTRAINT "FK_repair_orders_employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "employees" ("Id"),
    CONSTRAINT "FK_repair_orders_equipment_MachineId" FOREIGN KEY ("MachineId") REFERENCES "equipment" ("Id")
);


CREATE TABLE IF NOT EXISTS "usage_logs" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_usage_logs" PRIMARY KEY,
    "MachineId" TEXT NOT NULL,
    "EmployeeId" TEXT NOT NULL,
    "Start" TEXT NOT NULL,
    "End" TEXT NOT NULL,
    "StartHours" TEXT NOT NULL,
    "EndHours" TEXT NOT NULL,
    "Kilometers" TEXT NOT NULL,
    "Area" TEXT NOT NULL,
    "FuelLiters" TEXT NOT NULL,
    "Operation" TEXT NOT NULL,
    CONSTRAINT "FK_usage_logs_employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "employees" ("Id"),
    CONSTRAINT "FK_usage_logs_equipment_MachineId" FOREIGN KEY ("MachineId") REFERENCES "equipment" ("Id")
);


CREATE TABLE IF NOT EXISTS "maintenance_history" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_maintenance_history" PRIMARY KEY,
    "WorkId" TEXT NOT NULL,
    "Date" TEXT NOT NULL,
    "Action" TEXT NOT NULL,
    "Reason" TEXT NOT NULL,
    CONSTRAINT "FK_maintenance_history_maintenance_tasks_WorkId" FOREIGN KEY ("WorkId") REFERENCES "maintenance_tasks" ("Id")
);


CREATE TABLE IF NOT EXISTS "stock_reservations" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_stock_reservations" PRIMARY KEY,
    "PartId" TEXT NOT NULL,
    "Quantity" INTEGER NOT NULL,
    "WorkId" TEXT NOT NULL,
    "Released" INTEGER NOT NULL,
    CONSTRAINT "FK_stock_reservations_maintenance_tasks_WorkId" FOREIGN KEY ("WorkId") REFERENCES "maintenance_tasks" ("Id"),
    CONSTRAINT "FK_stock_reservations_spare_parts_PartId" FOREIGN KEY ("PartId") REFERENCES "spare_parts" ("Id")
);


CREATE TABLE IF NOT EXISTS "stock_transactions" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_stock_transactions" PRIMARY KEY,
    "PartId" TEXT NOT NULL,
    "Delta" INTEGER NOT NULL,
    "Kind" TEXT NOT NULL,
    "WorkId" TEXT NULL,
    "RepairId" TEXT NULL,
    "Cost" INTEGER NOT NULL,
    "Day" TEXT NOT NULL,
    CONSTRAINT "FK_stock_transactions_maintenance_tasks_WorkId" FOREIGN KEY ("WorkId") REFERENCES "maintenance_tasks" ("Id"),
    CONSTRAINT "FK_stock_transactions_repair_orders_RepairId" FOREIGN KEY ("RepairId") REFERENCES "repair_orders" ("Id"),
    CONSTRAINT "FK_stock_transactions_spare_parts_PartId" FOREIGN KEY ("PartId") REFERENCES "spare_parts" ("Id")
);


CREATE INDEX IF NOT EXISTS "IX_employees_DepartmentId" ON "employees" ("DepartmentId");


CREATE INDEX IF NOT EXISTS "IX_equipment_DepartmentId" ON "equipment" ("DepartmentId");


CREATE INDEX IF NOT EXISTS "IX_equipment_EmployeeId" ON "equipment" ("EmployeeId");


CREATE UNIQUE INDEX IF NOT EXISTS "IX_equipment_Inventory" ON "equipment" ("Inventory");


CREATE INDEX IF NOT EXISTS "IX_expenses_Day" ON "expenses" ("Day");


CREATE INDEX IF NOT EXISTS "IX_expenses_MachineId" ON "expenses" ("MachineId");


CREATE INDEX IF NOT EXISTS "IX_maintenance_history_WorkId" ON "maintenance_history" ("WorkId");


CREATE INDEX IF NOT EXISTS "IX_maintenance_tasks_EmployeeId" ON "maintenance_tasks" ("EmployeeId");


CREATE INDEX IF NOT EXISTS "IX_maintenance_tasks_MachineId_RuleId_Status" ON "maintenance_tasks" ("MachineId", "RuleId", "Status");


CREATE INDEX IF NOT EXISTS "IX_maintenance_tasks_RuleId" ON "maintenance_tasks" ("RuleId");


CREATE INDEX IF NOT EXISTS "IX_repair_orders_EmployeeId" ON "repair_orders" ("EmployeeId");


CREATE INDEX IF NOT EXISTS "IX_repair_orders_MachineId" ON "repair_orders" ("MachineId");


CREATE UNIQUE INDEX IF NOT EXISTS "IX_spare_parts_Code" ON "spare_parts" ("Code");


CREATE INDEX IF NOT EXISTS "IX_spare_parts_SupplierId" ON "spare_parts" ("SupplierId");


CREATE INDEX IF NOT EXISTS "IX_stock_reservations_PartId" ON "stock_reservations" ("PartId");


CREATE INDEX IF NOT EXISTS "IX_stock_reservations_WorkId" ON "stock_reservations" ("WorkId");


CREATE INDEX IF NOT EXISTS "IX_stock_transactions_PartId" ON "stock_transactions" ("PartId");


CREATE INDEX IF NOT EXISTS "IX_stock_transactions_RepairId" ON "stock_transactions" ("RepairId");


CREATE INDEX IF NOT EXISTS "IX_stock_transactions_WorkId" ON "stock_transactions" ("WorkId");


CREATE INDEX IF NOT EXISTS "IX_sync_operations_Version" ON "sync_operations" ("Version");


CREATE INDEX IF NOT EXISTS "IX_usage_logs_EmployeeId" ON "usage_logs" ("EmployeeId");


CREATE INDEX IF NOT EXISTS "IX_usage_logs_MachineId_Start" ON "usage_logs" ("MachineId", "Start");


