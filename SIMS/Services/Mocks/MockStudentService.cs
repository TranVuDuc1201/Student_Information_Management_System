using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;
using SIMS.Services.Interfaces;

namespace SIMS.Services.Mocks
{
    public class MockStudentService : IStudentService
    {
        public Task<StudentDashboardViewModel> GetDashboardDataAsync(string userEmail)
        {
            var vm = new StudentDashboardViewModel
            {
                StudentId = Guid.NewGuid(),
                StudentCode = "BH02383",
                FullName = "Tran Vu Duc",
                Email = "ductvbh02383@fpt.edu.vn",
                MajorProgram = "Software Engineering (B.Sc)",
                AcademicYear = "Senior Year (2026 - 2027)",
                AvatarUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80",
                CumulativeGpa = 3.82,
                MaxGpa = 4.0,
                CompletedCredits = 112,
                TotalRequiredCredits = 135,
                AcademicStanding = "Distinction / First Class Honors",
                EnrolledCourses = new List<CourseEnrollmentCardViewModel>
                {
                    new CourseEnrollmentCardViewModel
                    {
                        CourseId = Guid.NewGuid(),
                        CourseCode = "APDP301",
                        CourseName = "Applied Programming & Design Principles",
                        InstructorName = "Dr. Michael Vance",
                        Credits = 4,
                        ProgressPercentage = 85,
                        CurrentGrade = "A",
                        ScheduleTime = "Mon, Wed (09:00 - 11:30)",
                        Room = "Lab 402 - Tech Wing",
                        ColorClass = "primary"
                    },
                    new CourseEnrollmentCardViewModel
                    {
                        CourseId = Guid.NewGuid(),
                        CourseCode = "CS402",
                        CourseName = "Cloud Architecture & Microservices",
                        InstructorName = "Prof. Elena Rostova",
                        Credits = 3,
                        ProgressPercentage = 68,
                        CurrentGrade = "A-",
                        ScheduleTime = "Tue, Thu (13:30 - 15:30)",
                        Room = "Auditorium 2B",
                        ColorClass = "accent-purple"
                    },
                    new CourseEnrollmentCardViewModel
                    {
                        CourseId = Guid.NewGuid(),
                        CourseCode = "DB305",
                        CourseName = "High-Performance Distributed Databases",
                        InstructorName = "Assoc. Prof. Alex Chen",
                        Credits = 3,
                        ProgressPercentage = 92,
                        CurrentGrade = "A+",
                        ScheduleTime = "Friday (08:00 - 11:00)",
                        Room = "Server Lab Alpha",
                        ColorClass = "accent-cyan"
                    },
                    new CourseEnrollmentCardViewModel
                    {
                        CourseId = Guid.NewGuid(),
                        CourseCode = "UX210",
                        CourseName = "Design Systems & Human-Centered UX",
                        InstructorName = "Sarah Jenkins, M.Des",
                        Credits = 3,
                        ProgressPercentage = 75,
                        CurrentGrade = "B+",
                        ScheduleTime = "Thu (15:45 - 18:00)",
                        Room = "Studio 105",
                        ColorClass = "accent-pink"
                    }
                },
                Notifications = new List<StudentNotificationItemViewModel>
                {
                    new StudentNotificationItemViewModel
                    {
                        Id = Guid.NewGuid(),
                        Title = "Midterm Examination Scheduled",
                        Message = "APDP301 design presentation is confirmed for next Monday at 09:00 AM.",
                        Timestamp = DateTime.UtcNow.AddHours(-2),
                        TimeAgo = "2 hours ago",
                        Category = "Exam",
                        IsUnread = true
                    },
                    new StudentNotificationItemViewModel
                    {
                        Id = Guid.NewGuid(),
                        Title = "Course Materials Published",
                        Message = "New slides for Cloud Architecture (Week 8) are available for download.",
                        Timestamp = DateTime.UtcNow.AddHours(-6),
                        TimeAgo = "6 hours ago",
                        Category = "Notice",
                        IsUnread = true
                    },
                    new StudentNotificationItemViewModel
                    {
                        Id = Guid.NewGuid(),
                        Title = "Grading Feedback Released",
                        Message = "Your Lab Assignment 3 for Distributed Databases was graded: 98/100.",
                        Timestamp = DateTime.UtcNow.AddDays(-1),
                        TimeAgo = "Yesterday",
                        Category = "Assignment",
                        IsUnread = false
                    }
                },
                SemesterGpaHistory = new List<GpaBreakdownItemViewModel>
                {
                    new GpaBreakdownItemViewModel { Semester = "Sem 1", Gpa = 3.65 },
                    new GpaBreakdownItemViewModel { Semester = "Sem 2", Gpa = 3.72 },
                    new GpaBreakdownItemViewModel { Semester = "Sem 3", Gpa = 3.80 },
                    new GpaBreakdownItemViewModel { Semester = "Sem 4", Gpa = 3.82 }
                }
            };

            return Task.FromResult(vm);
        }

