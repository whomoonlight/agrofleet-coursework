using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AgroFleet.IntegrationTests;

public sealed class MigrationTests
{
    [Fact]
    public async Task FuelRegistrationPersistsOnceAndRejectsMismatchedAmount()
    {
        var folder = Directory.CreateTempSubdirectory("agro-fuel-");
        try
        {
            var today = new DateOnly(2026, 12, 16);
            var fleet = FleetDemo.Create(today);
            var path = Path.Combine(folder.FullName, "fuel.db");
            var store = FleetStore.Sqlite(path);
            await store.Initialize(fleet);
            var employee = fleet.Employees.First();
            var machine = fleet.Machines.First();
            var fuel = new Expense(Guid.NewGuid(), machine.Id, today, "Топливо", FuelAccounting.Amount(12.5m, 6300),
                12.5m, "Дизельное топливо", 6300, fleet.Hours(machine), employee.Id);
            await Assert.ThrowsAsync<RuleViolation>(() => store.Apply(
                FleetOperations.New(fleet, "expense.add", fuel with { Amount = 2 }, today), "Инженер", true));
            var operation = FleetOperations.New(fleet, "expense.add", fuel, today);
            await store.Apply(operation, "Инженер", true);
            await store.Apply(operation, "Инженер", true);
            var reopened = FleetStore.Sqlite(path);
            await reopened.Initialize(null);
            var saved = Assert.Single((await reopened.Read()).Expenses.Where(x => x.Id == fuel.Id));
            Assert.Equal(fuel, saved);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task UpgradePreservesExistingFleetAndPersistsAttachments()
    {
        var folder = Directory.CreateTempSubdirectory("agro-migrate-");
        try
        {
            var day = new DateOnly(2026,12,16);
            string path = Path.Combine(folder.FullName,"existing.db");
            Guid id = Guid.NewGuid();
            var assembly = typeof(FleetStore).Assembly;
            await using (var connection = new SqliteConnection($"Data Source={path}"))
            {
                await connection.OpenAsync();
                var resource = assembly.GetManifestResourceNames().Single(s=>s.EndsWith("001_sqlite.sql"));
                using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
                await using var old = connection.CreateCommand();
                old.CommandText = await reader.ReadToEndAsync();
                await old.ExecuteNonQueryAsync();

                old.CommandText = """
                    INSERT INTO fleet_checkpoint ("Id", "Version") VALUES (1, 7);
                    INSERT INTO equipment VALUES
                      ($id, 'QA-1', 'Трактор', 'Учебная', 'Т01', 2025, '123', '12',
                       '2026-03-01', 0, NULL, NULL, 'С01', '', '', 'Прежняя запись', NULL, 0)
                    """;
                old.Parameters.AddWithValue("$id",id);
                await old.ExecuteNonQueryAsync();
            }

            var store = FleetStore.Sqlite(path);
            await store.Initialize(null);
            var fleet=await store.Read();
            var machine=Assert.Single(fleet.Machines);
            Assert.Equal(7,fleet.Revision);
            Assert.Equal(123,machine.InitialHours);
            Assert.Equal("Прежняя запись",machine.Notes);
            Assert.Equal("",machine.Specifications);
            var file = new Attachment(Guid.NewGuid(),id,null,null,"Паспорт.pdf","application/pdf",day,"%PDF-1.6\n%%EOF\n"u8.ToArray());
            var invalid = file with { Name = "../Паспорт.pdf" };
            await Assert.ThrowsAsync<RuleViolation>(()=>store.Apply(FleetOperations.New(fleet,"attachment.add",invalid,day),"Инженер",true));
            Assert.Empty((await store.Read()).Attachments);
            var op=FleetOperations.New(fleet,"attachment.add",file,day);
            await store.Apply(op,"Инженер",true);
            await store.Apply(op,"Инженер",true);
            var reopened=FleetStore.Sqlite(path);
            await reopened.Initialize(null);
            Assert.Single(await reopened.Pending());
            var data=await reopened.Read();
            Assert.Equal(8,data.Revision);
            Assert.Equal(file.Content,Assert.Single(data.Attachments).Content);
            var recovered=PortableData.OpenBackup(PortableData.MakeBackup(data));
            Assert.Equal(file.Id,Assert.Single(recovered.Attachments).Id);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            folder.Delete(true);
        }
    }
}
