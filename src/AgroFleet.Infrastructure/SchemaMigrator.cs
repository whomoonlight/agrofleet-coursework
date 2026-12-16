using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AgroFleet.Infrastructure;

internal static class SchemaMigrator
{
    internal static async Task Apply(FleetDb db, CancellationToken ct)
    {
        bool postgres = db.Database.IsNpgsql();
        string provider = postgres ? "postgres" : "sqlite";
        var assembly = typeof(SchemaMigrator).Assembly;
        var files = assembly.GetManifestResourceNames()
            .Where(s => s.EndsWith($"_{provider}.sql", StringComparison.Ordinal))
            .OrderBy(s => s, StringComparer.Ordinal).ToArray();
        if (files.Length == 0) throw new InvalidOperationException($"Миграции {provider} отсутствуют.");

        await db.Database.OpenConnectionAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        DbConnection connection = db.Database.GetDbConnection();
        async Task Execute(string sql, params (string Name, object Value)[] values)
        {
            await using var command = connection.CreateCommand();
            command.Transaction = tx.GetDbTransaction();
            command.CommandText = sql;
            foreach (var (name, value) in values)
            {
                var parameter = command.CreateParameter();
                parameter.ParameterName = name;
                parameter.Value = value;
                command.Parameters.Add(parameter);
            }
            await command.ExecuteNonQueryAsync(ct);
        }

        if (postgres) await Execute("SELECT pg_advisory_xact_lock(12052311)");
        await Execute("""
            CREATE TABLE IF NOT EXISTS fleet_schema_migrations (
                version integer PRIMARY KEY,
                checksum varchar(64) NOT NULL
            )
            """);
        var applied = new Dictionary<int, string>();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = tx.GetDbTransaction();
            command.CommandText = "SELECT version, checksum FROM fleet_schema_migrations";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) applied.Add(reader.GetInt32(0), reader.GetString(1));
        }

        if (applied.Count > files.Length || applied.Keys.Any(v => v < 1 || v > applied.Count))
            throw new InvalidOperationException("История схемы неизвестна этой версии AgroFleet.");
        for (int i = 0; i < files.Length; i++)
        {
            int version = i + 1;
            var file = files[i];
            if (!file.Contains($".{version:D3}_", StringComparison.Ordinal))
                throw new InvalidOperationException("Нарушена последовательность миграций.");
            using var stream = assembly.GetManifestResourceStream(file)!;
            using var reader = new StreamReader(stream);
            string sql = await reader.ReadToEndAsync(ct);
            string checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql.Replace("\r\n","\n"))));
            if (applied.TryGetValue(version, out var saved))
            {
                if (saved != checksum) throw new InvalidOperationException($"Изменился исходник миграции {version:D3}.");
                continue;
            }

            await Execute(sql);
            await Execute("INSERT INTO fleet_schema_migrations (version, checksum) VALUES (@version, @checksum)",
                ("version",version), ("checksum",checksum));
        }
        await tx.CommitAsync(ct);
    }
}
