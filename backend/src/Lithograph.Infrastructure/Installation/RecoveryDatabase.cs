using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using static Lithograph.Infrastructure.Installation.OfficePlan;
using static Lithograph.Infrastructure.Persistence.DatabaseOptionsValidator;

namespace Lithograph.Infrastructure.Installation;

// Standalone PG18 maintenance tools, never a shell, PATH lookup or password
// argument. The child alone gets the libpq settings. No native diagnostics escape.
internal static class RecoveryDatabase
{
    internal static ProcessStartInfo Tool(string executable, string? connection, params string[] arguments)
    {
        Require(executable is "pg_restore" or "pg_dump");
        var bin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PostgreSQL\18\bin");
        var start = new ProcessStartInfo(Path.Combine(bin, executable + ".exe"))
        {
            UseShellExecute = false, WorkingDirectory = bin, RedirectStandardError = true,
            RedirectStandardOutput = true, RedirectStandardInput = true, CreateNoWindow = true,
        };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("PG", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            start.Environment.Remove(key);
        }
        if (connection is not null)
        {
            var selection = new NpgsqlConnectionStringBuilder(connection);
            Require(selection.Host == "127.0.0.1" && selection.Database == DatabaseOptionsValidator.OfficeDatabase
                && selection.Username == (executable == "pg_dump" ? OfficeBackup : OfficeOwner)
                && !string.IsNullOrWhiteSpace(selection.Password));
            start.Environment["PGPASSWORD"] = selection.Password;
            start.Environment["PGSSLMODE"] = "verify-full";
            start.Environment["PGGSSENCMODE"] = "disable";
            start.Environment["PGREQUIREAUTH"] = "scram-sha-256";
            start.Environment["PGCONNECT_TIMEOUT"] = "5";
            start.ArgumentList.Add("--no-password");
            start.ArgumentList.Add("--dbname");
            start.ArgumentList.Add($"host=127.0.0.1 port={selection.Port} dbname={DatabaseOptionsValidator.OfficeDatabase} user={selection.Username}");
        }
        foreach (var arg in arguments)
        {
            start.ArgumentList.Add(arg);
        }
        return start;
    }