        public Task<StudentCoursesViewModel> GetStudentCoursesAsync(string userEmail, string? searchQuery = null)
        {
            var vm = new StudentCoursesViewModel
            {
                FullName = "Tran Vu Duc",
                StudentCode = "BH02383",
                MajorProgram = "Software Engineering (B.Sc)",
                AvatarUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80",
                TotalEnrolledCount = 1,
                TotalEnrolledCredits = 4,
                MaxAllowedCredits = 24,
                SearchQuery = searchQuery,
                EnrolledCourses = new List<EnrolledCourseItemViewModel>
                {
                    new EnrolledCourseItemViewModel
                    {
                        EnrollmentId = Guid.NewGuid(),
                        CourseId = Guid.NewGuid(),
                        CourseCode = "APDP301",
                        CourseName = "Applied Programming & Design Principles",
                        Credits = 4,
                        InstructorName = "Dr. Michael Vance",
                        Department = "Department of Software Engineering & Architecture",
                        ScheduleTime = "Mon, Wed (09:00 - 11:30)",
                        Room = "Lab 402 - Tech Wing",
                        Status = "In Progress",
                        LetterGrade = "N/A",
                        ProgressPercentage = 50,
                        CanDrop = true
                    }
                },
                AvailableCourses = new List<AvailableCourseItemViewModel>()
            };

            return Task.FromResult(vm);
        }

        public Task<(bool Success, string Message)> EnrollCourseAsync(string userEmail, Guid courseId)
        {
            return Task.FromResult((true, "Successfully enrolled in course (Mock)."));
        }

        public Task<(bool Success, string Message)> DropCourseAsync(string userEmail, Guid enrollmentId)
        {
            return Task.FromResult((true, "Successfully dropped course (Mock)."));
        }

        public Task<StudentGradesViewModel> GetStudentGradesAsync(string userEmail, string? statusFilter = null, string? searchQuery = null)
        {
            var vm = new StudentGradesViewModel
            {
                FullName = "Tran Vu Duc",
                StudentCode = "BH02383",
                Email = "ductvbh02383@fpt.edu.vn",
                MajorProgram = "Software Engineering (B.Sc)",
                AvatarUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80",
                EnrollmentDate = new DateTime(2023, 9, 1, 0, 0, 0, DateTimeKind.Utc),
                AcademicStanding = "Distinction / First Class Honors",
                CumulativeGpa = 3.82,
                MaxGpa = 4.0,
                TotalEarnedCredits = 7,
                TotalAttemptedCredits = 7,
                RequiredCredits = 135,
                GradedCoursesCount = 2,
                InProgressCoursesCount = 0,
                PassRatePercentage = 100,
                AverageTotalScore = 91.0,
                EnrolledCoursesCount = 2,
                StatusFilter = string.IsNullOrWhiteSpace(statusFilter) ? "All" : statusFilter,
                SearchQuery = searchQuery
            };

            return Task.FromResult(vm);
        }

        public Task<(byte[] Content, string FileName)> ExportGradesCsvAsync(string userEmail)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes("CourseCode,CourseName,Credits,TotalScore,LetterGrade\r\n");
            return Task.FromResult((bytes, $"SIMS_Transcript_BH02383_{DateTime.UtcNow:yyyyMMdd}.csv"));
        }

        public Task<StudentScheduleViewModel> GetStudentScheduleAsync(string userEmail)
        {
            var vm = new StudentScheduleViewModel
            {
                FullName = "Tran Vu Duc",
                StudentCode = "BH02383",
                MajorProgram = "Software Engineering (B.Sc)",
                AcademicYear = $"Academic Year {DateTime.UtcNow.Year} - {DateTime.UtcNow.Year + 1}",
                AvatarUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80",
                EnrolledCoursesCount = 0,
                CurrentDayName = DateTime.Now.DayOfWeek.ToString(),
                SessionsByDay = new Dictionary<DayOfWeek, List<ScheduleSessionItemViewModel>>
                {
                    [DayOfWeek.Monday] = new(),
                    [DayOfWeek.Tuesday] = new(),
                    [DayOfWeek.Wednesday] = new(),
                    [DayOfWeek.Thursday] = new(),
                    [DayOfWeek.Friday] = new(),
                    [DayOfWeek.Saturday] = new()
                }
            };

            return Task.FromResult(vm);
        }

