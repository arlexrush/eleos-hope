using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace EleosHope.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "eleos");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "actors",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Organization = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Zone = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_actors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "care_cases",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportedByActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExactLocation = table.Column<Point>(type: "geography(Point,4326)", nullable: false),
                    public_area = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PeopleCount = table.Column<int>(type: "integer", nullable: false),
                    urgency_level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    urgency_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    consent_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    consent_note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Outcome = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ClosureReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_care_cases", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "commitments",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    OfferId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReservedQuantity = table.Column<int>(type: "integer", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commitments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Payload = table.Column<string>(type: "jsonb", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "providers",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_providers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "agent_mandates",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgentName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Scopes = table.Column<string[]>(type: "text[]", nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agent_mandates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_agent_mandates_actors_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "eleos",
                        principalTable: "actors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "case_needs",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsCovered = table.Column<bool>(type: "boolean", nullable: false),
                    CareCaseId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_needs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_case_needs_care_cases_CareCaseId",
                        column: x => x.CareCaseId,
                        principalSchema: "eleos",
                        principalTable: "care_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "case_observations",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportedByActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    CareCaseId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_observations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_case_observations_care_cases_CareCaseId",
                        column: x => x.CareCaseId,
                        principalSchema: "eleos",
                        principalTable: "care_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "case_resources_at_scene",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CareCaseId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_case_resources_at_scene", x => x.Id);
                    table.ForeignKey(
                        name: "FK_case_resources_at_scene_care_cases_CareCaseId",
                        column: x => x.CareCaseId,
                        principalSchema: "eleos",
                        principalTable: "care_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "commitment_legs",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CommitmentId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commitment_legs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_commitment_legs_commitments_CommitmentId",
                        column: x => x.CommitmentId,
                        principalSchema: "eleos",
                        principalTable: "commitments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "capacity_offers",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NodeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Resource = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    capacity_total = table.Column<int>(type: "integer", nullable: false),
                    capacity_reserved = table.Column<int>(type: "integer", nullable: false),
                    schedule_starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    schedule_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_capacity_offers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_capacity_offers_providers_ProviderId",
                        column: x => x.ProviderId,
                        principalSchema: "eleos",
                        principalTable: "providers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "provider_nodes",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    area_center = table.Column<Point>(type: "geography(Point,4326)", nullable: false),
                    area_radius_km = table.Column<double>(type: "double precision", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_provider_nodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_provider_nodes_providers_ProviderId",
                        column: x => x.ProviderId,
                        principalSchema: "eleos",
                        principalTable: "providers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "transport_offers",
                schema: "eleos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PassengerCapacity = table.Column<int>(type: "integer", nullable: false),
                    CargoCapacityKg = table.Column<int>(type: "integer", nullable: false),
                    WheelchairAccessible = table.Column<bool>(type: "boolean", nullable: false),
                    area_center = table.Column<Point>(type: "geography(Point,4326)", nullable: false),
                    area_radius_km = table.Column<double>(type: "double precision", nullable: false),
                    schedule_starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    schedule_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transport_offers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_transport_offers_providers_ProviderId",
                        column: x => x.ProviderId,
                        principalSchema: "eleos",
                        principalTable: "providers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_actors_SubjectId",
                schema: "eleos",
                table: "actors",
                column: "SubjectId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_agent_mandates_ActorId",
                schema: "eleos",
                table: "agent_mandates",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_capacity_offers_ExpiresAt",
                schema: "eleos",
                table: "capacity_offers",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_capacity_offers_NodeId",
                schema: "eleos",
                table: "capacity_offers",
                column: "NodeId");

            migrationBuilder.CreateIndex(
                name: "IX_capacity_offers_ProviderId",
                schema: "eleos",
                table: "capacity_offers",
                column: "ProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_capacity_offers_Resource",
                schema: "eleos",
                table: "capacity_offers",
                column: "Resource");

            migrationBuilder.CreateIndex(
                name: "IX_care_cases_ReportedByActorId",
                schema: "eleos",
                table: "care_cases",
                column: "ReportedByActorId");

            migrationBuilder.CreateIndex(
                name: "IX_case_needs_CareCaseId",
                schema: "eleos",
                table: "case_needs",
                column: "CareCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_case_observations_CareCaseId",
                schema: "eleos",
                table: "case_observations",
                column: "CareCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_case_resources_at_scene_CareCaseId",
                schema: "eleos",
                table: "case_resources_at_scene",
                column: "CareCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_commitment_legs_CommitmentId",
                schema: "eleos",
                table: "commitment_legs",
                column: "CommitmentId");

            migrationBuilder.CreateIndex(
                name: "IX_commitments_CaseId",
                schema: "eleos",
                table: "commitments",
                column: "CaseId");

            migrationBuilder.CreateIndex(
                name: "IX_commitments_OfferId",
                schema: "eleos",
                table: "commitments",
                column: "OfferId");

            migrationBuilder.CreateIndex(
                name: "IX_commitments_ProviderId",
                schema: "eleos",
                table: "commitments",
                column: "ProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_ProcessedAt_OccurredAt",
                schema: "eleos",
                table: "outbox_messages",
                columns: new[] { "ProcessedAt", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_provider_nodes_ProviderId",
                schema: "eleos",
                table: "provider_nodes",
                column: "ProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_providers_ActorId",
                schema: "eleos",
                table: "providers",
                column: "ActorId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_transport_offers_ProviderId",
                schema: "eleos",
                table: "transport_offers",
                column: "ProviderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_mandates",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "capacity_offers",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "case_needs",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "case_observations",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "case_resources_at_scene",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "commitment_legs",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "provider_nodes",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "transport_offers",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "actors",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "care_cases",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "commitments",
                schema: "eleos");

            migrationBuilder.DropTable(
                name: "providers",
                schema: "eleos");
        }
    }
}
