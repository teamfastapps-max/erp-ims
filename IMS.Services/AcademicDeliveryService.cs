using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Academic;
using IMS.Services.Common;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Services
{
    public class AcademicDeliveryService : IAcademicDeliveryService
    {
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".doc", ".docx", ".ppt", ".pptx", ".xls", ".xlsx", ".txt", ".png", ".jpg", ".jpeg", ".zip"
        };
        private const long MaxUploadBytes = 10 * 1024 * 1024; // 10 MB

        private readonly IAcademicDeliveryDAL _dal;
        private readonly IDropdownService _dropdownService;
        private readonly IMasterService _masterService;

        public AcademicDeliveryService(
            IAcademicDeliveryDAL dal,
            IDropdownService dropdownService,
            IMasterService masterService)
        {
            _dal = dal;
            _dropdownService = dropdownService;
            _masterService = masterService;
        }

        public Task<bool> HasTeacherScopeAsync(Guid tenantId, Guid userOrTeacherId, Guid batchId, Guid? subjectId = null) =>
            _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, batchId, subjectId);

        public Task<bool> HasTeacherCourseScopeAsync(Guid tenantId, Guid userOrTeacherId, Guid courseId, Guid? subjectId = null) =>
            _dal.HasTeacherCourseScopeAsync(tenantId, userOrTeacherId, courseId, subjectId);

        public async Task<TeacherAllocationIndexViewModel> GetAllocationsPageAsync(
            Guid tenantId, Guid? academicYearId, Guid? batchId, Guid? teacherId)
        {
            return new TeacherAllocationIndexViewModel
            {
                AcademicYearFilter = academicYearId,
                BatchFilter = batchId,
                TeacherFilter = teacherId,
                AcademicYearOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "AcademicYear", academicYearId?.ToString(), activeOnly: true),
                BatchOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "Batch", batchId?.ToString(), activeOnly: true),
                SubjectOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "Subject", null, activeOnly: true),
                TeacherOptions = GetTeacherOrStaffOptions(teacherId?.ToString()),
                Allocations = await _dal.GetAllocationsAsync(tenantId, academicYearId, batchId, teacherId),
                Substitutions = await _dal.GetSubstitutionsAsync(tenantId, batchId, teacherId)
            };
        }

        public async Task<ServiceResult> SaveAllocationAsync(Guid tenantId, TeacherAllocationFormModel m)
        {
            if (m == null) return ServiceResult.Fail("Invalid allocation payload.");
            if (m.TSA_AcademicYearId == Guid.Empty) return ServiceResult.Fail("Please select an Academic Year.");
            if (m.TSA_BatchId == Guid.Empty) return ServiceResult.Fail("Please select a Batch / Section.");
            if (m.TSA_SubjectId == Guid.Empty) return ServiceResult.Fail("Please select a Subject.");
            if (m.TSA_TeacherId == Guid.Empty) return ServiceResult.Fail("Please select a Teacher.");
            if (m.TSA_MaxWeeklyPeriods.HasValue && (m.TSA_MaxWeeklyPeriods < 1 || m.TSA_MaxWeeklyPeriods > 60))
                return ServiceResult.Fail("Max weekly periods must be between 1 and 60.");

            var ok = await _dal.UpsertAllocationAsync(tenantId, m);
            return ok ? ServiceResult.Ok("Teacher allocation saved successfully.") : ServiceResult.Fail("Unable to save teacher allocation.");
        }

        public async Task<ServiceResult> BulkAssignAllocationsAsync(Guid tenantId, Guid academicYearId, Guid batchId, Guid teacherId, List<Guid> subjectIds)
        {
            if (academicYearId == Guid.Empty || batchId == Guid.Empty || teacherId == Guid.Empty)
                return ServiceResult.Fail("Academic Year, Batch, and Teacher are required.");
            if (subjectIds == null || subjectIds.Count == 0)
                return ServiceResult.Fail("Select at least one subject to allocate.");

            int count = 0;
            foreach (var subId in subjectIds.Distinct().Where(x => x != Guid.Empty))
            {
                await _dal.UpsertAllocationAsync(tenantId, new TeacherAllocationFormModel
                {
                    TSA_AcademicYearId = academicYearId,
                    TSA_BatchId = batchId,
                    TSA_SubjectId = subId,
                    TSA_TeacherId = teacherId,
                    TSA_MaxWeeklyPeriods = 24
                });
                count++;
            }
            return ServiceResult.Ok($"Assigned {count} subject allocation(s) to the teacher.");
        }

        public async Task<ServiceResult> CopyAllocationsYearAsync(Guid tenantId, Guid sourceYearId, Guid targetYearId)
        {
            if (sourceYearId == Guid.Empty || targetYearId == Guid.Empty || sourceYearId == targetYearId)
                return ServiceResult.Fail("Select two different academic years to copy allocations.");

            var copied = await _dal.CopyAllocationsFromYearAsync(tenantId, sourceYearId, targetYearId);
            return copied > 0
                ? ServiceResult.Ok($"Copied {copied} teacher allocation(s) to the target academic year.")
                : ServiceResult.Fail("No new active allocations found to copy.");
        }

        public async Task<ServiceResult> DeleteAllocationAsync(Guid tenantId, Guid allocationId)
        {
            if (allocationId == Guid.Empty) return ServiceResult.Fail("Allocation ID is required.");
            try
            {
                var ok = await _dal.DeleteAllocationAsync(tenantId, allocationId);
                return ok ? ServiceResult.Ok("Teacher allocation deleted.") : ServiceResult.Fail("Allocation not found.");
            }
            catch (SqlException ex) when (ex.Number >= 50000)
            {
                return ServiceResult.Fail(ex.Message);
            }
        }

        public async Task<ServiceResult> CreateSubstitutionAsync(Guid tenantId, TeacherSubstitutionFormModel m)
        {
            if (m.TSB_BatchId == Guid.Empty || m.TSB_SubjectId == Guid.Empty || m.TSB_SubstituteTeacherId == Guid.Empty)
                return ServiceResult.Fail("Batch, Subject, and Substitute Teacher are required.");
            if (m.TSB_OriginalTeacherId.HasValue && m.TSB_OriginalTeacherId.Value == m.TSB_SubstituteTeacherId)
                return ServiceResult.Fail("Substitute teacher cannot be the same as the regular teacher.");
            if (m.TSB_SubstitutionDate.Date < DateTime.UtcNow.Date)
                return ServiceResult.Fail("Substitution date cannot be in the past.");

            var holiday = await _dal.CheckHolidayOnDateAsync(tenantId, m.TSB_SubstitutionDate);
            if (!string.IsNullOrWhiteSpace(holiday))
                return ServiceResult.Fail($"Cannot schedule substitution on {m.TSB_SubstitutionDate:dd MMM yyyy}: Holiday ({holiday}).");

            var id = await _dal.CreateSubstitutionAsync(tenantId, m);
            return ServiceResult.Ok("Substitute teacher assigned for " + m.TSB_SubstitutionDate.ToString("dd MMM yyyy") + ".", id);
        }

        public async Task<ServiceResult> DeleteSubstitutionAsync(Guid tenantId, Guid substitutionId)
        {
            var ok = await _dal.DeleteSubstitutionAsync(tenantId, substitutionId);
            return ok ? ServiceResult.Ok("Substitution removed.") : ServiceResult.Fail("Substitution not found.");
        }

        public async Task<StudentElectivePageViewModel> GetStudentElectivesPageAsync(Guid tenantId, Guid? academicYearId, Guid? batchId)
        {
            var vm = new StudentElectivePageViewModel
            {
                AcademicYearId = academicYearId,
                BatchId = batchId,
                AcademicYearOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "AcademicYear", academicYearId?.ToString(), activeOnly: true),
                BatchOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "Batch", batchId?.ToString(), activeOnly: true),
                StudentOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "Student", null, activeOnly: true),
                Enrollments = await _dal.GetStudentElectivesAsync(tenantId, batchId, null)
            };

            if (batchId.HasValue && batchId.Value != Guid.Empty)
            {
                var electives = await _dal.GetElectiveSubjectsByBatchAsync(tenantId, batchId.Value);
                vm.ElectiveSubjectOptions = electives.Select(e => new SelectListItem
                {
                    Value = e.Id.ToString(),
                    Text = !string.IsNullOrWhiteSpace(e.Code) ? $"{e.Name} ({e.Code})" : e.Name
                }).ToList();
            }
            return vm;
        }

        public async Task<ServiceResult> SaveStudentElectivesAsync(Guid tenantId, Guid studentId, Guid batchId, Guid academicYearId, List<Guid> subjectIds)
        {
            if (studentId == Guid.Empty || batchId == Guid.Empty || academicYearId == Guid.Empty)
                return ServiceResult.Fail("Student, Batch, and Academic Year are required.");

            await _dal.SaveStudentElectivesAsync(tenantId, studentId, batchId, academicYearId, subjectIds ?? new List<Guid>());
            return ServiceResult.Ok("Student elective subject enrollments updated.");
        }

        public Task<List<(Guid Id, string Name, string Code)>> GetElectiveSubjectsByBatchAsync(Guid tenantId, Guid batchId) =>
            _dal.GetElectiveSubjectsByBatchAsync(tenantId, batchId);

        public Task<List<(Guid Id, string Name, string Code)>> GetSubjectsByBatchAsync(Guid tenantId, Guid batchId) =>
            _dal.GetSubjectsByBatchAsync(tenantId, batchId);

        public async Task<LearningHubAdminViewModel> GetLearningHubAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid? batchId, Guid? subjectId)
        {
            Guid? teacherScope = isAdmin ? null : userOrTeacherId;
            return new LearningHubAdminViewModel
            {
                IsAdmin = isAdmin,
                BatchFilter = batchId,
                SubjectFilter = subjectId,
                BatchOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "Batch", batchId?.ToString(), activeOnly: true),
                SubjectOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "Subject", subjectId?.ToString(), activeOnly: true),
                StudentOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "Student", null, activeOnly: true),
                LessonPlans = await _dal.GetLessonPlansAsync(tenantId, batchId, subjectId, teacherScope),
                StudyMaterials = await _dal.GetStudyMaterialsAsync(tenantId, batchId, subjectId, teacherScope),
                OnlineClasses = await _dal.GetOnlineClassesAsync(tenantId, batchId, subjectId, teacherScope),
                DiaryEntries = await _dal.GetDiaryEntriesAsync(tenantId, batchId, null, teacherScope)
            };
        }

        public async Task<ServiceResult> SaveLessonPlanAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, LessonPlan model)
        {
            if (model.LP_BatchId == Guid.Empty || model.LP_SubjectId == Guid.Empty || string.IsNullOrWhiteSpace(model.LP_Title))
                return ServiceResult.Fail("Batch, Subject, and Lesson Plan Title are required.");

            if (!isAdmin && !await _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, model.LP_BatchId, model.LP_SubjectId))
                return ServiceResult.Fail("Forbidden: You are not assigned to this class and subject.");

            model.LP_TenantId = tenantId;
            if (model.LP_TeacherId == Guid.Empty) model.LP_TeacherId = userOrTeacherId;
            model.LP_Title = model.LP_Title.Trim();
            var id = await _dal.UpsertLessonPlanAsync(model);
            return ServiceResult.Ok("Lesson plan saved successfully.", id);
        }

        public async Task<ServiceResult> DeleteLessonPlanAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id)
        {
            var existing = await _dal.GetLessonPlanByIdAsync(tenantId, id);
            if (existing == null) return ServiceResult.Fail("Lesson plan not found.");
            if (!isAdmin && !await _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, existing.LP_BatchId, existing.LP_SubjectId))
                return ServiceResult.Fail("Forbidden: You cannot delete another teacher's lesson plan.");

            var ok = await _dal.DeleteLessonPlanAsync(tenantId, id);
            return ok ? ServiceResult.Ok("Lesson plan deleted.") : ServiceResult.Fail("Unable to delete lesson plan.");
        }

        public async Task<ServiceResult> SaveStudyMaterialAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, StudyMaterialFormModel model, string webRootPath)
        {
            if (model.SM_BatchId == Guid.Empty || model.SM_SubjectId == Guid.Empty || string.IsNullOrWhiteSpace(model.SM_Title))
                return ServiceResult.Fail("Batch, Subject, and Title are required.");

            if (!isAdmin && !await _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, model.SM_BatchId, model.SM_SubjectId))
                return ServiceResult.Fail("Forbidden: You are not assigned to this class and subject.");

            string finalUrl = model.SM_FileUrl?.Trim() ?? string.Empty;
            if (model.UploadFile != null && model.UploadFile.Length > 0)
            {
                var (valid, errMsg, savedUrl) = await ValidateAndSaveUploadAsync(model.UploadFile, webRootPath);
                if (!valid) return ServiceResult.Fail(errMsg ?? "Invalid file upload.");
                finalUrl = savedUrl!;
            }

            if (string.IsNullOrWhiteSpace(finalUrl))
                return ServiceResult.Fail("Please upload a file or provide a resource URL.");

            var id = await _dal.CreateStudyMaterialAsync(new StudyMaterial
            {
                SM_TenantId = tenantId,
                SM_BatchId = model.SM_BatchId,
                SM_SubjectId = model.SM_SubjectId,
                SM_TeacherId = userOrTeacherId,
                SM_SyllabusId = model.SM_SyllabusId,
                SM_Title = model.SM_Title.Trim(),
                SM_Description = model.SM_Description?.Trim(),
                SM_MaterialType = string.IsNullOrWhiteSpace(model.SM_MaterialType) ? "Document" : model.SM_MaterialType.Trim(),
                SM_FileUrl = finalUrl,
                SM_IsPublished = model.SM_IsPublished
            });

            return ServiceResult.Ok(model.SM_IsPublished ? "Study material published successfully." : "Study material saved as draft.", id);
        }

        public async Task<ServiceResult> ToggleStudyMaterialPublishAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id, bool isPublished)
        {
            var existing = await _dal.GetStudyMaterialByIdAsync(tenantId, id);
            if (existing == null) return ServiceResult.Fail("Study material not found.");
            if (!isAdmin && !await _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, existing.SM_BatchId, existing.SM_SubjectId))
                return ServiceResult.Fail("Forbidden: You cannot modify another teacher's material.");

            var ok = await _dal.ToggleStudyMaterialPublishAsync(tenantId, id, isPublished);
            return ok ? ServiceResult.Ok(isPublished ? "Material published." : "Material unpublished (draft).") : ServiceResult.Fail("Update failed.");
        }

        public async Task<ServiceResult> DeleteStudyMaterialAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id)
        {
            var existing = await _dal.GetStudyMaterialByIdAsync(tenantId, id);
            if (existing == null) return ServiceResult.Fail("Study material not found.");
            if (!isAdmin && !await _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, existing.SM_BatchId, existing.SM_SubjectId))
                return ServiceResult.Fail("Forbidden: You cannot delete another teacher's material.");

            var ok = await _dal.DeleteStudyMaterialAsync(tenantId, id);
            return ok ? ServiceResult.Ok("Study material deleted.") : ServiceResult.Fail("Unable to delete material.");
        }

        public async Task<ServiceResult> SaveOnlineClassAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, OnlineClassFormModel model)
        {
            if (model.OC_BatchId == Guid.Empty || model.OC_SubjectId == Guid.Empty || string.IsNullOrWhiteSpace(model.OC_Title))
                return ServiceResult.Fail("Batch, Subject, and Title are required.");
            if (string.IsNullOrWhiteSpace(model.OC_MeetingUrl) || !Uri.TryCreate(model.OC_MeetingUrl.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                return ServiceResult.Fail("Please enter a valid HTTP/HTTPS meeting link.");
            if (!TimeSpan.TryParse(model.OC_StartTime, out var st) || !TimeSpan.TryParse(model.OC_EndTime, out var et) || et <= st)
                return ServiceResult.Fail("Valid Start and End times are required (End Time must be after Start Time).");
            if (model.OC_ScheduledDate.Date < DateTime.Today)
                return ServiceResult.Fail("Online class date cannot be in the past.");

            if (!isAdmin && !await _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, model.OC_BatchId, model.OC_SubjectId))
                return ServiceResult.Fail("Forbidden: You are not assigned to this class and subject.");

            var holiday = await _dal.CheckHolidayOnDateAsync(tenantId, model.OC_ScheduledDate);
            if (!string.IsNullOrWhiteSpace(holiday))
                return ServiceResult.Fail($"Cannot schedule online class on {model.OC_ScheduledDate:dd MMM yyyy}: School Holiday ({holiday}).");

            var id = await _dal.UpsertOnlineClassAsync(new OnlineClassSession
            {
                OC_Id = model.OC_Id ?? Guid.Empty,
                OC_TenantId = tenantId,
                OC_BatchId = model.OC_BatchId,
                OC_SubjectId = model.OC_SubjectId,
                OC_TeacherId = userOrTeacherId,
                OC_Title = model.OC_Title.Trim(),
                OC_Description = model.OC_Description?.Trim(),
                OC_ScheduledDate = model.OC_ScheduledDate.Date,
                OC_StartTime = st,
                OC_EndTime = et,
                OC_MeetingUrl = model.OC_MeetingUrl.Trim(),
                OC_Platform = string.IsNullOrWhiteSpace(model.OC_Platform) ? "Google Meet" : model.OC_Platform.Trim(),
                OC_Status = string.IsNullOrWhiteSpace(model.OC_Status) ? "Scheduled" : model.OC_Status.Trim(),
                OC_IsPublished = model.OC_IsPublished
            });

            return ServiceResult.Ok("Online class session scheduled successfully.", id);
        }

        public async Task<ServiceResult> UpdateOnlineClassStatusAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id, string status)
        {
            var existing = await _dal.GetOnlineClassByIdAsync(tenantId, id);
            if (existing == null) return ServiceResult.Fail("Online class not found.");
            if (!isAdmin && !await _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, existing.OC_BatchId, existing.OC_SubjectId))
                return ServiceResult.Fail("Forbidden: You cannot modify another teacher's online class.");

            var ok = await _dal.UpdateOnlineClassStatusAsync(tenantId, id, status);
            return ok ? ServiceResult.Ok($"Online class marked as {status}.") : ServiceResult.Fail("Update failed.");
        }

        public async Task<ServiceResult> DeleteOnlineClassAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id)
        {
            var existing = await _dal.GetOnlineClassByIdAsync(tenantId, id);
            if (existing == null) return ServiceResult.Fail("Online class not found.");
            if (!isAdmin && !await _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, existing.OC_BatchId, existing.OC_SubjectId))
                return ServiceResult.Fail("Forbidden: You cannot delete another teacher's online class.");

            var ok = await _dal.DeleteOnlineClassAsync(tenantId, id);
            return ok ? ServiceResult.Ok("Online class removed.") : ServiceResult.Fail("Delete failed.");
        }

        public async Task<ServiceResult> CreateDiaryEntryAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, StudentDiaryEntry model)
        {
            if (model.SD_BatchId == Guid.Empty || string.IsNullOrWhiteSpace(model.SD_Title) || string.IsNullOrWhiteSpace(model.SD_Note))
                return ServiceResult.Fail("Batch, Title, and Note are required.");
            if (!isAdmin && !await _dal.HasTeacherScopeAsync(tenantId, userOrTeacherId, model.SD_BatchId, model.SD_SubjectId))
                return ServiceResult.Fail("Forbidden: You are not assigned to this class/section.");

            model.SD_TenantId = tenantId;
            if (model.SD_TeacherId == Guid.Empty) model.SD_TeacherId = userOrTeacherId;
            model.SD_Title = model.SD_Title.Trim();
            model.SD_Note = model.SD_Note.Trim();
            var id = await _dal.CreateDiaryEntryAsync(model);
            return ServiceResult.Ok("Diary entry published successfully.", id);
        }

        public async Task<ServiceResult> DeleteDiaryEntryAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin, Guid id)
        {
            var entries = await _dal.GetDiaryEntriesAsync(tenantId, null, null, isAdmin ? null : userOrTeacherId);
            if (!isAdmin && !entries.Any(e => e.SD_Id == id))
                return ServiceResult.Fail("Forbidden: You cannot delete another teacher's diary entry.");

            var ok = await _dal.DeleteDiaryEntryAsync(tenantId, id);
            return ok ? ServiceResult.Ok("Diary entry deleted.") : ServiceResult.Fail("Delete failed.");
        }

        public async Task<AcademicDeliveryReportsViewModel> GetAdminReportsAsync(Guid tenantId, Guid? academicYearId)
        {
            var vm = await _dal.GetAdminReportsAsync(tenantId, academicYearId);
            vm.AcademicYearOptions = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "AcademicYear", academicYearId?.ToString(), activeOnly: true);
            return vm;
        }

        public Task<TeacherWorkspaceViewModel> GetTeacherDashboardAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin) =>
            _dal.GetTeacherDashboardAsync(tenantId, userOrTeacherId, isAdmin);

        public Task<string?> CheckHolidayOnDateAsync(Guid tenantId, DateTime date) =>
            _dal.CheckHolidayOnDateAsync(tenantId, date);

        private List<SelectListItem> GetTeacherOrStaffOptions(string? selected = null)
        {
            var list = MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "Teacher", selected, activeOnly: true);
            if (list.Count > 0) return list;
            return MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, "Staff", selected, activeOnly: true);
        }

        public static async Task<(bool Valid, string? Error, string? SavedUrl)> ValidateAndSaveUploadAsync(IFormFile file, string webRootPath)
        {
            if (file == null || file.Length == 0)
                return (false, "Uploaded file is empty.", null);
            if (file.Length > MaxUploadBytes)
                return (false, "File exceeds maximum allowed size of 10 MB.", null);

            var ext = Path.GetExtension(file.FileName);
            if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
                return (false, $"File type '{ext}' is not allowed. Allowed types: {string.Join(", ", AllowedExtensions)}", null);

            var header = new byte[Math.Min(8, (int)file.Length)];
            using (var ms = file.OpenReadStream())
            {
                await ms.ReadAsync(header, 0, header.Length);
            }

            // Block disguised PE/ELF executables (MZ / ELF / shebang)
            if (header.Length >= 2 && header[0] == 0x4D && header[1] == 0x5A)
                return (false, "Invalid or unsafe executable file detected.", null);
            if (header.Length >= 4 && header[0] == 0x7F && header[1] == 0x45 && header[2] == 0x4C && header[3] == 0x46)
                return (false, "Invalid or unsafe binary file detected.", null);

            var folder = Path.Combine(string.IsNullOrWhiteSpace(webRootPath) ? Path.GetTempPath() : webRootPath, "uploads", "academic-delivery");
            Directory.CreateDirectory(folder);
            var safeName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
            var fullPath = Path.Combine(folder, safeName);

            using (var stream = new FileStream(fullPath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            return (true, null, $"/uploads/academic-delivery/{safeName}");
        }
    }
}
