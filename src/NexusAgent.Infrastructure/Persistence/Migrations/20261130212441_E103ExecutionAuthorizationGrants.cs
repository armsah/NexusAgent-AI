using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace NexusAgent.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class E103ExecutionAuthorizationGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agent_execution_authorization_grants",
                columns: table => new
                {
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkflowId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RequesterId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Scope = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    InputDigest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorizedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agent_execution_authorization_grants", x => x.ExecutionId);
                    table.CheckConstraint("ck_agent_grant_digest", "\"InputDigest\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_agent_grant_expiration", "\"ExpiresAt\" > \"AuthorizedAt\"");
                    table.CheckConstraint("ck_agent_grant_identity", "length(trim(\"TenantId\")) > 0 AND length(trim(\"RequesterId\")) > 0");
                    table.CheckConstraint("ck_agent_grant_scope", "\"Scope\" = 'agent-plan:resume'");
                    table.ForeignKey(
                        name: "FK_agent_execution_authorization_grants_agent_executions_Execu~",
                        column: x => x.ExecutionId,
                        principalTable: "agent_executions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agent_execution_authorization_grants_ExpiresAt",
                table: "agent_execution_authorization_grants",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_agent_execution_authorization_grants_TenantId_RequesterId_W~",
                table: "agent_execution_authorization_grants",
                columns: new[] { "TenantId", "RequesterId", "WorkflowId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_execution_authorization_grants");
        }
    }
}
