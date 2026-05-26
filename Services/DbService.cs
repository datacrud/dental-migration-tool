using Microsoft.Data.SqlClient;

namespace DentalMigrationTool.Services;

public class DbService
{
    public string TargetConnectionString { get; }
    public string SourceConnectionString { get; }

    public DbService(string serverInstance, string sourceDb, string targetDb)
    {
        SourceConnectionString = $"Data Source={serverInstance};Initial Catalog={sourceDb};Integrated Security=True;TrustServerCertificate=True";
        TargetConnectionString = $"Data Source={serverInstance};Initial Catalog={targetDb};Integrated Security=True;TrustServerCertificate=True";
    }

    public SqlConnection OpenTargetAsync()
    {
        var conn = new SqlConnection(TargetConnectionString);
        conn.Open();
        return conn;
    }

    public SqlConnection OpenSourceAsync()
    {
        var conn = new SqlConnection(SourceConnectionString);
        conn.Open();
        return conn;
    }

    public async Task<bool> TestConnectionsAsync()
    {
        bool sourceOk = false;
        bool targetOk = false;

        try
        {
            await using var src = new SqlConnection(SourceConnectionString);
            await src.OpenAsync();
            sourceOk = true;
        }
        catch
        {
            sourceOk = false;
        }

        try
        {
            await using var tgt = new SqlConnection(TargetConnectionString);
            await tgt.OpenAsync();
            targetOk = true;
        }
        catch
        {
            targetOk = false;
        }

        string srcSymbol = sourceOk ? "[green]✓[/]" : "[red]✗[/]";
        string tgtSymbol = targetOk ? "[green]✓[/]" : "[red]✗[/]";

        Spectre.Console.AnsiConsole.MarkupLine($"  {srcSymbol} Source DB connection");
        Spectre.Console.AnsiConsole.MarkupLine($"  {tgtSymbol} Target DB connection");

        return sourceOk && targetOk;
    }

    public async Task<T?> ScalarAsync<T>(SqlConnection conn, string sql, params SqlParameter[] p)
    {
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 300 };
        cmd.Parameters.AddRange(p);
        var result = await cmd.ExecuteScalarAsync();
        if (result == null || result == DBNull.Value) return default;
        return (T)Convert.ChangeType(result, typeof(T));
    }

    public async Task<int> NonQueryAsync(SqlConnection conn, string sql, params SqlParameter[] p)
    {
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 300 };
        cmd.Parameters.AddRange(p);
        return await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<Dictionary<string, object?>>> QueryAsync(SqlConnection conn, string sql, params SqlParameter[] p)
    {
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 300 };
        cmd.Parameters.AddRange(p);

        var results = new List<Dictionary<string, object?>>();
        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            var row = new Dictionary<string, object?>();
            for (int i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            results.Add(row);
        }

        return results;
    }
}
