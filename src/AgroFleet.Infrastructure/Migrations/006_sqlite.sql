ALTER TABLE expenses ADD COLUMN "FuelKind" TEXT;
ALTER TABLE expenses ADD COLUMN "FuelUnitPrice" INTEGER;
ALTER TABLE expenses ADD COLUMN "MeterHours" TEXT;
ALTER TABLE expenses ADD COLUMN "EmployeeId" TEXT REFERENCES employees ("Id");
