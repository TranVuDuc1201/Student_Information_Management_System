using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SIMS.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendanceRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AttendanceRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SessionNumber = table.Column<int>(type: "int", nullable: false),
                    SessionDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TimeSlot = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Room = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    InstructorNote = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_Enrollments_EnrollmentId",
                        column: x => x.EnrollmentId,
                        principalTable: "Enrollments",
                        principalColumn: "EnrollmentId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "AttendanceRecords",
                columns: new[] { "Id", "EnrollmentId", "InstructorNote", "RecordedAt", "Room", "SessionDate", "SessionNumber", "Status", "TimeSlot" },
                values: new object[,]
                {
                    { new Guid("88888888-8888-8888-8888-888888888881"), new Guid("66666666-6666-6666-6666-666666666661"), "Active participation in SOLID principles workshop.", new DateTime(2026, 10, 5, 11, 35, 0, 0, DateTimeKind.Utc), "Lab 402 - Tech Wing", new DateTime(2026, 10, 5, 9, 0, 0, 0, DateTimeKind.Utc), 1, "Present", "09:00 - 11:30" },
                    { new Guid("88888888-8888-8888-8888-888888888882"), new Guid("66666666-6666-6666-6666-666666666661"), "Completed dependency injection lab exercise on time.", new DateTime(2026, 10, 7, 11, 40, 0, 0, DateTimeKind.Utc), "Lab 402 - Tech Wing", new DateTime(2026, 10, 7, 9, 0, 0, 0, DateTimeKind.Utc), 2, "Present", "09:00 - 11:30" },
                    { new Guid("88888888-8888-8888-8888-888888888883"), new Guid("66666666-6666-6666-6666-666666666661"), "Arrived 10 minutes after lecture start; joined group review.", new DateTime(2026, 10, 12, 11, 32, 0, 0, DateTimeKind.Utc), "Lab 402 - Tech Wing", new DateTime(2026, 10, 12, 9, 0, 0, 0, DateTimeKind.Utc), 3, "Late", "09:00 - 11:30" },
                    { new Guid("88888888-8888-8888-8888-888888888884"), new Guid("66666666-6666-6666-6666-666666666661"), "Presented repository pattern architecture diagram.", new DateTime(2026, 10, 14, 11, 35, 0, 0, DateTimeKind.Utc), "Lab 402 - Tech Wing", new DateTime(2026, 10, 14, 9, 0, 0, 0, DateTimeKind.Utc), 4, "Present", "09:00 - 11:30" },
                    { new Guid("88888888-8888-8888-8888-888888888885"), new Guid("66666666-6666-6666-6666-666666666662"), "Cloud-native fundamentals and container orchestration overview.", new DateTime(2026, 10, 6, 15, 35, 0, 0, DateTimeKind.Utc), "Auditorium 2B", new DateTime(2026, 10, 6, 13, 30, 0, 0, DateTimeKind.Utc), 1, "Present", "13:30 - 15:30" },
                    { new Guid("88888888-8888-8888-8888-888888888886"), new Guid("66666666-6666-6666-6666-666666666662"), "Approved medical leave documentation submitted.", new DateTime(2026, 10, 8, 15, 40, 0, 0, DateTimeKind.Utc), "Auditorium 2B", new DateTime(2026, 10, 8, 13, 30, 0, 0, DateTimeKind.Utc), 2, "Excused", "13:30 - 15:30" },
                    { new Guid("88888888-8888-8888-8888-888888888887"), new Guid("66666666-6666-6666-6666-666666666662"), "Strong contribution during API gateway case study.", new DateTime(2026, 10, 13, 15, 35, 0, 0, DateTimeKind.Utc), "Auditorium 2B", new DateTime(2026, 10, 13, 13, 30, 0, 0, DateTimeKind.Utc), 3, "Present", "13:30 - 15:30" },
                    { new Guid("88888888-8888-8888-8888-888888888888"), new Guid("66666666-6666-6666-6666-666666666662"), "Unexcused absence; please review recorded microservices seminar.", new DateTime(2026, 10, 15, 15, 45, 0, 0, DateTimeKind.Utc), "Auditorium 2B", new DateTime(2026, 10, 15, 13, 30, 0, 0, DateTimeKind.Utc), 4, "Absent", "13:30 - 15:30" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_EnrollmentId_SessionNumber",
                table: "AttendanceRecords",
                columns: new[] { "EnrollmentId", "SessionNumber" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttendanceRecords");
        }
    }
}
