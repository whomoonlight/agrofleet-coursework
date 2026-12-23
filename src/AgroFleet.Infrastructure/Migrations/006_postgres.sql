ALTER TABLE expenses ADD COLUMN "FuelKind" text;
ALTER TABLE expenses ADD COLUMN "FuelUnitPrice" bigint;
ALTER TABLE expenses ADD COLUMN "MeterHours" numeric;
ALTER TABLE expenses ADD COLUMN "EmployeeId" uuid REFERENCES employees ("Id");