    internal static void Run(ProcessStartInfo info, Stream output)
    {
        using var child = Process.Start(info)!;
        child.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(20));
        using var stop = timeout.Token.Register(() =>
        {
            try { child.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        try
        {
            var errors = DrainErrors(child.StandardError.BaseStream);
            child.StandardOutput.BaseStream.CopyTo(output);
            child.WaitForExit();
            Require(!errors.GetAwaiter().GetResult() && child.ExitCode == 0 && !timeout.IsCancellationRequested);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
                child.WaitForExit();
            }
        }

        static async Task<bool> DrainErrors(Stream stream)
        {
            var diagnostics = await stream.ReadAsync(new byte[1]) != 0;
            await stream.CopyToAsync(Stream.Null);
            return diagnostics;
        }
    }

    internal static void CheckArchive(string archive) =>
        Run(Tool("pg_restore", null, "--exit-on-error", "--file=NUL", archive), Stream.Null);

    internal static void Restore(string owner, string archive) =>
        Run(Tool("pg_restore", owner, "--single-transaction", "--exit-on-error", "--no-owner", archive), Stream.Null);

    internal static async Task CheckCluster(NpgsqlConnection db, OfficePlan plan, bool backup, CancellationToken token)
    {
        // Independently pinned system identifier, not just a matching DB comment.
        await using var command = new NpgsqlCommand($"""
            SELECT current_database() = '{DatabaseOptionsValidator.OfficeDatabase}' AND current_user = session_user
              AND inet_server_addr() = '127.0.0.1'::inet AND inet_server_port() = $1
              AND current_setting('server_version_num')::integer / 10000 = 18
              AND NOT pg_is_in_recovery() AND (SELECT system_identifier::text FROM pg_control_system()) = $2
              AND (NOT $3 OR (r.rolname = '{OfficeBackup}' AND NOT r.rolsuper AND NOT r.rolcreatedb
                 AND NOT r.rolcreaterole AND NOT r.rolbypassrls AND NOT r.rolreplication AND NOT r.rolinherit
                 AND r.rolconfig IS NULL AND NOT EXISTS (SELECT FROM pg_auth_members WHERE member=r.oid OR roleid=r.oid)
                 AND NOT has_database_privilege(current_database(), 'TEMP,CREATE')
                 AND NOT EXISTS (SELECT FROM pg_namespace WHERE has_schema_privilege(oid, 'CREATE'))
                 AND NOT EXISTS (SELECT FROM pg_class c JOIN pg_namespace n ON c.relnamespace=n.oid
                     WHERE n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'
                       AND (c.relowner=r.oid OR (c.relkind IN ('r','p') AND (NOT has_table_privilege(c.oid, 'SELECT')
                            OR has_table_privilege(c.oid, 'INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES')))
                         OR (c.relkind='S' AND (NOT has_sequence_privilege(c.oid,'SELECT')
                            OR has_sequence_privilege(c.oid,'UPDATE,USAGE')))))))
            FROM pg_roles r WHERE r.rolname=current_user
            """, db);
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = plan.DatabasePort });
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = plan.ClusterId });
        command.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = backup });
        await using var row = await command.ExecuteReaderAsync(token);
        Require(await row.ReadAsync(token) && row.GetBoolean(0));
    }

    internal static async Task<RecoveryImage[]> Images(LithographDbContext context, CancellationToken token) =>
        await context.StoredFiles.AsNoTracking().OrderBy(file => file.Id)
            .Select(file => new RecoveryImage(file.StorageName, file.ByteSize, file.ChecksumSha256)).ToArrayAsync(token);

    // Compare deterministic multiset digests of business rows, including tables
    // outside EF (allocation epochs etc.). Never materialize row text in a report.
    internal static async Task<string> Records(NpgsqlConnection db, CancellationToken token)
    {
        var tables = new List<string>();
        await using (var query = new NpgsqlCommand("""
            SELECT format('%I.%I', schemaname, tablename) COLLATE "C" AS qualified FROM pg_tables
            WHERE schemaname !~ '^pg_' AND schemaname <> 'information_schema'
              AND (schemaname,tablename) <> ('access','sessions') ORDER BY 1
            """, db))
        {
            await using var rows = await query.ExecuteReaderAsync(token);
            while (await rows.ReadAsync(token))
            {
                tables.Add(rows.GetString(0));
            }
        }
        Require(tables.Contains("work.orders") && tables.Contains("files.stored_files") && tables.Contains("finance.receipts"));
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var table in tables)
        {
            digest.AppendData(Encoding.UTF8.GetBytes(table + "\n"));
            await using var query = new NpgsqlCommand(
                $"SELECT to_jsonb(t)::text COLLATE \"C\" FROM ONLY {table} t ORDER BY 1", db);
            await using var rows = await query.ExecuteReaderAsync(token);
            while (await rows.ReadAsync(token))
            {
                digest.AppendData(Encoding.UTF8.GetBytes(rows.GetString(0) + "\n"));
            }
        }
        return Convert.ToHexStringLower(digest.GetHashAndReset());
    }

    internal static async Task<RecoveryPoint> Snapshot(OfficePlan plan, InstallationReceipt receipt, string connection,
        byte[] releaseManifest, RecoveryStore store, CancellationToken token)
    {
        await using var db = await OfficeDatabase.OpenAsync(connection, token);
        var gate = new CommandGate();
        await using var context = OfficeDatabase.Context(db, gate);
        var host = Host.CreateEmptyApplicationBuilder(new() { EnvironmentName = OfficeEnvironment.Local });
        var locks = new LockHelper(context, host.Environment, NullLogger<LockHelper>.Instance);
        var runner = new CommandRunner(context, gate, locks, TimeProvider.System, Options.Create(new AuthenticationOptions()),
            NullLogger<CommandRunner>.Instance);
        return await runner.ReadSnapshotAsync(async ct =>
        {
            var time = DateTimeOffset.Now;
            await CheckCluster(db, plan, true, ct);
            string snapshot;
            await using (var export = new NpgsqlCommand("""
                SELECT pg_export_snapshot(), shobj_description(oid,'pg_database')
                FROM pg_database WHERE datname=current_database()
                """, db))
            {
                await using var row = await export.ExecuteReaderAsync(ct);
                Require(await row.ReadAsync(ct) && row.GetString(1) == receipt.Installation);
                snapshot = row.GetString(0);
            }

            var images = await Images(context, ct);
            // Final names are immutable. A concurrent delete either leaves the
            // exact snapshot bytes available in the store or aborts this point.
            store.Capture(images, name => PackagedFrontendFiles.OpenSingleFile(Path.Combine(plan.Artwork, name)));
            var records = await Records(db, ct);
            var dump = store.Dump(output => Run(Tool("pg_dump", connection, "--format=custom",
                "--exclude-table-data=access.sessions", "--lock-wait-timeout=5s", "--snapshot=" + snapshot), output));
            return new RecoveryPoint(1, time, receipt, plan.ClusterId, releaseManifest, dump, records, images);
        }, token);
    }
}
