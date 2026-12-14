using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Entities;
using IMS.Models.ViewModels;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Services
{
    public class ExamService : IExamService
    {
        private readonly IExamDAL _examDAL;
        private readonly IExamSubjectDAL _examSubjectDAL;
        private readonly IMarkDAL _markDAL;
        private readonly IResultDAL _resultDAL;
        private readonly IMasterService _masterService;
        private readonly IExamRollNumberDAL _rollNumberDAL;
        private readonly IExamAttendanceDAL _attendanceDAL;
        private readonly IExamMarksDAL _examMarksDAL;
        private readonly IExamResultsDAL _examResultsDAL;
        private readonly IExamAnalyticsDAL _analyticsDAL;
        private readonly IExamPromotionDAL _promotionDAL;
        private readonly IExamManagementDAL _managementDAL;

        public ExamService(
            IExamDAL examDAL,
            IExamSubjectDAL examSubjectDAL,
            IMarkDAL markDAL,
            IResultDAL resultDAL,
            IMasterService masterService,
            IExamRollNumberDAL rollNumberDAL,
            IExamAttendanceDAL attendanceDAL,
            IExamMarksDAL examMarksDAL,
            IExamResultsDAL examResultsDAL,
            IExamAnalyticsDAL analyticsDAL,
            IExamPromotionDAL promotionDAL,
            IExamManagementDAL managementDAL)
        {
            _examDAL = examDAL;
            _examSubjectDAL = examSubjectDAL;
            _markDAL = markDAL;
            _resultDAL = resultDAL;
            _masterService = masterService;
            _rollNumberDAL = rollNumberDAL;
            _attendanceDAL = attendanceDAL;
            _examMarksDAL = examMarksDAL;
            _examResultsDAL = examResultsDAL;
            _analyticsDAL = analyticsDAL;
            _promotionDAL = promotionDAL;
            _managementDAL = managementDAL;
        }

        public async Task<ExamIndexViewModel> GetExamListAsync(
            Guid tenantId, string searchTerm, Guid? courseId, Guid? batchId,
            string status, int pageNumber, int pageSize)
        {
            pageNumber = pageNumber < 1 ? 1 : pageNumber;
            pageSize = pageSize is < 1 or > 100 ? 10 : pageSize;

            var (items, totalCount) = await _examDAL.GetPagedAsync(
                tenantId, searchTerm, courseId, batchId, status, pageNumber, pageSize);

            var vm = new ExamIndexViewModel
            {
                SearchTerm = searchTerm,
                CourseFilter = courseId,
                BatchFilter = batchId,
                StatusFilter = status,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalCount = totalCount,
                CourseOptions = GetMasterSelectList("Course", courseId?.ToString()),
                BatchOptions = GetMasterSelectList("Batch", batchId?.ToString()),
                StatusOptions = GetExamStatusSelectList(status)
            };

            foreach (var e in items)
            {
                vm.Exams.Add(new ExamListItemViewModel
                {
                    EX_Id = e.EX_Id,
                    EX_Code = e.EX_Code,
                    EX_Name = e.EX_Name,
                    ExamTypeName = e.ExamTypeName ?? "-",
                    CourseName = e.CourseName ?? "-",
                    BatchName = e.BatchName ?? "-",
                    AcademicYearName = e.AcademicYearName ?? "-",
                    EX_StartDate = e.EX_StartDate,
                    EX_EndDate = e.EX_EndDate,
                    EX_Status = e.EX_Status
                });
            }

            return vm;
        }

        public async Task<ExamDetailsViewModel> GetExamDetailsAsync(Guid id, Guid tenantId)
        {
            var e = await _examDAL.GetByIdAsync(id, tenantId);
            if (e == null) return null!;

            var subjects = await _examSubjectDAL.GetConfiguredByExamAsync(id, tenantId);
            if (subjects.Count == 0)
                subjects = await _examSubjectDAL.GetByExamIdAsync(id);

            var teachers = await _examSubjectDAL.GetAssignedTeachersAsync(id);
            var teacherLookup = teachers.GroupBy(t => t.ExamSubjectId)
                .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.StaffName)));

            return new ExamDetailsViewModel
            {
                EX_Id = e.EX_Id,
                EX_Code = e.EX_Code,
                EX_Name = e.EX_Name,
                ExamTypeName = e.ExamTypeName ?? "-",
                CourseName = e.CourseName ?? "-",
                BatchName = e.BatchName ?? "-",
                AcademicYearName = e.AcademicYearName ?? "-",
                EX_StartDate = e.EX_StartDate,
                EX_EndDate = e.EX_EndDate,
                EX_Status = e.EX_Status,
                EX_CreatedAt = e.EX_CreatedAt,
                EX_UpdatedAt = e.EX_UpdatedAt,
                Subjects = subjects.Select(s => new ExamSubjectViewModel
                {
                    ES_Id = s.ES_Id,
                    ES_SubjectId = s.ES_SubjectId,
                    SubjectName = s.SubjectName,
                    SubjectCode = s.SubjectCode,
                    ES_MaxMarks = s.ES_MaxMarks,
                    ES_PassMarks = s.ES_PassMarks,
                    ES_Weightage = s.ES_Weightage
                }).ToList()
            };
        }

        public async Task<ExamFormViewModel> GetExamForEditAsync(Guid id, Guid tenantId)
        {
            var e = await _examDAL.GetByIdAsync(id, tenantId);
            if (e == null) return null!;

            var vm = new ExamFormViewModel
            {
                EX_Id = e.EX_Id,
                EX_AcademicYearId = e.EX_AcademicYearId,
                EX_CourseId = e.EX_CourseId,
                EX_BatchId = e.EX_BatchId,
                EX_ExamTypeId = e.EX_ExamTypeId,
                EX_Name = e.EX_Name,
                EX_Code = e.EX_Code,
                EX_StartDate = e.EX_StartDate,
                EX_EndDate = e.EX_EndDate,
                EX_Status = e.EX_Status
            };

            PopulateDropdowns(vm);
            return vm;
        }

        public async Task<ServiceResult> CreateExamAsync(ExamFormViewModel model, Guid tenantId)
        {
            if (model.EX_EndDate < model.EX_StartDate)
                return ServiceResult.Fail("Exam end date cannot be earlier than the start date.");

            if (!string.IsNullOrWhiteSpace(model.EX_Code) &&
                await _examDAL.IsCodeTakenAsync(tenantId, model.EX_Code, null))
                return ServiceResult.Fail("This exam code is already in use.");

            var entity = MapToEntity(model, tenantId, Guid.NewGuid());
            var id = await _examDAL.CreateAsync(entity);
            return ServiceResult.Ok("Exam created successfully.", id);
        }

        public async Task<ServiceResult> UpdateExamAsync(ExamFormViewModel model, Guid tenantId)
        {
            if (!model.EX_Id.HasValue)
                return ServiceResult.Fail("Exam Id is required for update.");

            if (model.EX_EndDate < model.EX_StartDate)
                return ServiceResult.Fail("Exam end date cannot be earlier than the start date.");

            if (await _examDAL.IsCodeTakenAsync(tenantId, model.EX_Code, model.EX_Id))
                return ServiceResult.Fail("This exam code is already in use.");

            var entity = MapToEntity(model, tenantId, model.EX_Id.Value);
            var success = await _examDAL.UpdateAsync(entity);
            return success
                ? ServiceResult.Ok("Exam updated successfully.", model.EX_Id)
                : ServiceResult.Fail("Exam not found.");
        }

        public async Task<ServiceResult> DeleteExamAsync(Guid id, Guid tenantId)
        {
            var success = await _examDAL.DeleteAsync(id, tenantId);
            return success
                ? ServiceResult.Ok("Exam deleted successfully.")
                : ServiceResult.Fail("Unable to delete exam.");
        }

        public async Task<MarksEntryViewModel> GetMarksEntryAsync(Guid examId, Guid tenantId)
        {
            var exam = await _examDAL.GetByIdAsync(examId, tenantId);
            if (exam == null) return null!;

            var subjects = await _examSubjectDAL.GetConfiguredByExamAsync(examId, tenantId);
            if (subjects.Count == 0)
                subjects = await _examSubjectDAL.GetByExamIdAsync(examId);

            var existingMarks = await _examMarksDAL.GetByExamAsync(examId, tenantId);
            var marksBySubject = existingMarks.GroupBy(m => m.M_ExamSubjectId)
                .ToDictionary(g => g.Key, g => g.ToDictionary(m => m.M_StudentId, m => m));

            // Scope students strictly to this exam's batch via eligibility table (evaluating first if empty)
            var rolls = await _rollNumberDAL.GetByExamAsync(examId, tenantId);
            if (rolls.Count == 0)
            {
                await _rollNumberDAL.EvaluateEligibilityAsync(examId, tenantId);
                rolls = await _rollNumberDAL.GetByExamAsync(examId, tenantId);
            }

            var vm = new MarksEntryViewModel
            {
                ExamId = examId,
                ExamName = exam.EX_Name,
                ExamCode = exam.EX_Code
            };

            foreach (var subject in subjects)
            {
                var subjectEntry = new ExamSubjectEntryViewModel
                {
                    ExamSubjectId = subject.ES_Id,
                    SubjectName = subject.SubjectName ?? "-",
                    MaxMarks = subject.ES_MaxMarks,
                    PassMarks = subject.ES_PassMarks
                };

                marksBySubject.TryGetValue(subject.ES_Id, out var subjectMarks);

                foreach (var student in rolls.Where(r => r.ERN_IsEligible))
                {
                    Mark? existingMark = null;
                    subjectMarks?.TryGetValue(student.ERN_StudentId, out existingMark);

                    subjectEntry.Students.Add(new StudentMarkEntryViewModel
                    {
                        StudentId = student.ERN_StudentId,
                        StudentCode = student.StudentCode ?? string.Empty,
                        StudentName = student.StudentName ?? string.Empty,
                        MarksObtained = existingMark?.M_MarksObtained,
                        Remarks = existingMark?.M_Remarks
                    });
                }

                vm.Subjects.Add(subjectEntry);
            }

            return vm;
        }

        public async Task<ServiceResult> SaveMarksAsync(MarksEntryViewModel model, Guid tenantId)
        {
            var subjects = await _examSubjectDAL.GetConfiguredByExamAsync(model.ExamId, tenantId);
            var maxMap = subjects.ToDictionary(s => s.ES_Id, s => s.ES_MaxMarks);

            foreach (var subject in model.Subjects)
            {
                maxMap.TryGetValue(subject.ExamSubjectId, out var maxMarks);
                if (maxMarks <= 0) maxMarks = subject.MaxMarks;

                var entries = new List<StudentBulkMarkEntryViewModel>();
                foreach (var student in subject.Students)
                {
                    if (!student.MarksObtained.HasValue) continue;
                    var validation = ExaminationCalculator.ValidateMarkEntry(
                        student.MarksObtained, null, null, null, null,
                        maxMarks, null, null, null, null, false, false);
                    if (!validation.IsValid)
                        return ServiceResult.Fail($"{student.StudentName}: {validation.ErrorMessage}");

                    entries.Add(new StudentBulkMarkEntryViewModel
                    {
                        StudentId = student.StudentId,
                        MarksObtained = validation.EffectiveTotal,
                        Remarks = student.Remarks
                    });
                }

                if (entries.Count > 0)
                {
                    var res = await _examMarksDAL.SaveBulkMarksWithMessageAsync(model.ExamId, subject.ExamSubjectId, tenantId, null, null, entries);
                    if (!res.Success)
                        return ServiceResult.Fail(res.Message);
                }
            }

            return ServiceResult.Ok("Marks saved successfully.");
        }

        public void PopulateDropdowns(ExamFormViewModel vm)
        {
            vm.AcademicYearOptions = GetMasterSelectList("AcademicYear", vm.EX_AcademicYearId.ToString());
            vm.CourseOptions = GetMasterSelectList("Course", vm.EX_CourseId.ToString());
            vm.BatchOptions = GetMasterSelectList("Batch", vm.EX_BatchId.ToString());
            vm.ExamTypeOptions = GetMasterSelectList("ExamType", vm.EX_ExamTypeId.ToString());
            vm.StatusOptions = GetExamStatusSelectList(vm.EX_Status);
        }

        private List<SelectListItem> GetMasterSelectList(string entityType, string? selectedValue = null)
        {
            var items = _masterService.GetAll(entityType);
            var list = new List<SelectListItem>();
            if (items == null) return list;
            foreach (var item in items)
            {
                var keyEntry = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_Id"));
                var id = keyEntry.Value?.ToString() ?? "";
                var nameEntry = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_Name"));
                var displayName = nameEntry.Value?.ToString() ?? id;
                list.Add(new SelectListItem { Value = id, Text = displayName, Selected = id == selectedValue });
            }
            return list;
        }

        private static Exam MapToEntity(ExamFormViewModel m, Guid tenantId, Guid id) => new()
        {
            EX_Id = id,
            EX_TenantId = tenantId,
            EX_AcademicYearId = m.EX_AcademicYearId,
            EX_CourseId = m.EX_CourseId,
            EX_BatchId = m.EX_BatchId,
            EX_ExamTypeId = m.EX_ExamTypeId,
            EX_Name = m.EX_Name,
            EX_Code = m.EX_Code,
            EX_StartDate = m.EX_StartDate,
            EX_EndDate = m.EX_EndDate,
            EX_Status = m.EX_Status
        };

        private static List<SelectListItem> GetExamStatusSelectList(string? selected = null)
        {
            var statuses = new[] { "Draft", "Scheduled", "Published", "In Progress", "Completed", "Cancelled" };
            return new List<SelectListItem>(
                Array.ConvertAll(statuses, s => new SelectListItem { Value = s, Text = s, Selected = s == selected }));
        }

        // ── Exam Types Master ──────────────────────────────────────────────────────────
        public Task<List<ExamType>> GetExamTypesAsync(Guid tenantId)
            => _managementDAL.GetExamTypesAsync(tenantId);

        public async Task<ServiceResult> SaveExamTypeAsync(ExamType examType, Guid tenantId)
        {
            if (string.IsNullOrWhiteSpace(examType.ET_Name) || string.IsNullOrWhiteSpace(examType.ET_Code))
                return ServiceResult.Fail("Exam type name and code are required.");

            var res = await _managementDAL.SaveExamTypeAsync(examType, tenantId);
            return res.Success ? ServiceResult.Ok(res.Message, res.Id) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> ToggleExamTypeActiveAsync(Guid id, Guid tenantId)
        {
            var ok = await _managementDAL.ToggleExamTypeActiveAsync(id, tenantId);
            return ok ? ServiceResult.Ok("Exam type status updated.") : ServiceResult.Fail("Failed to toggle exam type.");
        }

        public async Task<ServiceResult> DeleteExamTypeAsync(Guid id, Guid tenantId)
        {
            try
            {
                var ok = await _managementDAL.DeleteExamTypeAsync(id, tenantId);
                return ok ? ServiceResult.Ok("Exam type deleted.") : ServiceResult.Fail("Failed to delete exam type.");
            }
            catch (Exception ex)
            {
                return ServiceResult.Fail("Cannot delete exam type because it is in use by existing exams: " + ex.Message);
            }
        }

        // ── Subjects & Teacher Assignment ──────────────────────────────────────────────
        public async Task<ExamSubjectConfigPageViewModel?> GetExamSubjectConfigAsync(Guid examId, Guid tenantId)
        {
            var exam = await _examDAL.GetByIdAsync(examId, tenantId);
            if (exam == null) return null;

            var configured = await _examSubjectDAL.GetConfiguredByExamAsync(examId, tenantId);
            var available = await _examSubjectDAL.GetAvailableSubjectsAsync(examId, tenantId);
            var assignedTeachers = await _examSubjectDAL.GetAssignedTeachersAsync(examId);
            var staffLookup = await _examSubjectDAL.GetStaffLookupAsync(tenantId);

            var teacherMap = assignedTeachers.GroupBy(t => t.ExamSubjectId)
                .ToDictionary(g => g.Key, g => g.ToList());

            return new ExamSubjectConfigPageViewModel
            {
                ExamId = examId,
                ExamName = exam.EX_Name,
                ExamCode = exam.EX_Code,
                CourseName = exam.CourseName,
                BatchName = exam.BatchName,
                AvailableSubjects = available,
                StaffOptions = staffLookup.Select(s => new SelectListItem
                {
                    Value = s.StaffId.ToString(),
                    Text = $"{s.StaffName} ({s.RoleType})"
                }).ToList(),
                ConfiguredSubjects = configured.Select(c =>
                {
                    teacherMap.TryGetValue(c.ES_Id, out var tList);
                    return new ExamSubjectConfigRowViewModel
                    {
                        ExamSubjectId = c.ES_Id,
                        SubjectId = c.ES_SubjectId,
                        SubjectName = c.SubjectName,
                        SubjectCode = c.SubjectCode,
                        SubjectType = c.SubjectType,
                        SequenceNo = c.ES_SequenceNo,
                        GroupCode = c.ES_GroupCode,
                        IsMandatory = c.ES_IsMandatory,
                        MaxMarks = c.ES_MaxMarks,
                        PassMarks = c.ES_PassMarks,
                        Weightage = c.ES_Weightage,
                        TheoryMax = c.TheoryMax,
                        PracticalMax = c.PracticalMax,
                        InternalMax = c.InternalMax,
                        ProjectMax = c.ProjectMax,
                        AssignedTeacherIds = tList?.Select(x => x.StaffId).ToList() ?? new List<Guid>(),
                        AssignedTeacherNames = tList != null ? string.Join(", ", tList.Select(x => x.StaffName)) : string.Empty
                    };
                }).ToList()
            };
        }

        public async Task<ServiceResult> SaveExamSubjectConfigAsync(Guid examId, Guid tenantId, List<ExamSubjectConfigRowViewModel> subjects)
        {
            foreach (var s in subjects)
            {
                if (s.MaxMarks < 0 || s.PassMarks < 0 || s.PassMarks > s.MaxMarks)
                    return ServiceResult.Fail($"Invalid max/pass marks for {s.SubjectName}.");
            }
            var res = await _examSubjectDAL.SaveSubjectConfigAsync(examId, tenantId, subjects);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> SaveTeacherAssignmentsAsync(Guid examId, Guid tenantId, List<(Guid ExamSubjectId, Guid StaffId)> assignments)
        {
            var res = await _examSubjectDAL.SaveTeacherAssignmentsAsync(examId, tenantId, assignments);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        // ── Routine & Invigilators ─────────────────────────────────────────────────────
        public async Task<ExamRoutineViewModel?> GetExamRoutineAsync(Guid examId, Guid tenantId)
        {
            var exam = await _examDAL.GetByIdAsync(examId, tenantId);
            if (exam == null) return null;

            var schedule = await _examSubjectDAL.GetScheduleByExamIdAsync(examId, tenantId);
            var rooms = await _examSubjectDAL.GetClassroomsLookupAsync(tenantId);
            var staff = await _examSubjectDAL.GetStaffLookupAsync(tenantId);

            return new ExamRoutineViewModel
            {
                ExamId = exam.EX_Id,
                ExamName = exam.EX_Name,
                ExamCode = exam.EX_Code,
                ExamStatus = exam.EX_Status,
                Subjects = schedule,
                ClassroomOptions = rooms.Select(r => new SelectListItem
                {
                    Value = r.ClassroomId.ToString(),
                    Text = $"{r.Name} (Cap: {r.Capacity})"
                }).ToList(),
                StaffOptions = staff.Select(s => new SelectListItem
                {
                    Value = s.StaffId.ToString(),
                    Text = $"{s.StaffName} ({s.RoleType})"
                }).ToList()
            };
        }

        public async Task<ServiceResult> SaveExamRoutineAsync(ExamRoutineViewModel model, Guid tenantId, string? actionBy = null)
        {
            var res = await _examSubjectDAL.SaveScheduleWithResultAsync(model.ExamId, tenantId, actionBy, model.Subjects);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> PublishRoutineAsync(Guid examId, Guid tenantId, string? actionBy = null)
        {
            var res = await _examSubjectDAL.PublishRoutineAsync(examId, tenantId, actionBy);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public Task<List<(Guid ExamSubjectId, Guid StaffId, string StaffName, bool IsHead)>> GetInvigilatorsAsync(Guid examId, Guid tenantId)
            => _examSubjectDAL.GetInvigilatorsByExamAsync(examId, tenantId);

        public async Task<ServiceResult> SaveInvigilatorsAsync(Guid examId, Guid tenantId, List<(Guid ExamSubjectId, Guid StaffId, bool IsHead)> allocations)
        {
            var res = await _examSubjectDAL.SaveInvigilatorsAsync(examId, tenantId, allocations);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        // ── Grade Scales ───────────────────────────────────────────────────────────────
        public Task<List<GradeScaleViewModel>> GetGradeScalesAsync(Guid tenantId, Guid? gradeScaleId = null)
            => _managementDAL.GetGradeScalesWithItemsAsync(tenantId, gradeScaleId);

        public async Task<ServiceResult> SaveGradeScaleAsync(Guid tenantId, GradeScaleViewModel model)
        {
            if (string.IsNullOrWhiteSpace(model.Name) || string.IsNullOrWhiteSpace(model.Code))
                return ServiceResult.Fail("Grade scale name and code are required.");

            var res = await _managementDAL.SaveGradeScaleAsync(tenantId, model);
            return res.Success ? ServiceResult.Ok(res.Message, res.Id) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> SaveGradeScaleItemsAsync(Guid tenantId, Guid gradeScaleId, List<GradeScaleItemViewModel> items)
        {
            foreach (var item in items)
            {
                if (item.MinPercent < 0 || item.MaxPercent > 100 || item.MinPercent > item.MaxPercent)
                    return ServiceResult.Fail($"Invalid range for grade {item.Grade}: percentage must be 0-100 with Min <= Max.");
            }
            var res = await _managementDAL.SaveGradeScaleItemsAsync(tenantId, gradeScaleId, items);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        // ── Eligibility & Roll Numbers ─────────────────────────────────────────────────
        public async Task<ExamEligibilityViewModel?> GetEligibilityAsync(Guid examId, Guid tenantId)
        {
            var exam = await _examDAL.GetByIdAsync(examId, tenantId);
            if (exam == null) return null;

            var rolls = await _rollNumberDAL.GetByExamAsync(examId, tenantId);
            if (rolls.Count == 0)
            {
                await _rollNumberDAL.EvaluateEligibilityAsync(examId, tenantId);
                rolls = await _rollNumberDAL.GetByExamAsync(examId, tenantId);
            }

            return new ExamEligibilityViewModel
            {
                ExamId = exam.EX_Id,
                ExamName = exam.EX_Name,
                Students = rolls.Select(r => new StudentEligibilityRowViewModel
                {
                    StudentId = r.ERN_StudentId,
                    StudentCode = r.StudentCode ?? string.Empty,
                    StudentName = r.StudentName ?? string.Empty,
                    RollNumber = r.ERN_RollNumber,
                    IsEligible = r.ERN_IsEligible,
                    Remarks = r.ERN_EligibilityRemarks
                }).ToList()
            };
        }

        public async Task<ServiceResult> EvaluateEligibilityAsync(Guid examId, Guid tenantId, string? actionBy = null)
        {
            var res = await _rollNumberDAL.EvaluateEligibilityAsync(examId, tenantId, actionBy);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> GenerateRollNumbersAsync(Guid examId, Guid tenantId)
        {
            var res = await _rollNumberDAL.GenerateBatchRollNumbersWithMessageAsync(examId, tenantId);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> UpdateEligibilityAsync(Guid examId, Guid studentId, Guid tenantId, bool isEligible, string? remarks)
        {
            var success = await _rollNumberDAL.UpdateEligibilityAsync(examId, studentId, tenantId, isEligible, remarks ?? string.Empty);
            return success ? ServiceResult.Ok("Eligibility updated successfully.") : ServiceResult.Fail("Failed to update eligibility.");
        }

        public async Task<AdmitCardViewModel?> GetAdmitCardAsync(Guid studentId, Guid tenantId, Guid? examId)
        {
            var card = await _rollNumberDAL.GetAdmitCardAsync(studentId, tenantId, examId);
            if (card != null && card.ExamId != Guid.Empty)
                card.SubjectSchedule = await _examSubjectDAL.GetScheduleByExamIdAsync(card.ExamId, tenantId);
            return card;
        }

        // ── Attendance ─────────────────────────────────────────────────────────────────
        public async Task<ExamAttendanceViewModel?> GetExamAttendanceAsync(Guid examId, Guid examSubjectId, Guid tenantId)
        {
            var exam = await _examDAL.GetByIdAsync(examId, tenantId);
            if (exam == null) return null;

            var subjects = await _examSubjectDAL.GetByExamIdAsync(examId);
            var subject = subjects.FirstOrDefault(s => s.ES_Id == examSubjectId);
            var records = await _attendanceDAL.GetByExamAndSubjectAsync(examId, examSubjectId, tenantId);

            return new ExamAttendanceViewModel
            {
                ExamId = examId,
                ExamSubjectId = examSubjectId,
                ExamName = exam.EX_Name,
                SubjectName = subject?.SubjectName ?? string.Empty,
                Students = records.Select(r => new StudentAttendanceEntryViewModel
                {
                    StudentId = r.EA_StudentId,
                    StudentCode = r.StudentCode ?? string.Empty,
                    StudentName = r.StudentName ?? string.Empty,
                    AttendanceStatus = r.EA_AttendanceStatus,
                    Remarks = r.EA_Remarks
                }).ToList()
            };
        }

        public async Task<ServiceResult> SaveExamAttendanceAsync(Guid examId, Guid examSubjectId, Guid tenantId, Guid markedById, string? markedByName, List<(Guid StudentId, string Status, string? Remarks)> entries)
        {
            var normalized = entries.Select(e => (e.StudentId, e.Status, e.Remarks ?? string.Empty)).ToList();
            var res = await _attendanceDAL.SaveBulkAttendanceWithMessageAsync(examId, examSubjectId, tenantId, markedById, markedByName, normalized);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        // ── Marks Entry & Workflow ─────────────────────────────────────────────────────
        public async Task<BulkMarksEntryViewModel?> GetBulkMarksEntryAsync(Guid examId, Guid examSubjectId, Guid tenantId)
        {
            var exam = await _examDAL.GetByIdAsync(examId, tenantId);
            if (exam == null) return null;

            var vm = await _examMarksDAL.GetBulkMarksEntryAsync(examId, examSubjectId, tenantId);
            if (vm == null) return null;

            vm.ExamName = exam.EX_Name;
            vm.ExamCode = exam.EX_Code;
            vm.CourseName = exam.CourseName;
            vm.BatchName = exam.BatchName;

            var (_, logs) = await _examMarksDAL.GetVerificationStatusAndLogAsync(examId, tenantId);
            vm.AuditTrail = logs.Where(l => l.ExamSubjectId == examSubjectId).ToList();
            return vm;
        }

        public async Task<ServiceResult> SaveBulkMarksAsync(BulkMarksEntryViewModel model, Guid tenantId, Guid? updatedById = null, string? updatedByName = null)
        {
            var paper = await _examMarksDAL.GetBulkMarksEntryAsync(model.ExamId, model.ExamSubjectId, tenantId);
            if (paper == null)
                return ServiceResult.Fail("Examination paper not found.");

            if (!paper.IsEditable)
                return ServiceResult.Fail($"Marks for {paper.SubjectName} are currently '{paper.CurrentStatus}' and cannot be edited until unlocked.");

            foreach (var entry in model.Students)
            {
                var validation = ExaminationCalculator.ValidateMarkEntry(
                    entry.MarksObtained,
                    entry.TheoryMarks,
                    entry.PracticalMarks,
                    entry.InternalMarks,
                    entry.ProjectMarks,
                    paper.MaxMarks,
                    paper.TheoryMaxMarks,
                    paper.PracticalMaxMarks,
                    paper.InternalMaxMarks,
                    paper.ProjectMaxMarks,
                    entry.IsAbsent,
                    entry.IsExempt);

                if (!validation.IsValid)
                    return ServiceResult.Fail($"{entry.StudentName} ({entry.StudentCode}): {validation.ErrorMessage}");

                entry.MarksObtained = validation.EffectiveTotal;
                if (entry.IsAbsent || entry.IsExempt)
                {
                    entry.TheoryMarks = null;
                    entry.PracticalMarks = null;
                    entry.InternalMarks = null;
                    entry.ProjectMarks = null;
                }
            }

            var res = await _examMarksDAL.SaveBulkMarksWithMessageAsync(
                model.ExamId, model.ExamSubjectId, tenantId, updatedById, updatedByName, model.Students);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> UpdateMarksWorkflowAsync(Guid examId, Guid examSubjectId, Guid tenantId, string action, string? remarks, Guid actionById, string actionBy)
        {
            var res = await _examMarksDAL.UpdateVerificationStatusAsync(examId, examSubjectId, tenantId, action, remarks, actionById, actionBy);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public Task<ServiceResult> SubmitMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById)
            => UpdateMarksWorkflowAsync(Guid.Empty, examSubjectId, tenantId, "Submit", null, actionById, actionBy);

        public Task<ServiceResult> VerifyMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById)
            => UpdateMarksWorkflowAsync(Guid.Empty, examSubjectId, tenantId, "Verify", null, actionById, actionBy);

        public Task<ServiceResult> ApproveMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById)
            => UpdateMarksWorkflowAsync(Guid.Empty, examSubjectId, tenantId, "Approve", null, actionById, actionBy);

        public Task<ServiceResult> LockMarksAsync(Guid examSubjectId, Guid tenantId, string actionBy, Guid actionById)
            => UpdateMarksWorkflowAsync(Guid.Empty, examSubjectId, tenantId, "Lock", null, actionById, actionBy);

        public async Task<MarksVerificationViewModel?> GetMarksVerificationAsync(Guid examId, Guid tenantId)
        {
            var exam = await _examDAL.GetByIdAsync(examId, tenantId);
            if (exam == null) return null;

            var (subjects, logs) = await _examMarksDAL.GetVerificationStatusAndLogAsync(examId, tenantId);
            return new MarksVerificationViewModel
            {
                ExamId = examId,
                ExamName = exam.EX_Name,
                Subjects = subjects,
                AuditTrail = logs
            };
        }

        // ── Results & Marksheet ────────────────────────────────────────────────────────
        public async Task<ExamResultViewModel?> GetResultsAsync(
            Guid examId, Guid tenantId, Guid? courseId = null, Guid? batchId = null,
            Guid? subjectId = null, string? resultStatus = null, string? searchTerm = null)
        {
            Exam? exam = examId != Guid.Empty ? await _examDAL.GetByIdAsync(examId, tenantId) : null;
            if (examId != Guid.Empty && exam == null) return null;

            var results = await _examResultsDAL.GetFilteredAsync(
                tenantId,
                examId == Guid.Empty ? null : examId,
                courseId, batchId, subjectId, resultStatus, searchTerm);

            var allExams = await _examDAL.GetPagedAsync(tenantId, string.Empty, courseId, batchId, string.Empty, 1, 100);

            return new ExamResultViewModel
            {
                ExamId = examId,
                ExamName = exam?.EX_Name ?? "All Examinations",
                ExamCode = exam?.EX_Code ?? string.Empty,
                CourseName = exam?.CourseName,
                BatchName = exam?.BatchName,
                ExamStatus = exam?.EX_Status,
                PublishedAt = results.FirstOrDefault(r => r.R_PublishedAt.HasValue)?.R_PublishedAt,
                CourseFilter = courseId,
                BatchFilter = batchId,
                SubjectFilter = subjectId,
                StatusFilter = resultStatus,
                SearchTerm = searchTerm,
                ExamOptions = allExams.Items.Select(x => new SelectListItem
                {
                    Value = x.EX_Id.ToString(),
                    Text = $"{x.EX_Name} ({x.BatchName})",
                    Selected = x.EX_Id == examId
                }).ToList(),
                CourseOptions = GetMasterSelectList("Course", courseId?.ToString()),
                BatchOptions = GetMasterSelectList("Batch", batchId?.ToString()),
                SubjectOptions = GetMasterSelectList("Subject", subjectId?.ToString()),
                Results = results.Select(r => new StudentResultRowViewModel
                {
                    ExamId = r.R_ExamId,
                    StudentId = r.R_StudentId,
                    StudentCode = r.StudentCode ?? string.Empty,
                    StudentName = r.StudentName ?? string.Empty,
                    RollNumber = r.RollNumber,
                    ExamName = r.ExamName,
                    CourseName = r.CourseName,
                    BatchName = r.BatchName,
                    TotalMarks = r.R_TotalMarks,
                    MarksObtained = r.R_MarksObtained,
                    Percentage = r.R_Percentage,
                    Grade = r.R_Grade,
                    GradePoint = r.R_GradePoint,
                    Division = r.R_Division,
                    Rank = r.R_Rank,
                    ResultStatus = r.R_ResultStatus,
                    Remarks = r.R_Remarks,
                    PublishedAt = r.R_PublishedAt
                }).ToList()
            };
        }

        public async Task<ServiceResult> CalculateResultsAsync(Guid examId, Guid tenantId)
        {
            var res = await _examResultsDAL.CalculateResultsWithMessageAsync(examId, tenantId);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> PublishResultsAsync(Guid examId, Guid tenantId, string publishedBy)
        {
            var res = await _examResultsDAL.PublishResultsWithMessageAsync(examId, tenantId, publishedBy);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> UnpublishResultsAsync(Guid examId, Guid tenantId, string actionBy)
        {
            var res = await _examResultsDAL.UnpublishResultsAsync(examId, tenantId, actionBy);
            return res.Success ? ServiceResult.Ok(res.Message) : ServiceResult.Fail(res.Message);
        }

        public async Task<MarksheetViewModel?> GetMarksheetAsync(Guid examId, Guid studentId, Guid tenantId)
            => await _examResultsDAL.GetMarksheetFromSpAsync(examId, studentId, tenantId);

        public async Task<ExamAnalyticsViewModel?> GetAnalyticsAsync(Guid examId, Guid tenantId)
            => await _analyticsDAL.GetAnalyticsAsync(examId, tenantId);

        public async Task<ServiceResult> PublishExamAsync(Guid examId, Guid tenantId, string? actionBy = null)
        {
            var success = await _examDAL.PublishExamAsync(examId, tenantId, actionBy);
            return success ? ServiceResult.Ok("Exam published successfully.") : ServiceResult.Fail("Failed to publish exam.");
        }

        public async Task<ServiceResult> UnpublishExamAsync(Guid examId, Guid tenantId, string? actionBy = null)
        {
            var success = await _examDAL.UnpublishExamAsync(examId, tenantId, actionBy);
            return success ? ServiceResult.Ok("Exam reverted to Draft (unpublished).") : ServiceResult.Fail("Failed to unpublish exam.");
        }

        public async Task<ServiceResult> CancelExamAsync(Guid examId, Guid tenantId, string? actionBy = null)
        {
            var success = await _examDAL.CancelExamAsync(examId, tenantId, actionBy);
            return success ? ServiceResult.Ok("Exam cancelled successfully.") : ServiceResult.Fail("Failed to cancel exam.");
        }

        // ── Student Promotion ──────────────────────────────────────────────────────────
        public async Task<PromotionProcessViewModel?> GetPromotionAsync(Guid examId, Guid tenantId)
        {
            var exam = await _examDAL.GetByIdAsync(examId, tenantId);
            if (exam == null) return null;

            var rows = await _promotionDAL.GetEligibleStudentsAsync(examId, tenantId);
            return new PromotionProcessViewModel
            {
                ExamId = examId,
                ExamName = exam.EX_Name,
                CurrentBatchId = exam.EX_BatchId,
                Students = rows,
                TargetBatchOptions = GetMasterSelectList("Batch")
            };
        }

        public async Task<ServiceResult> SavePromotionDecisionAsync(Guid examId, Guid studentId, Guid tenantId, Guid? targetBatchId, string decision, string? remarks)
        {
            var success = await _promotionDAL.SaveDecisionAsync(examId, studentId, tenantId, targetBatchId, decision, remarks ?? string.Empty);
            return success ? ServiceResult.Ok("Promotion decision saved.") : ServiceResult.Fail("Failed to save promotion decision.");
        }

        public async Task<ServiceResult> ConfirmPromotionAsync(Guid examId, Guid tenantId, Guid confirmedById)
        {
            var success = await _promotionDAL.ConfirmBatchPromotionAsync(examId, tenantId, confirmedById);
            return success ? ServiceResult.Ok("Batch promotion confirmed and students moved to target batch.") : ServiceResult.Fail("Failed to confirm promotion.");
        }

        // ── Teacher Scoping & Summaries & Dashboard ────────────────────────────────────
        public Task<List<TeacherAssignedPaperViewModel>> GetTeacherAssignedPapersAsync(Guid tenantId, Guid teacherId)
            => _managementDAL.GetTeacherAssignedPapersAsync(tenantId, teacherId);

        public Task<bool> HasTeacherPaperAccessAsync(Guid tenantId, Guid teacherId, Guid examSubjectId)
            => _managementDAL.CheckTeacherPaperAccessAsync(tenantId, teacherId, examSubjectId);

        public Task<List<TeacherInvigilationDutyViewModel>> GetTeacherInvigilationDutiesAsync(Guid tenantId, Guid teacherId)
            => _managementDAL.GetTeacherInvigilationDutiesAsync(tenantId, teacherId);

        public async Task<SubjectResultSummaryViewModel?> GetSubjectResultSummaryAsync(Guid tenantId, Guid examSubjectId)
        {
            var summary = await _managementDAL.GetSubjectResultSummaryAsync(tenantId, examSubjectId);
            if (summary == null) return null;

            var bulk = await _examMarksDAL.GetBulkMarksEntryAsync(summary.ExamId, examSubjectId, tenantId);
            if (bulk != null)
                summary.StudentMarks = bulk.Students;

            return summary;
        }

        public Task<ExamDashboardSummaryViewModel> GetDashboardSummaryAsync(Guid tenantId, Guid? teacherId = null)
            => _managementDAL.GetDashboardSummaryAsync(tenantId, teacherId);
    }
}
