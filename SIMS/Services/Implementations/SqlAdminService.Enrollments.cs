using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SIMS.Models.Entities;
using SIMS.Models.ViewModels;
using SIMS.Services.Factories;
using SIMS.Services.Helpers;

namespace SIMS.Services.Implementations
{
    public partial class SqlAdminService
    {
        private const int MaxCourseCapacity = 40;
        private const int MaxStudentTermCredits = 24;

        public async Task<AdminEnrollmentViewModel> GetEnrollmentWorkspaceAsync(
            string? viewMode = null,
            Guid? courseId = null,
            Guid? studentId = null,
            string? program = null,
            string? search = null,
            string? semester = null)
        {
            var normalizedViewMode = string.Equals(viewMode, "by-student", StringComparison.OrdinalIgnoreCase)
                ? "by-student"
                : string.Equals(viewMode, "by-course", StringComparison.OrdinalIgnoreCase)
                    ? "by-course"
                    : "by-semester";

            var trimmedProgram = string.IsNullOrWhiteSpace(program) || string.Equals(program, "All", StringComparison.OrdinalIgnoreCase)
                ? null
                : program.Trim();

            var trimmedSearch = string.IsNullOrWhiteSpace(search)
                ? null
                : search.Trim();

            var trimmedSemester = string.IsNullOrWhiteSpace(semester) || string.Equals(semester, "All", StringComparison.OrdinalIgnoreCase)
                ? null
                : semester.Trim();

            var allCourses = await _context.Courses
                .AsNoTracking()
                .OrderBy(c => c.CourseCode)
                .Select(c => new AdminEnrollmentCourseSummaryViewModel
                {
                    CourseId = c.CourseId,
                    CourseCode = c.CourseCode,
                    CourseName = c.CourseName,
                    Semester = string.IsNullOrWhiteSpace(c.Semester) ? "Semester 1" : c.Semester,
                    Credits = c.Credits,
                    ScheduleTime = string.IsNullOrWhiteSpace(c.ScheduleTime) ? "TBA" : c.ScheduleTime,
                    Room = string.IsNullOrWhiteSpace(c.Room) ? "TBA" : c.Room,
                    FacultyName = c.Faculty != null ? c.Faculty.FacultyName : "Unassigned",
                    EnrolledCount = c.Enrollments.Count,
                    MaxCapacity = MaxCourseCapacity
                })
                .ToListAsync();

            var availableSemesters = Course.DefaultSemesters.ToList();
            foreach (var extraSem in allCourses
                .Select(c => c.Semester)
                .Where(s => !string.IsNullOrWhiteSpace(s) && !availableSemesters.Contains(s, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s))
            {
                availableSemesters.Add(extraSem);
            }

            var semesterOrder = availableSemesters
                .Select((name, idx) => new { name, idx })
                .ToDictionary(x => x.name, x => x.idx, StringComparer.OrdinalIgnoreCase);

            var coursesBySemester = allCourses
                .GroupBy(c => c.Semester, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => semesterOrder.TryGetValue(g.Key, out var idx) ? idx : int.MaxValue)
                .ThenBy(g => g.Key)
                .ToDictionary(
                    g => g.First().Semester,
                    g => g.OrderBy(c => c.CourseCode).ToList(),
                    StringComparer.OrdinalIgnoreCase);

            var courses = string.IsNullOrWhiteSpace(trimmedSemester)
                ? allCourses
                    .OrderBy(c => semesterOrder.TryGetValue(c.Semester, out var idx) ? idx : int.MaxValue)
                    .ThenBy(c => c.CourseCode)
                    .ToList()
                : allCourses
                    .Where(c => string.Equals(c.Semester, trimmedSemester, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.CourseCode)
                    .ToList();

            var totalStudents = await _context.Students.AsNoTracking().CountAsync();
            var totalFaculty = await _context.Faculties.AsNoTracking().CountAsync();
            var totalEnrollments = allCourses.Sum(c => c.EnrolledCount);

            var availablePrograms = await _context.Students
                .AsNoTracking()
                .Where(s => !string.IsNullOrWhiteSpace(s.Program))
                .Select(s => s.Program)
                .Distinct()
                .OrderBy(p => p)
                .ToListAsync();

            var viewModel = new AdminEnrollmentViewModel
            {
                ViewMode = normalizedViewMode,
                TotalStudents = totalStudents,
                TotalFaculty = totalFaculty,
                ActiveCourses = allCourses.Count,
                TotalEnrollments = totalEnrollments,
                Search = trimmedSearch,
                Program = trimmedProgram ?? "All",
                SelectedSemester = trimmedSemester ?? "All",
                AvailablePrograms = availablePrograms,
                AvailableSemesters = availableSemesters,
                Courses = courses,
                CoursesBySemester = coursesBySemester
            };

            if (normalizedViewMode == "by-semester")
            {
                var studentsQuery = _context.Students
                    .AsNoTracking()
                    .Where(s => s.Status == "Active");

                if (!string.IsNullOrWhiteSpace(trimmedProgram))
                {
                    studentsQuery = studentsQuery.Where(s => s.Program == trimmedProgram);
                }

                if (!string.IsNullOrWhiteSpace(trimmedSearch))
                {
                    var q = trimmedSearch.ToLowerInvariant();
                    studentsQuery = studentsQuery.Where(s =>
                        s.StudentCode.ToLower().Contains(q)
                        || s.FullName.ToLower().Contains(q)
                        || s.Email.ToLower().Contains(q)
                        || s.Program.ToLower().Contains(q));
                }

                var studentsRaw = await studentsQuery
                    .OrderBy(s => s.StudentCode)
                    .Select(s => new
                    {
                        s.Id,
                        s.StudentCode,
                        s.FullName,
                        s.Email,
                        s.Program,
                        s.Status,
                        EnrollmentCredits = s.Enrollments
                            .Select(e => new { e.Status, e.Course.Credits })
                            .ToList()
                    })
                    .ToListAsync();

                viewModel.Students = studentsRaw
                    .Select(s => new AdminEnrollmentStudentOptionViewModel
                    {
                        StudentId = s.Id,
                        StudentCode = s.StudentCode,
                        FullName = s.FullName,
                        Email = s.Email,
                        Program = s.Program,
                        Status = s.Status,
                        CurrentCredits = s.EnrollmentCredits
                            .Where(e => !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                            .Sum(e => e.Credits),
                        MaxCredits = MaxStudentTermCredits,
                        AssignedCourseCount = s.EnrollmentCredits.Count
                    })
                    .ToList();

                if (studentId.HasValue && studentId.Value != Guid.Empty)
                {
                    var focusedStudent = await _context.Students
                        .AsNoTracking()
                        .Where(s => s.Id == studentId.Value)
                        .Select(s => new AdminEnrollmentStudentOptionViewModel
                        {
                            StudentId = s.Id,
                            StudentCode = s.StudentCode,
                            FullName = s.FullName,
                            Email = s.Email,
                            Program = s.Program,
                            Status = s.Status,
                            MaxCredits = MaxStudentTermCredits
                        })
                        .FirstOrDefaultAsync();

                    if (focusedStudent != null)
                    {
                        viewModel.StudentId = focusedStudent.StudentId;
                        viewModel.SelectedStudent = await LoadSelectedStudentDetailAsync(
                            focusedStudent,
                            allCourses,
                            trimmedSemester,
                            null);
                    }
                }
            }
            else if (normalizedViewMode == "by-course")
            {
                var selectedCourse = (courseId.HasValue && courseId.Value != Guid.Empty
                    ? courses.FirstOrDefault(c => c.CourseId == courseId.Value)
                    : null) ?? courses.FirstOrDefault();

                viewModel.SelectedCourse = selectedCourse;
                viewModel.CourseId = selectedCourse?.CourseId;

                if (selectedCourse != null)
                {
                    var enrolledRaw = await _context.Enrollments
                        .AsNoTracking()
                        .Where(e => e.CourseId == selectedCourse.CourseId)
                        .OrderBy(e => e.Student.StudentCode)
                        .Select(e => new
                        {
                            e.EnrollmentId,
                            e.StudentId,
                            e.Student.StudentCode,
                            e.Student.FullName,
                            e.Student.Email,
                            e.Student.Program,
                            StudentStatus = e.Student.Status,
                            EnrollmentStatus = e.Status,
                            e.LetterGrade,
                            e.TotalScore,
                            e.FinalScore,
                            e.AttendanceScore,
                            e.MidtermScore,
                            e.AssignmentScore,
                            HasAttendanceRecords = e.AttendanceRecords.Any()
                        })
                        .ToListAsync();

                    viewModel.EnrolledStudents = enrolledRaw
                        .Select(e =>
                        {
                            var (canRemove, reason) = EvaluateRemovalEligibility(
                                e.EnrollmentStatus,
                                e.TotalScore,
                                e.FinalScore,
                                e.AttendanceScore,
                                e.MidtermScore,
                                e.AssignmentScore,
                                e.HasAttendanceRecords);

                            return new AdminEnrolledStudentItemViewModel
                            {
                                EnrollmentId = e.EnrollmentId,
                                StudentId = e.StudentId,
                                StudentCode = e.StudentCode,
                                FullName = e.FullName,
                                Email = e.Email,
                                Program = e.Program,
                                StudentStatus = e.StudentStatus,
                                EnrollmentStatus = string.IsNullOrWhiteSpace(e.EnrollmentStatus) ? "In Progress" : e.EnrollmentStatus,
                                LetterGrade = string.IsNullOrWhiteSpace(e.LetterGrade) ? "N/A" : e.LetterGrade,
                                CanRemove = canRemove,
                                CannotRemoveReason = reason
                            };
                        })
                        .ToList();

                    var eligibleQuery = _context.Students
                        .AsNoTracking()
                        .Where(s => s.Status == "Active"
                            && !s.Enrollments.Any(e => e.CourseId == selectedCourse.CourseId));

                    if (!string.IsNullOrWhiteSpace(trimmedProgram))
                    {
                        eligibleQuery = eligibleQuery.Where(s => s.Program == trimmedProgram);
                    }

                    if (!string.IsNullOrWhiteSpace(trimmedSearch))
                    {
                        var q = trimmedSearch.ToLowerInvariant();
                        eligibleQuery = eligibleQuery.Where(s =>
                            s.StudentCode.ToLower().Contains(q)
                            || s.FullName.ToLower().Contains(q)
                            || s.Email.ToLower().Contains(q)
                            || s.Program.ToLower().Contains(q));
                    }

                    var eligibleRaw = await eligibleQuery
                        .OrderBy(s => s.StudentCode)
                        .Select(s => new
                        {
                            s.Id,
                            s.StudentCode,
                            s.FullName,
                            s.Email,
                            s.Program,
                            ExistingEnrollments = s.Enrollments
                                .Select(e => new
                                {
                                    e.Status,
                                    e.Course.CourseCode,
                                    e.Course.CourseName,
                                    e.Course.Credits,
                                    e.Course.ScheduleTime
                                })
                                .ToList()
                        })
                        .ToListAsync();

                    viewModel.EligibleStudents = eligibleRaw
                        .Select(s =>
                        {
                            var currentCredits = s.ExistingEnrollments
                                .Where(e => !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                                .Sum(e => e.Credits);
                            var conflict = s.ExistingEnrollments.FirstOrDefault(e =>
                                !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase)
                                && ScheduleParser.HasOverlap(e.ScheduleTime, selectedCourse.ScheduleTime));

                            return new AdminEligibleStudentItemViewModel
                            {
                                StudentId = s.Id,
                                StudentCode = s.StudentCode,
                                FullName = s.FullName,
                                Email = s.Email,
                                Program = s.Program,
                                CurrentCredits = currentCredits,
                                MaxCredits = MaxStudentTermCredits,
                                HasScheduleConflict = conflict != null,
                                ConflictingCourseCode = conflict?.CourseCode,
                                ConflictingCourseName = conflict?.CourseName,
                                WouldExceedCreditCap = currentCredits + selectedCourse.Credits > MaxStudentTermCredits,
                                IsCourseFull = selectedCourse.IsFull
                            };
                        })
                        .ToList();
                }
            }
            else
            {
                var studentsRaw = await _context.Students
                    .AsNoTracking()
                    .OrderBy(s => s.StudentCode)
                    .Select(s => new
                    {
                        s.Id,
                        s.StudentCode,
                        s.FullName,
                        s.Email,
                        s.Program,
                        s.Status,
                        EnrollmentCredits = s.Enrollments
                            .Select(e => new { e.Status, e.Course.Credits })
                            .ToList()
                    })
                    .ToListAsync();

                viewModel.Students = studentsRaw
                    .Select(s => new AdminEnrollmentStudentOptionViewModel
                    {
                        StudentId = s.Id,
                        StudentCode = s.StudentCode,
                        FullName = s.FullName,
                        Email = s.Email,
                        Program = s.Program,
                        Status = s.Status,
                        CurrentCredits = s.EnrollmentCredits
                            .Where(e => !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                            .Sum(e => e.Credits),
                        MaxCredits = MaxStudentTermCredits,
                        AssignedCourseCount = s.EnrollmentCredits.Count
                    })
                    .ToList();

                var selectedOption = (studentId.HasValue && studentId.Value != Guid.Empty
                    ? viewModel.Students.FirstOrDefault(s => s.StudentId == studentId.Value)
                    : null)
                    ?? viewModel.Students.FirstOrDefault(s => string.Equals(s.Status, "Active", StringComparison.OrdinalIgnoreCase))
                    ?? viewModel.Students.FirstOrDefault();

                viewModel.StudentId = selectedOption?.StudentId;

                if (selectedOption != null)
                {
                    viewModel.SelectedStudent = await LoadSelectedStudentDetailAsync(
                        selectedOption,
                        allCourses,
                        trimmedSemester,
                        trimmedSearch);
                }
            }

            return viewModel;
        }

        private async Task<AdminSelectedStudentDetailViewModel> LoadSelectedStudentDetailAsync(
            AdminEnrollmentStudentOptionViewModel selectedOption,
            List<AdminEnrollmentCourseSummaryViewModel> allCourses,
            string? trimmedSemester,
            string? trimmedSearch)
        {
            var studentEnrollmentsRaw = await _context.Enrollments
                .AsNoTracking()
                .Where(e => e.StudentId == selectedOption.StudentId)
                .OrderBy(e => e.Course.CourseCode)
                .Select(e => new
                {
                    e.EnrollmentId,
                    e.CourseId,
                    e.Course.CourseCode,
                    e.Course.CourseName,
                    Semester = string.IsNullOrWhiteSpace(e.Course.Semester) ? "Semester 1" : e.Course.Semester,
                    e.Course.Credits,
                    e.Course.ScheduleTime,
                    e.Course.Room,
                    FacultyName = e.Course.Faculty != null ? e.Course.Faculty.FacultyName : "Unassigned",
                    e.Status,
                    e.LetterGrade,
                    e.TotalScore,
                    e.FinalScore,
                    e.AttendanceScore,
                    e.MidtermScore,
                    e.AssignmentScore,
                    HasAttendanceRecords = e.AttendanceRecords.Any()
                })
                .ToListAsync();

            var assignedCourses = studentEnrollmentsRaw
                .Select(e =>
                {
                    var (canRemove, reason) = EvaluateRemovalEligibility(
                        e.Status,
                        e.TotalScore,
                        e.FinalScore,
                        e.AttendanceScore,
                        e.MidtermScore,
                        e.AssignmentScore,
                        e.HasAttendanceRecords);

                    return new AdminStudentAssignedCourseItemViewModel
                    {
                        EnrollmentId = e.EnrollmentId,
                        CourseId = e.CourseId,
                        CourseCode = e.CourseCode,
                        CourseName = e.CourseName,
                        Semester = e.Semester,
                        Credits = e.Credits,
                        ScheduleTime = string.IsNullOrWhiteSpace(e.ScheduleTime) ? "TBA" : e.ScheduleTime,
                        Room = string.IsNullOrWhiteSpace(e.Room) ? "TBA" : e.Room,
                        FacultyName = e.FacultyName,
                        Status = string.IsNullOrWhiteSpace(e.Status) ? "In Progress" : e.Status,
                        LetterGrade = string.IsNullOrWhiteSpace(e.LetterGrade) ? "N/A" : e.LetterGrade,
                        CanRemove = canRemove,
                        CannotRemoveReason = reason
                    };
                })
                .ToList();

            var assignedCourseIds = assignedCourses.Select(a => a.CourseId).ToHashSet();
            var currentCredits = assignedCourses
                .Where(a => !string.Equals(a.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                .Sum(a => a.Credits);
            var isStudentInactive = !string.Equals(selectedOption.Status, "Active", StringComparison.OrdinalIgnoreCase);

            var activeScheduleCourses = studentEnrollmentsRaw
                .Where(e => !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var availableCoursesQuery = allCourses
                .Where(c => !assignedCourseIds.Contains(c.CourseId));

            if (!string.IsNullOrWhiteSpace(trimmedSemester))
            {
                availableCoursesQuery = availableCoursesQuery.Where(c =>
                    string.Equals(c.Semester, trimmedSemester, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(trimmedSearch))
            {
                availableCoursesQuery = availableCoursesQuery.Where(c =>
                    c.CourseCode.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || c.CourseName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || c.Semester.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || c.FacultyName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase)
                    || c.Room.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase));
            }

            var availableCourses = availableCoursesQuery
                .Select(c =>
                {
                    var conflict = activeScheduleCourses.FirstOrDefault(e =>
                        ScheduleParser.HasOverlap(e.ScheduleTime, c.ScheduleTime));

                    return new AdminStudentAvailableCourseItemViewModel
                    {
                        CourseId = c.CourseId,
                        CourseCode = c.CourseCode,
                        CourseName = c.CourseName,
                        Semester = c.Semester,
                        Credits = c.Credits,
                        ScheduleTime = c.ScheduleTime,
                        Room = c.Room,
                        FacultyName = c.FacultyName,
                        EnrolledCount = c.EnrolledCount,
                        MaxCapacity = MaxCourseCapacity,
                        HasScheduleConflict = conflict != null,
                        ConflictingCourseCode = conflict?.CourseCode,
                        ConflictingCourseName = conflict?.CourseName,
                        WouldExceedCreditCap = currentCredits + c.Credits > MaxStudentTermCredits,
                        IsStudentInactive = isStudentInactive
                    };
                })
                .ToList();

            return new AdminSelectedStudentDetailViewModel
            {
                StudentId = selectedOption.StudentId,
                StudentCode = selectedOption.StudentCode,
                FullName = selectedOption.FullName,
                Email = selectedOption.Email,
                Program = selectedOption.Program,
                Status = selectedOption.Status,
                CurrentCredits = currentCredits,
                MaxCredits = MaxStudentTermCredits,
                AssignedCourses = assignedCourses,
                AvailableCourses = availableCourses
            };
        }

        public async Task<AdminEnrollmentOperationResult> AssignStudentsToCourseAsync(
            Guid courseId,
            List<Guid> studentIds,
            string performedBy)
        {
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "Authenticated administrator identity is required to perform course assignments."
                };
            }

            var actor = performedBy.Trim();

            if (courseId == Guid.Empty)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "Please select a valid course."
                };
            }

            var distinctStudentIds = (studentIds ?? new List<Guid>())
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            if (distinctStudentIds.Count == 0)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "Please select at least one student to assign."
                };
            }

            await using var transaction = _context.Database.IsRelational()
                ? await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
                : null;

            var course = await _context.Courses
                .AsNoTracking()
                .Where(c => c.CourseId == courseId)
                .Select(c => new
                {
                    c.CourseId,
                    c.CourseCode,
                    c.CourseName,
                    c.Credits,
                    c.ScheduleTime
                })
                .FirstOrDefaultAsync();

            if (course == null)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "The selected course could not be found."
                };
            }

