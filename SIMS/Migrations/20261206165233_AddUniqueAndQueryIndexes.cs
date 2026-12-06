using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SIMS.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueAndQueryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Safe, idempotent cleanup of any legacy duplicate rows before creating UNIQUE indexes.
            migrationBuilder.Sql(@"
                ;WITH DupAtt AS (
                    SELECT Id, ROW_NUMBER() OVER (PARTITION BY EnrollmentId, SessionNumber ORDER BY RecordedAt DESC, Id DESC) AS rn
                    FROM AttendanceRecords
                )
                DELETE FROM DupAtt WHERE rn > 1;

                ;WITH DupGpa AS (
                    SELECT Id, ROW_NUMBER() OVER (PARTITION BY StudentId, Semester ORDER BY Id DESC) AS rn
                    FROM SemesterGpaHistories
                )
                DELETE FROM DupGpa WHERE rn > 1;

                ;WITH DupStudentCode AS (
                    SELECT Id, StudentCode, ROW_NUMBER() OVER (PARTITION BY UPPER(LTRIM(RTRIM(StudentCode))) ORDER BY EnrollmentDate ASC, Id ASC) AS rn
                    FROM Students
                )
                UPDATE DupStudentCode
                SET StudentCode = LEFT(LTRIM(RTRIM(StudentCode)), 15) + '-' + CAST(rn AS NVARCHAR(4))
                WHERE rn > 1;

                ;WITH DupStudentEmail AS (
                    SELECT Id, Email, ROW_NUMBER() OVER (PARTITION BY LOWER(LTRIM(RTRIM(Email))) ORDER BY EnrollmentDate ASC, Id ASC) AS rn
                    FROM Students
                )
                UPDATE DupStudentEmail
                SET Email = LEFT('dup' + CAST(rn AS NVARCHAR(4)) + '_' + LTRIM(RTRIM(Email)), 100)
                WHERE rn > 1;

                ;WITH DupFacultyEmail AS (
                    SELECT FacultyId, Email, ROW_NUMBER() OVER (PARTITION BY LOWER(LTRIM(RTRIM(Email))) ORDER BY FacultyId ASC) AS rn
                    FROM Faculties
                )
                UPDATE DupFacultyEmail
                SET Email = LEFT('dup' + CAST(rn AS NVARCHAR(4)) + '_' + LTRIM(RTRIM(Email)), 100)
                WHERE rn > 1;

                ;WITH DupCourseCode AS (
                    SELECT CourseId, CourseCode, ROW_NUMBER() OVER (PARTITION BY UPPER(LTRIM(RTRIM(CourseCode))) ORDER BY CourseId ASC) AS rn
                    FROM Courses
                )
                UPDATE DupCourseCode
                SET CourseCode = LEFT(LTRIM(RTRIM(CourseCode)), 15) + '-' + CAST(rn AS NVARCHAR(4))
                WHERE rn > 1;
            ");

            migrationBuilder.DropIndex(
                name: "IX_SemesterGpaHistories_StudentId",
                table: "SemesterGpaHistories");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceRecords_EnrollmentId_SessionNumber",
                table: "AttendanceRecords");

            migrationBuilder.CreateIndex(
                name: "IX_Students_Email",
                table: "Students",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Students_StudentCode",
                table: "Students",
                column: "StudentCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SemesterGpaHistories_StudentId_Semester",
                table: "SemesterGpaHistories",
                columns: new[] { "StudentId", "Semester" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Faculties_Email",
                table: "Faculties",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Courses_CourseCode",
                table: "Courses",
                column: "CourseCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Severity",
                table: "AuditLogs",
                column: "Severity");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Timestamp",
                table: "AuditLogs",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_EnrollmentId_SessionNumber",
                table: "AttendanceRecords",
                columns: new[] { "EnrollmentId", "SessionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Students_Email",
                table: "Students");

            migrationBuilder.DropIndex(
                name: "IX_Students_StudentCode",
                table: "Students");

            migrationBuilder.DropIndex(
                name: "IX_SemesterGpaHistories_StudentId_Semester",
                table: "SemesterGpaHistories");

            migrationBuilder.DropIndex(
                name: "IX_Faculties_Email",
                table: "Faculties");

            migrationBuilder.DropIndex(
                name: "IX_Courses_CourseCode",
                table: "Courses");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_Severity",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_Timestamp",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceRecords_EnrollmentId_SessionNumber",
                table: "AttendanceRecords");

            migrationBuilder.CreateIndex(
                name: "IX_SemesterGpaHistories_StudentId",
                table: "SemesterGpaHistories",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_EnrollmentId_SessionNumber",
                table: "AttendanceRecords",
                columns: new[] { "EnrollmentId", "SessionNumber" });
        }
    }
}
