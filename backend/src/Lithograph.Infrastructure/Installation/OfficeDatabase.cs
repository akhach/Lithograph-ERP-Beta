using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using Npgsql;
using static Lithograph.Infrastructure.Installation.OfficePlan;
using static Lithograph.Infrastructure.Persistence.DatabaseOptionsValidator;

namespace Lithograph.Infrastructure.Installation;

internal static class OfficeDatabase
{
    internal const string Owner = OfficeOwner;
    private const string Roles = $"""
        current_user = session_user AND inet_server_addr() = '127.0.0.1'::inet
        AND NOT pg_is_in_recovery()
        AND (SELECT count(*) = 2 FROM pg_roles r
             WHERE rolname IN ('{Owner}', '{OfficeLogin}') AND rolcanlogin AND NOT rolsuper
             AND NOT rolcreaterole AND NOT rolreplication AND NOT rolbypassrls AND rolconfig IS NULL
             AND (rolname = '{Owner}' OR (NOT rolcreatedb AND NOT rolinherit))
             AND NOT EXISTS (SELECT FROM pg_auth_members WHERE member = r.oid)
             AND NOT EXISTS (SELECT FROM pg_auth_members WHERE roleid = r.oid)
             AND NOT EXISTS (SELECT FROM pg_db_role_setting WHERE setrole = r.oid))
        AND NOT EXISTS (SELECT FROM pg_database other WHERE other.datallowconn
                        AND other.datname <> '{OfficeDatabaseName}'
                        AND has_database_privilege('{OfficeLogin}', other.oid, 'CONNECT'))
        """;