            var currentCount = await _context.Enrollments
                .AsNoTracking()
                .CountAsync(e => e.CourseId == courseId);

            var studentsData = await _context.Students
                .AsNoTracking()
                .Where(s => distinctStudentIds.Contains(s.Id))
                .Select(s => new
                {
                    s.Id,
                    s.StudentCode,
                    s.FullName,
                    s.Status,
                    ExistingEnrollments = s.Enrollments
                        .Select(e => new
                        {
                            e.CourseId,
                            e.Status,
                            e.Course.CourseCode,
                            e.Course.CourseName,
                            e.Course.Credits,
                            e.Course.ScheduleTime
                        })
                        .ToList()
                })
                .ToDictionaryAsync(s => s.Id);

            var skipped = new List<SkippedAssignmentItem>();
            var validStudents = new List<(Guid StudentId, string StudentCode, string FullName)>();

            foreach (var sid in distinctStudentIds)
            {
                if (!studentsData.TryGetValue(sid, out var student))
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = sid.ToString(),
                        Reason = "Student record not found."
                    });
                    continue;
                }

                var label = $"{student.FullName} ({student.StudentCode})";

                // 1. Student Status Validation
                if (!string.Equals(student.Status, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = label,
                        Reason = $"Student status is '{student.Status}'. Only Active students can be assigned courses."
                    });
                    continue;
                }

                // 2. Duplicate Enrollment Prevention
                if (student.ExistingEnrollments.Any(e => e.CourseId == course.CourseId))
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = label,
                        Reason = $"Already enrolled in {course.CourseCode}."
                    });
                    continue;
                }

                // 4. Maximum Credit Limit (24 active-term credits, excluding completed Submitted courses)
                var currentCredits = student.ExistingEnrollments
                    .Where(e => !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                    .Sum(e => e.Credits);
                if (currentCredits + course.Credits > MaxStudentTermCredits)
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = label,
                        Reason = $"Exceeds {MaxStudentTermCredits}-credit limit ({currentCredits} + {course.Credits} = {currentCredits + course.Credits} cr)."
                    });
                    continue;
                }

                // 5. Schedule Conflict Validation (excluding Submitted courses)
                var conflict = student.ExistingEnrollments.FirstOrDefault(e =>
                    !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase)
                    && ScheduleParser.HasOverlap(e.ScheduleTime, course.ScheduleTime));

                if (conflict != null)
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = label,
                        Reason = $"Schedule conflict with {conflict.CourseCode} ({conflict.CourseName})."
                    });
                    continue;
                }

                validStudents.Add((student.Id, student.StudentCode, student.FullName));
            }

            if (validStudents.Count == 0)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = skipped.Count == 1
                        ? $"Could not assign {skipped[0].TargetLabel} to {course.CourseCode}: {skipped[0].Reason}"
                        : $"No students were assigned to {course.CourseCode}. All {skipped.Count} selected student(s) were skipped due to validation rules."
                };
            }

            // 3. Course Capacity Validation (bulk: currentCount + validStudentsToAdd <= 40)
            if (currentCount + validStudents.Count > MaxCourseCapacity)
            {
                var remainingSeats = Math.Max(0, MaxCourseCapacity - currentCount);
                foreach (var vs in validStudents)
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = $"{vs.FullName} ({vs.StudentCode})",
                        Reason = $"Course capacity limit ({MaxCourseCapacity}) exceeded ({remainingSeats} seat(s) remaining)."
                    });
                }

                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = $"Course capacity exceeded for {course.CourseCode}: {currentCount}/{MaxCourseCapacity} enrolled ({remainingSeats} seat(s) remaining), cannot assign {validStudents.Count} student(s)."
                };
            }

            foreach (var vs in validStudents)
            {
                _context.Enrollments.Add(new Enrollment
                {
                    EnrollmentId = Guid.NewGuid(),
                    StudentId = vs.StudentId,
                    CourseId = course.CourseId,
                    Status = "In Progress",
                    LetterGrade = "N/A"
                });

                _context.Notifications.Add(NotificationFactory.CourseAssignedByAdmin(
                    vs.StudentId,
                    course.CourseCode,
                    course.CourseName,
                    course.Credits,
                    actor));

                _context.AuditLogs.Add(AuditLogFactory.CreateInfo(
                    "Course Assigned to Student",
                    actor,
                    "Admin",
                    $"Course: {course.CourseCode} -> Student: {vs.StudentCode}",
                    targetUserId: vs.StudentId));
            }

            try
            {
                await _context.SaveChangesAsync();
                if (transaction != null)
                {
                    await transaction.CommitAsync();
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = $"Could not complete bulk assignment for {course.CourseCode} because another update modified this course simultaneously. Please refresh and try again."
                };
            }
            catch (DbUpdateException)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = $"Could not complete bulk assignment for {course.CourseCode} due to a concurrent enrollment conflict. Please refresh and try again."
                };
            }

            var message = skipped.Count == 0
                ? $"Successfully assigned {validStudents.Count} student(s) to {course.CourseCode} — {course.CourseName}."
                : $"Assigned {validStudents.Count} student(s) to {course.CourseCode}, while skipping {skipped.Count} student(s) due to validation rules.";

            return new AdminEnrollmentOperationResult
            {
                Success = true,
                AssignedCount = validStudents.Count,
                SkippedItems = skipped,
                Message = message
            };
        }

        public async Task<AdminEnrollmentOperationResult> AssignCoursesToStudentAsync(
            Guid studentId,
            List<Guid> courseIds,
            string performedBy)
        {
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "Authenticated administrator identity is required to perform course assignments."
                };
            }

            var actor = performedBy.Trim();

            if (studentId == Guid.Empty)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "Please select a valid student."
                };
            }

            var distinctCourseIds = (courseIds ?? new List<Guid>())
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            if (distinctCourseIds.Count == 0)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "Please select at least one course to assign."
                };
            }

            await using var transaction = _context.Database.IsRelational()
                ? await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
                : null;

            var student = await _context.Students
                .AsNoTracking()
                .Where(s => s.Id == studentId)
                .Select(s => new
                {
                    s.Id,
                    s.StudentCode,
                    s.FullName,
                    s.Status,
                    ExistingEnrollments = s.Enrollments
                        .Select(e => new
                        {
                            e.CourseId,
                            e.Status,
                            e.Course.CourseCode,
                            e.Course.CourseName,
                            e.Course.Credits,
                            e.Course.ScheduleTime
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();

            if (student == null)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "The selected student could not be found."
                };
            }

            // 1. Student Status Validation
            if (!string.Equals(student.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = $"Cannot assign courses to {student.FullName} ({student.StudentCode}): student status is '{student.Status}'. Only Active students can be assigned courses."
                };
            }

            var coursesData = await _context.Courses
                .AsNoTracking()
                .Where(c => distinctCourseIds.Contains(c.CourseId))
                .Select(c => new
                {
                    c.CourseId,
                    c.CourseCode,
                    c.CourseName,
                    c.Credits,
                    c.ScheduleTime,
                    EnrolledCount = c.Enrollments.Count
                })
                .ToDictionaryAsync(c => c.CourseId);

            var skipped = new List<SkippedAssignmentItem>();
            var acceptedCourses = new List<(Guid CourseId, string CourseCode, string CourseName, int Credits)>();

            var enrolledCourseIds = student.ExistingEnrollments.Select(e => e.CourseId).ToHashSet();
            var runningCredits = student.ExistingEnrollments
                .Where(e => !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                .Sum(e => e.Credits);
            var activeSchedules = student.ExistingEnrollments
                .Where(e => !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                .Select(e => (e.CourseCode, e.CourseName, e.ScheduleTime))
                .ToList();

            foreach (var cid in distinctCourseIds)
            {
                if (!coursesData.TryGetValue(cid, out var course))
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = cid.ToString(),
                        Reason = "Course not found."
                    });
                    continue;
                }

                var label = $"{course.CourseCode} — {course.CourseName}";

                // 2. Duplicate Enrollment Prevention
                if (enrolledCourseIds.Contains(course.CourseId))
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = label,
                        Reason = "Student is already enrolled in this course."
                    });
                    continue;
                }

                // 3. Course Capacity Validation (40)
                if (course.EnrolledCount >= MaxCourseCapacity)
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = label,
                        Reason = $"Course has reached maximum capacity ({MaxCourseCapacity}/{MaxCourseCapacity})."
                    });
                    continue;
                }

                // 4. Maximum Credit Limit (24)
                if (runningCredits + course.Credits > MaxStudentTermCredits)
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = label,
                        Reason = $"Would exceed the {MaxStudentTermCredits}-credit limit ({runningCredits} + {course.Credits} = {runningCredits + course.Credits} cr)."
                    });
                    continue;
                }

                // 5. Schedule Conflict Validation (existing non-Submitted + already accepted in batch)
                var conflict = activeSchedules.FirstOrDefault(s =>
                    ScheduleParser.HasOverlap(s.ScheduleTime, course.ScheduleTime));

                if (!string.IsNullOrEmpty(conflict.CourseCode))
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = label,
                        Reason = $"Schedule conflict with {conflict.CourseCode} ({conflict.CourseName})."
                    });
                    continue;
                }

                enrolledCourseIds.Add(course.CourseId);
                runningCredits += course.Credits;
                activeSchedules.Add((course.CourseCode, course.CourseName, course.ScheduleTime));
                acceptedCourses.Add((course.CourseId, course.CourseCode, course.CourseName, course.Credits));
            }

            if (acceptedCourses.Count == 0)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = skipped.Count == 1
                        ? $"Could not assign {skipped[0].TargetLabel} to {student.StudentCode}: {skipped[0].Reason}"
                        : $"No courses were assigned to {student.FullName} ({student.StudentCode}). All {skipped.Count} selected course(s) were skipped due to validation rules."
                };
            }

            foreach (var c in acceptedCourses)
            {
                _context.Enrollments.Add(new Enrollment
                {
                    EnrollmentId = Guid.NewGuid(),
                    StudentId = student.Id,
                    CourseId = c.CourseId,
                    Status = "In Progress",
                    LetterGrade = "N/A"
                });

                _context.Notifications.Add(NotificationFactory.CourseAssignedByAdmin(
                    student.Id,
                    c.CourseCode,
                    c.CourseName,
                    c.Credits,
                    actor));

                _context.AuditLogs.Add(AuditLogFactory.CreateInfo(
                    "Course Assigned to Student",
                    actor,
                    "Admin",
                    $"Course: {c.CourseCode} -> Student: {student.StudentCode}",
                    targetUserId: student.Id));
            }

            try
            {
                await _context.SaveChangesAsync();
                if (transaction != null)
                {
                    await transaction.CommitAsync();
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = $"Could not complete course assignment for {student.StudentCode} because another update modified these records simultaneously. Please refresh and try again."
                };
            }
            catch (DbUpdateException)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = $"Could not complete course assignment for {student.StudentCode} due to a concurrent update. Please refresh and try again."
                };
            }

            var message = skipped.Count == 0
                ? $"Successfully assigned {acceptedCourses.Count} course(s) to {student.FullName} ({student.StudentCode})."
                : $"Assigned {acceptedCourses.Count} course(s) to {student.FullName} ({student.StudentCode}), while skipping {skipped.Count} course(s) due to validation rules.";

            return new AdminEnrollmentOperationResult
            {
                Success = true,
                AssignedCount = acceptedCourses.Count,
                SkippedItems = skipped,
                Message = message
            };
        }

        public async Task<AdminEnrollmentOperationResult> AssignCoursesToStudentsAsync(
            AssignCoursesToStudentsInputModel input,
            string performedBy)
        {
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "Authenticated administrator identity is required to perform course assignments."
                };
            }

            var actor = performedBy.Trim();

            var distinctStudentIds = (input?.StudentIds ?? new List<Guid>())
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            var distinctCourseIds = (input?.CourseIds ?? new List<Guid>())
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            if (distinctStudentIds.Count == 0)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "Please select at least one student to assign."
                };
            }

            if (distinctCourseIds.Count == 0)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    Message = "Please select at least one course or semester bundle to assign."
                };
            }

            await using var transaction = _context.Database.IsRelational()
                ? await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
                : null;

            var studentsData = await _context.Students
                .AsNoTracking()
                .Where(s => distinctStudentIds.Contains(s.Id))
                .Select(s => new
                {
                    s.Id,
                    s.StudentCode,
                    s.FullName,
                    s.Status,
                    ExistingEnrollments = s.Enrollments
                        .Select(e => new
                        {
                            e.CourseId,
                            e.Status,
                            e.Course.CourseCode,
                            e.Course.CourseName,
                            e.Course.Credits,
                            e.Course.ScheduleTime
                        })
                        .ToList()
                })
                .ToDictionaryAsync(s => s.Id);

            var coursesData = await _context.Courses
                .AsNoTracking()
                .Where(c => distinctCourseIds.Contains(c.CourseId))
                .Select(c => new
                {
                    c.CourseId,
                    c.CourseCode,
                    c.CourseName,
                    c.Semester,
                    c.Credits,
                    c.ScheduleTime,
                    EnrolledCount = c.Enrollments.Count
                })
                .ToDictionaryAsync(c => c.CourseId);

            var runningCourseSeats = coursesData.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.EnrolledCount);
            var skipped = new List<SkippedAssignmentItem>();
            var semesterLabel = string.IsNullOrWhiteSpace(input?.SemesterPackage)
                ? null
                : input.SemesterPackage.Trim();

            int totalAssigned = 0;
            int studentsUpdated = 0;

            foreach (var sid in distinctStudentIds)
            {
                if (!studentsData.TryGetValue(sid, out var student))
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = sid.ToString(),
                        Reason = "Student record not found."
                    });
                    continue;
                }

                var studentLabel = $"{student.FullName} ({student.StudentCode})";

                // 1. Active Status Validation
                if (!string.Equals(student.Status, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    skipped.Add(new SkippedAssignmentItem
                    {
                        TargetLabel = studentLabel,
                        Reason = $"Student status is '{student.Status}'. Only Active students can be assigned courses."
                    });
                    continue;
                }

                var enrolledCourseIds = student.ExistingEnrollments.Select(e => e.CourseId).ToHashSet();
                var runningCredits = student.ExistingEnrollments
                    .Where(e => !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                    .Sum(e => e.Credits);
                var activeSchedules = student.ExistingEnrollments
                    .Where(e => !string.Equals(e.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                    .Select(e => (e.CourseCode, e.CourseName, e.ScheduleTime))
                    .ToList();

                var assignedCourseCodesForStudent = new List<string>();

                foreach (var cid in distinctCourseIds)
                {
                    if (!coursesData.TryGetValue(cid, out var course))
                    {
                        skipped.Add(new SkippedAssignmentItem
                        {
                            TargetLabel = $"{student.StudentCode} / {cid}",
                            Reason = "Course not found."
                        });
                        continue;
                    }

                    var pairLabel = $"{student.StudentCode} -> {course.CourseCode}";

                    // 2. Duplicate Enrollment Prevention
                    if (enrolledCourseIds.Contains(course.CourseId))
                    {
                        skipped.Add(new SkippedAssignmentItem
                        {
                            TargetLabel = pairLabel,
                            Reason = $"Already enrolled in {course.CourseCode}."
                        });
                        continue;
                    }

                    // 3. Course Capacity Validation (40 seats, accounting for batch additions)
                    if (runningCourseSeats[course.CourseId] >= MaxCourseCapacity)
                    {
                        skipped.Add(new SkippedAssignmentItem
                        {
                            TargetLabel = pairLabel,
                            Reason = $"Course {course.CourseCode} has reached maximum capacity ({MaxCourseCapacity}/{MaxCourseCapacity})."
                        });
                        continue;
                    }

                    // 4. Maximum Credit Limit (24 active-term credits)
                    if (runningCredits + course.Credits > MaxStudentTermCredits)
                    {
                        skipped.Add(new SkippedAssignmentItem
                        {
                            TargetLabel = pairLabel,
                            Reason = $"Would exceed the {MaxStudentTermCredits}-credit limit ({runningCredits} + {course.Credits} = {runningCredits + course.Credits} cr)."
                        });
                        continue;
                    }

                    // 5. Schedule Conflict Validation (existing non-Submitted + already accepted in batch)
                    var conflict = activeSchedules.FirstOrDefault(s =>
                        ScheduleParser.HasOverlap(s.ScheduleTime, course.ScheduleTime));

                    if (!string.IsNullOrEmpty(conflict.CourseCode))
                    {
                        skipped.Add(new SkippedAssignmentItem
                        {
                            TargetLabel = pairLabel,
                            Reason = $"Schedule conflict with {conflict.CourseCode} ({conflict.CourseName})."
                        });
                        continue;
                    }

                    // Valid assignment
                    runningCourseSeats[course.CourseId]++;
                    enrolledCourseIds.Add(course.CourseId);
                    runningCredits += course.Credits;
                    activeSchedules.Add((course.CourseCode, course.CourseName, course.ScheduleTime));
                    assignedCourseCodesForStudent.Add(course.CourseCode);
                    totalAssigned++;

                    _context.Enrollments.Add(new Enrollment
                    {
                        EnrollmentId = Guid.NewGuid(),
                        StudentId = student.Id,
                        CourseId = course.CourseId,
                        Status = "In Progress",
                        LetterGrade = "N/A"
                    });

                    _context.Notifications.Add(NotificationFactory.CourseAssignedByAdmin(
                        student.Id,
                        course.CourseCode,
                        course.CourseName,
                        course.Credits,
                        actor));
                }

                if (assignedCourseCodesForStudent.Count > 0)
                {
                    studentsUpdated++;
                    var targetDesc = !string.IsNullOrWhiteSpace(semesterLabel)
                        ? $"{semesterLabel} Package ({string.Join(", ", assignedCourseCodesForStudent)}) -> Student: {student.StudentCode}"
                        : $"Courses ({string.Join(", ", assignedCourseCodesForStudent)}) -> Student: {student.StudentCode}";

                    _context.AuditLogs.Add(AuditLogFactory.CreateInfo(
                        "Admin Course Assignment",
                        actor,
                        "Admin",
                        targetDesc,
                        targetUserId: student.Id));
                }
            }

            if (totalAssigned == 0)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = skipped.Count == 1
                        ? $"Could not assign {skipped[0].TargetLabel}: {skipped[0].Reason}"
                        : $"No courses were assigned. All {skipped.Count} item(s) were skipped due to validation rules."
                };
            }

            try
            {
                await _context.SaveChangesAsync();
                if (transaction != null)
                {
                    await transaction.CommitAsync();
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = "Could not complete batch assignment because another update modified these records simultaneously. Please refresh and try again."
                };
            }
            catch (DbUpdateException)
            {
                return new AdminEnrollmentOperationResult
                {
                    Success = false,
                    AssignedCount = 0,
                    SkippedItems = skipped,
                    Message = "Could not complete batch assignment due to a concurrent enrollment conflict. Please refresh and try again."
                };
            }

            var packagePrefix = !string.IsNullOrWhiteSpace(semesterLabel) ? $" ({semesterLabel})" : string.Empty;
            var message = skipped.Count == 0
                ? $"Successfully assigned {totalAssigned} course enrollment(s){packagePrefix} to {studentsUpdated} student(s)."
                : $"Assigned {totalAssigned} course enrollment(s){packagePrefix} to {studentsUpdated} student(s), while skipping {skipped.Count} item(s).";

            return new AdminEnrollmentOperationResult
            {
                Success = true,
                AssignedCount = totalAssigned,
                SkippedItems = skipped,
                Message = message
            };
        }

        public async Task<(bool Success, string Message)> UnassignEnrollmentAsync(
            Guid enrollmentId,
            string performedBy)
        {
            if (string.IsNullOrWhiteSpace(performedBy))
            {
                return (false, "Authenticated administrator identity is required to remove course assignments.");
            }

            var actor = performedBy.Trim();

            if (enrollmentId == Guid.Empty)
            {
                return (false, "Invalid enrollment selection.");
            }

            await using var transaction = _context.Database.IsRelational()
                ? await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
                : null;

            var enrollment = await _context.Enrollments
                .Include(e => e.Course)
                .Include(e => e.Student)
                .FirstOrDefaultAsync(e => e.EnrollmentId == enrollmentId);

            if (enrollment == null)
            {
                return (false, "Enrollment record was not found.");
            }

            var hasAttendanceRecords = await _context.AttendanceRecords
                .AsNoTracking()
                .AnyAsync(a => a.EnrollmentId == enrollmentId);

            var courseCode = enrollment.Course?.CourseCode ?? "Course";
            var courseName = enrollment.Course?.CourseName ?? string.Empty;
            var studentCode = enrollment.Student?.StudentCode ?? "Student";
            var studentName = enrollment.Student?.FullName ?? studentCode;

            var (canRemove, reason) = EvaluateRemovalEligibility(
                enrollment.Status,
                enrollment.TotalScore,
                enrollment.FinalScore,
                enrollment.AttendanceScore,
                enrollment.MidtermScore,
                enrollment.AssignmentScore,
                hasAttendanceRecords);

            if (!canRemove)
            {
                return (false, $"Cannot remove {studentName} ({studentCode}) from {courseCode}: {reason} Academic records are protected to maintain data integrity.");
            }

            _context.Enrollments.Remove(enrollment);

            _context.Notifications.Add(NotificationFactory.CourseUnassignedByAdmin(
                enrollment.StudentId,
                courseCode,
                courseName,
                actor));

            _context.AuditLogs.Add(AuditLogFactory.CreateWarning(
                "Course Unassigned from Student",
                actor,
                "Admin",
                $"Course: {courseCode} <- Student: {studentCode}",
                targetUserId: enrollment.StudentId));

            try
            {
                await _context.SaveChangesAsync();
                if (transaction != null)
                {
                    await transaction.CommitAsync();
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                return (false, $"Could not remove {studentName} ({studentCode}) from {courseCode} because the enrollment was modified concurrently. Please refresh and try again.");
            }
            catch (DbUpdateException)
            {
                return (false, $"Could not remove {studentName} ({studentCode}) from {courseCode} because related academic records were created concurrently. Please refresh and try again.");
            }

            return (true, $"Removed {studentName} ({studentCode}) from {courseCode} — {courseName}.");
        }

        private static (bool CanRemove, string? Reason) EvaluateRemovalEligibility(
            string? status,
            double? totalScore,
            double? finalScore,
            double? attendanceScore,
            double? midtermScore,
            double? assignmentScore,
            bool hasAttendanceRecords)
        {
            if (string.Equals(status, "Submitted", StringComparison.OrdinalIgnoreCase)
                || totalScore.HasValue
                || finalScore.HasValue)
            {
                return (false, "Final grades have already been submitted or recorded.");
            }

            if (attendanceScore.HasValue || midtermScore.HasValue || assignmentScore.HasValue)
            {
                return (false, "Component assessment scores (Attendance, Midterm, or Assignment) have already been recorded.");
            }

            if (hasAttendanceRecords)
            {
                return (false, "Attendance session records already exist for this enrollment.");
            }

            return (true, null);
        }
    }
}
