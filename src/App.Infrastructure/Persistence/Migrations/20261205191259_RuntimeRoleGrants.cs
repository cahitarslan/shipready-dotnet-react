using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace App.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Least privilege for the runtime role. Migrations run as the owner role (app_owner); the
    /// service connects as app_runtime, which must already exist (db/init/01-roles.sh creates it).
    /// app_runtime gets only the DML it needs: no DDL, no DELETE on business tables, and only
    /// SELECT and INSERT on the audit log. A trigger makes the audit log append-only for every role.
    /// </summary>
    public partial class RuntimeRoleGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                GRANT USAGE ON SCHEMA public TO app_runtime;
                GRANT SELECT, INSERT, UPDATE, DELETE ON
                    "AspNetUsers", "AspNetRoles", "AspNetUserRoles", "AspNetUserClaims",
                    "AspNetUserLogins", "AspNetUserTokens", "AspNetRoleClaims"
                    TO app_runtime;
                GRANT SELECT, INSERT ON "DataProtectionKeys" TO app_runtime;
                GRANT SELECT, INSERT, UPDATE ON "Accounts" TO app_runtime;
                GRANT SELECT, INSERT ON "Transfers" TO app_runtime;
                GRANT SELECT, INSERT ON "AuditLog" TO app_runtime;
                GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO app_runtime;

                CREATE FUNCTION audit_log_is_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'AuditLog is append-only';
                END;
                $$;

                CREATE TRIGGER audit_log_append_only
                    BEFORE UPDATE OR DELETE ON "AuditLog"
                    FOR EACH ROW EXECUTE FUNCTION audit_log_is_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS audit_log_append_only ON "AuditLog";
                DROP FUNCTION IF EXISTS audit_log_is_append_only();
                REVOKE ALL ON ALL TABLES IN SCHEMA public FROM app_runtime;
                REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM app_runtime;
                REVOKE USAGE ON SCHEMA public FROM app_runtime;
                """);
        }
    }
}