        public Task<(byte[] Content, string FileName)> ExportScheduleIcsAsync(string userEmail)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n");
            return Task.FromResult((bytes, "SIMS_Schedule_BH02383.ics"));
        }

        public Task<StudentAttendanceViewModel> GetStudentAttendanceAsync(string userEmail, Guid? courseId = null, string? statusFilter = null, string? searchQuery = null)
        {
            var vm = new StudentAttendanceViewModel
            {
                FullName = "Tran Vu Duc",
                StudentCode = "BH02383",
                MajorProgram = "Software Engineering (B.Sc)",
                AcademicYear = $"Academic Year {DateTime.UtcNow.Year} - {DateTime.UtcNow.Year + 1}",
                AvatarUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80",
                EnrolledCoursesCount = 0,
                AttendanceStanding = "Pending",
                SelectedCourseId = courseId,
                StatusFilter = string.IsNullOrWhiteSpace(statusFilter) ? "All" : statusFilter,
                SearchQuery = searchQuery
            };

            return Task.FromResult(vm);
        }

        public Task<(byte[] Content, string FileName)> ExportAttendanceCsvAsync(string userEmail)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes("CourseCode,SessionNumber,SessionDate,Status\r\n");
            return Task.FromResult((bytes, $"SIMS_Attendance_BH02383_{DateTime.UtcNow:yyyyMMdd}.csv"));
        }

        public Task<StudentAccountSettingsViewModel> GetAccountSettingsAsync(string userEmail, string activeTab = "profile")
        {
            var vm = new StudentAccountSettingsViewModel
            {
                StudentId = Guid.NewGuid(),
                StudentCode = "BH02383",
                FullName = "Tran Vu Duc",
                Email = "ductvbh02383@fpt.edu.vn",
                MajorProgram = "Software Engineering (B.Sc)",
                EnrollmentDate = new DateTime(2023, 9, 1, 0, 0, 0, DateTimeKind.Utc),
                Status = "Active",
                CumulativeGpa = 3.82,
                AvatarUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80",
                EnrolledCoursesCount = 2,
                UnreadNotificationsCount = 0,
                ActiveTab = activeTab,
                ProfileInput = new UpdateProfileInputModel
                {
                    FullName = "Tran Vu Duc",
                    Email = "ductvbh02383@fpt.edu.vn"
                }
            };
            return Task.FromResult(vm);
        }

        public Task<(bool Success, string Message, string? UpdatedEmail, string? UpdatedFullName)> UpdateStudentProfileAsync(string currentUserEmail, UpdateProfileInputModel input)
        {
            return Task.FromResult<(bool, string, string?, string?)>((true, "Profile updated (Mock).", input.Email, input.FullName));
        }

        public Task<(bool Success, string Message)> ChangeStudentPasswordAsync(string userEmail, ChangePasswordInputModel input)
        {
            return Task.FromResult((true, "Password changed (Mock)."));
        }

        public Task<int> MarkAllNotificationsReadAsync(string userEmail)
        {
            return Task.FromResult(0);
        }

        public Task<(byte[] Content, string FileName)> ExportPersonalDataJsonAsync(string userEmail)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes("{\"studentCode\":\"BH02383\"}");
            return Task.FromResult((bytes, $"SIMS_PersonalData_BH02383_{DateTime.UtcNow:yyyyMMdd}.json"));
        }

        public Task<StudentHelpViewModel> GetStudentHelpAsync(string userEmail, string? statusFilter = null, string? searchQuery = null)
        {
            var vm = new StudentHelpViewModel
            {
                FullName = "Tran Vu Duc",
                StudentCode = "BH02383",
                Email = "ductvbh02383@fpt.edu.vn",
                MajorProgram = "Software Engineering (B.Sc)",
                AvatarUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=256&q=80",
                EnrolledCoursesCount = 2,
                StatusFilter = string.IsNullOrWhiteSpace(statusFilter) ? "All" : statusFilter,
                SearchQuery = searchQuery
            };
            return Task.FromResult(vm);
        }

        public Task<(bool Success, string Message)> CreateSupportTicketAsync(string userEmail, CreateSupportTicketInputModel input)
        {
            return Task.FromResult((true, "Support request submitted (Mock)."));
        }

        public Task<(bool Success, string Message)> CloseSupportTicketAsync(string userEmail, Guid ticketId)
        {
            return Task.FromResult((true, "Support request closed (Mock)."));
        }
    }
}

