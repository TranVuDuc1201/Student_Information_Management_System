using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SIMS.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SupportTickets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TargetFacultyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Category = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: false),
                    Priority = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    PreferredMeetingDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResponseMessage = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTickets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupportTickets_Faculties_TargetFacultyId",
                        column: x => x.TargetFacultyId,
                        principalTable: "Faculties",
                        principalColumn: "FacultyId",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_SupportTickets_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "SupportTickets",
                columns: new[] { "Id", "Category", "CreatedAt", "Message", "PreferredMeetingDate", "Priority", "ResponseMessage", "Status", "StudentId", "Subject", "TargetFacultyId", "TicketCode", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1"), "Academic Advising", new DateTime(2026, 11, 5, 9, 15, 0, 0, DateTimeKind.Utc), "Dear Dr. Vance, I would like to discuss selecting cloud-native electives for next semester and aligning my capstone project with microservices patterns.", new DateTime(2026, 11, 8, 10, 0, 0, 0, DateTimeKind.Utc), "Normal", "Great initiative, Duc! I recommend pairing CS402 with Distributed Systems next term. Your Clean Architecture capstone proposal is approved—let's review your milestone roadmap during Thursday office hours.", "Resolved", new Guid("33333333-3333-3333-3333-333333333333"), "Senior Capstone Architecture & Elective Planning", new Guid("11111111-1111-1111-1111-111111111111"), "ADV-2026-001", new DateTime(2026, 11, 6, 14, 30, 0, 0, DateTimeKind.Utc) },
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2"), "Grade Inquiry", new DateTime(2026, 11, 14, 8, 45, 0, 0, DateTimeKind.Utc), "Could you please share additional feedback on the SOLID refactoring rubric item from our APDP301 midterm so I can strengthen the final submission?", new DateTime(2026, 11, 20, 14, 0, 0, 0, DateTimeKind.Utc), "High", null, "In Review", new Guid("33333333-3333-3333-3333-333333333333"), "APDP301 Midterm Rubric Breakdown Clarification", new Guid("11111111-1111-1111-1111-111111111111"), "ADV-2026-002", null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_StudentId",
                table: "SupportTickets",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_TargetFacultyId",
                table: "SupportTickets",
                column: "TargetFacultyId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_TicketCode",
                table: "SupportTickets",
                column: "TicketCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SupportTickets");
        }
    }
}
