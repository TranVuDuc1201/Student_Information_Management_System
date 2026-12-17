using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SIMS.Migrations
{
    /// <inheritdoc />
    public partial class AddCourseSemesterColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Semester",
                table: "Courses",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Semester 1");

            migrationBuilder.UpdateData(
                table: "Courses",
                keyColumn: "CourseId",
                keyValue: new Guid("22222222-2222-2222-2222-222222222221"),
                column: "Semester",
                value: "Semester 1");

            migrationBuilder.UpdateData(
                table: "Courses",
                keyColumn: "CourseId",
                keyValue: new Guid("22222222-2222-2222-2222-222222222222"),
                column: "Semester",
                value: "Semester 2");

            // Idempotent backfill for existing non-seed courses across curriculum semesters (schedule-conflict-free bundles)
            migrationBuilder.Sql("UPDATE [Courses] SET [Semester] = N'Semester 1' WHERE [CourseCode] IN (N'DBI202', N'PRN222');");
            migrationBuilder.Sql("UPDATE [Courses] SET [Semester] = N'Semester 2' WHERE [CourseCode] IN (N'SE305', N'DSA201');");
            migrationBuilder.Sql("UPDATE [Courses] SET [Semester] = N'Semester 3' WHERE [CourseCode] IN (N'AI301', N'SEC304');");
            migrationBuilder.Sql("UPDATE [Courses] SET [Semester] = N'Semester 4' WHERE [CourseCode] IN (N'SWP391');");
            migrationBuilder.Sql("UPDATE [Courses] SET [Semester] = N'Semester 1' WHERE [Semester] IS NULL OR LTRIM(RTRIM([Semester])) = N'';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Semester",
                table: "Courses");
        }
    }
}