    internal static async Task<NpgsqlConnection> OpenAsync(string connection, CancellationToken token)
    {
        var db = new NpgsqlConnection(connection);
        try
        {
            await db.OpenAsync(token);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    // No EF database creator, IF NOT EXISTS, overwrite or fallback database. The only
    // mutable metadata is the comment on the just-created, still closed database.
    internal static async Task RequireVacantAsync(NpgsqlConnection db, OfficePlan plan, CancellationToken token)
    {
        await using var check = new NpgsqlCommand($"""
            SELECT {Roles} AND current_database() = 'postgres' AND current_user = '{Owner}'
                AND (SELECT rolcreatedb FROM pg_roles WHERE rolname = current_user)
                AND (SELECT system_identifier::text FROM pg_control_system()) = $1
                AND NOT EXISTS (SELECT FROM pg_database WHERE datname NOT IN ('template0','template1','postgres'))
            """, db);
        check.Parameters.Add(new NpgsqlParameter<string> { TypedValue = plan.ClusterId });
        Require(await check.ExecuteScalarAsync(token) is true);
    }

    internal static async Task ProvisionAsync(NpgsqlConnection db, OfficePlan plan, string installation, CancellationToken token)
    {
        Require(InstallationIdentity.Parse(installation) is not null);
        await RequireVacantAsync(db, plan, token);
        await using var create = new NpgsqlCommand(
            $"CREATE DATABASE {OfficeDatabaseName} TEMPLATE template0 ALLOW_CONNECTIONS false", db);
        await create.ExecuteNonQueryAsync(token);
        await using var protect = new NpgsqlCommand($"""
            REVOKE ALL ON DATABASE {OfficeDatabaseName} FROM PUBLIC;
            COMMENT ON DATABASE {OfficeDatabaseName} IS '{installation}';
            GRANT CONNECT ON DATABASE {OfficeDatabaseName} TO {OfficeLogin};
            ALTER DATABASE {OfficeDatabaseName} ALLOW_CONNECTIONS true;
            """, db);
        await protect.ExecuteNonQueryAsync(token);
    }

    private const string OfficeDatabaseName = DatabaseOptionsValidator.OfficeDatabase;

    internal static async Task<IdentityRead> IdentityAsync(NpgsqlConnection db, bool owner, CancellationToken token)
    {
        await using var check = new NpgsqlCommand($"""
            SELECT shobj_description(d.oid, 'pg_database') FROM pg_database d
            WHERE d.datname = current_database() AND d.datname = '{OfficeDatabaseName}'
              AND pg_get_userbyid(d.datdba) = '{Owner}' AND current_user = '{(owner ? Owner : OfficeLogin)}'
              AND {Roles}
              AND NOT has_database_privilege('{OfficeLogin}', d.oid, 'CREATE,TEMP')
              AND NOT (SELECT rolcreatedb FROM pg_roles WHERE rolname = current_user)
              AND NOT EXISTS (SELECT FROM pg_namespace n WHERE has_schema_privilege('{OfficeLogin}', n.oid, 'CREATE'))
              AND NOT EXISTS (SELECT FROM pg_class c WHERE c.relowner = (SELECT oid FROM pg_roles WHERE rolname = '{OfficeLogin}'))
            """, db);
        return IdentityRead.FromValues(await check.ExecuteScalarAsync(token) as string);
    }

    internal static LithographDbContext Context(NpgsqlConnection db, CommandGate gate)
    {
        var options = new DbContextOptionsBuilder<LithographDbContext>();
        options.UseLithographNpgsql(db.ConnectionString).AddInterceptors(new TrackedWriteInterceptor(gate));
        var context = new LithographDbContext(options.Options, Options.Create(new PersistenceOptions()));
        context.Database.SetDbConnection(db, contextOwnsConnection: false);
        return context;
    }

    internal static async Task<bool> CompatibleAsync(LithographDbContext db, InstallationReceipt receipt,
        bool updating, CancellationToken token)
    {
        if (!receipt.MatchesHistory(db.Database.GetMigrations().ToArray(),
            (await db.Database.GetAppliedMigrationsAsync(token)).ToArray(), updating))
        {
            return false;
        }

        await using var check = new NpgsqlCommand($"""
            SELECT NOT has_table_privilege('{OfficeLogin}', 'platform.__ef_migrations',
                       'INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES')
               AND NOT has_table_privilege('{OfficeLogin}', 'access.installation_state',
                       'INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES')
               AND NOT EXISTS (SELECT FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
                   WHERE n.nspname IN ({SchemaNames}) AND c.relkind IN ('r','p')
                     AND (pg_get_userbyid(c.relowner) <> '{Owner}' OR
                          has_table_privilege('{OfficeLogin}', c.oid, 'TRUNCATE,TRIGGER,REFERENCES')
                          OR NOT has_table_privilege('{OfficeLogin}', c.oid, 'SELECT')
                          OR (c.oid NOT IN ('platform.__ef_migrations'::regclass, 'access.installation_state'::regclass)
                              AND NOT (has_table_privilege('{OfficeLogin}', c.oid, 'INSERT')
                                   AND has_table_privilege('{OfficeLogin}', c.oid, 'UPDATE')
                                   AND has_table_privilege('{OfficeLogin}', c.oid, 'DELETE')))))
            """, (NpgsqlConnection)db.Database.GetDbConnection());
        if (await check.ExecuteScalarAsync(token) is not true)
        {
            return false;
        }

        // History alone cannot show that a required table/column still exists.
        // Updates validate the old prefix before the script and the new model after it.
        if (!updating)
        {
            var expected = db.Model.GetRelationalModel().Tables
                .SelectMany(table => table.Columns.Select(column => (table.Schema, table.Name, column.Name))).ToHashSet();
            await using var columns = new NpgsqlCommand($"""
                SELECT n.nspname, c.relname, a.attname FROM pg_attribute a
                JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname IN ({SchemaNames}) AND c.relkind IN ('r','p') AND a.attnum > 0 AND NOT a.attisdropped
                """, (NpgsqlConnection)db.Database.GetDbConnection());
            await using var rows = await columns.ExecuteReaderAsync(token);
            while (await rows.ReadAsync(token))
            {
                expected.Remove((rows.GetString(0), rows.GetString(1), rows.GetString(2)));
            }

            return expected.Count == 0;
        }

        return true;
    }

    internal static async Task RequireFreshAsync(NpgsqlConnection db, CancellationToken token)
    {
        await using var check = new NpgsqlCommand("""
            SELECT NOT EXISTS (SELECT FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname NOT IN ('information_schema','public'))
               AND NOT EXISTS (SELECT FROM pg_class WHERE relnamespace = 'public'::regnamespace)
               AND NOT EXISTS (SELECT FROM pg_proc WHERE pronamespace = 'public'::regnamespace)
            """, db);
        Require(await check.ExecuteScalarAsync(token) is true);
    }

    private const string Schemas = "platform,access,company,people,files,partners,catalog,work,finance,purchasing,calculation,reporting";
    private static readonly string SchemaNames = "'" + Schemas.Replace(",", "','") + "'";

    // Only the forward script from this verified release, inside the existing
    // command runner's transaction on the already paired open owner connection.
    internal static async Task ApplyForwardAsync(LithographDbContext db, string from, CancellationToken token)
    {
        var known = db.Database.GetMigrations().ToArray();
        Require(known.Length > 0 && (from == Migration.InitialDatabase || known.Contains(from)));
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (from != known[^1])
        {
            var sql = db.GetService<IMigrator>().GenerateScript(from, known[^1], MigrationsSqlGenerationOptions.NoTransactions);
            await using var migrate = new NpgsqlCommand(sql, connection);
            await migrate.ExecuteNonQueryAsync(token);
        }

        await using var grants = new NpgsqlCommand($"""
            REVOKE ALL ON SCHEMA public FROM PUBLIC;
            GRANT USAGE ON SCHEMA {Schemas} TO {OfficeLogin};
            GRANT SELECT,INSERT,UPDATE,DELETE ON ALL TABLES IN SCHEMA {Schemas} TO {OfficeLogin};
            GRANT USAGE ON ALL SEQUENCES IN SCHEMA {Schemas} TO {OfficeLogin};
            REVOKE INSERT,UPDATE,DELETE ON platform.__ef_migrations, access.installation_state FROM {OfficeLogin};
            """, connection);
        await grants.ExecuteNonQueryAsync(token);
    }

    // One PostgreSQL snapshot, including a distinct count using DirectorMembership's
    // system-role predicate. Never infer provisioning from a missing Access row.
    internal static async Task<OfficeInitializationFacts> InitializationAsync(NpgsqlConnection db,
        InstallationReceipt receipt, bool pending, CancellationToken token)
    {
        await using var query = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM access.installation_state),
                   (SELECT initialized_at IS NOT NULL FROM access.installation_state WHERE id=1),
                   (SELECT count(*)::int FROM access.users),
                   (SELECT count(DISTINCT u.id)::int FROM access.users u JOIN access.user_roles ur ON ur.user_id=u.id
                      JOIN access.roles r ON r.id=ur.role_id WHERE u.is_active AND r.is_system AND r.normalized_name=$1)
            """, db);
        query.Parameters.Add(new NpgsqlParameter<string> { TypedValue = DirectorRole.NormalizedName });
        await using var row = await query.ExecuteReaderAsync(token);
        Require(await row.ReadAsync(token));
        var state = row.GetInt64(0) switch
        {
            0 => AccessInitialization.RowAbsent,
            1 when !row.IsDBNull(1) => row.GetBoolean(1) ? AccessInitialization.Initialized : AccessInitialization.Uninitialized,
            _ => AccessInitialization.Partial,
        };
        return receipt.Classify(state, row.GetInt32(2), row.GetInt32(3), pending);
    }
}
