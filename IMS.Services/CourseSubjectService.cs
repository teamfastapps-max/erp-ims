using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Academic;
using IMS.Models.Entities;
using IMS.Models.ViewModels;
using IMS.Services.Common;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Services
{
    public class CourseSubjectService : ICourseSubjectService
    {
        private readonly ICourseSubjectDAL _repo;
        private readonly IMasterService _masterService;
        private readonly IDropdownService _dropdownService;

        public CourseSubjectService(ICourseSubjectDAL repo, IMasterService masterService, IDropdownService dropdownService)
        {
            _repo = repo;
            _masterService = masterService;
            _dropdownService = dropdownService;
        }

        public async Task<CourseSubjectIndexViewModel> GetListAsync(Guid tenantId, Guid? courseId, Guid? academicYearId = null)
        {
            var items = courseId.HasValue && courseId.Value != Guid.Empty
                ? await _repo.GetByCourseIdAsync(courseId.Value, tenantId, academicYearId)
                : await _repo.GetAllAsync(tenantId, academicYearId);

            return new CourseSubjectIndexViewModel
            {
                CourseFilter = courseId,
                AcademicYearFilter = academicYearId,
                CourseOptions = GetDropdownSelectList("Course", courseId?.ToString()),
                AcademicYearOptions = GetDropdownSelectList("AcademicYear", academicYearId?.ToString()),
                SubjectOptions = GetDropdownSelectList("Subject", null),
                Items = items.ConvertAll(s => new CourseSubjectListItemViewModel
                {
                    CS_Id = s.CS_Id,
                    CS_CourseId = s.CS_CourseId,
                    CS_SubjectId = s.CS_SubjectId,
                    CS_AcademicYearId = s.CS_AcademicYearId,
                    CourseName = s.CourseName ?? "-",
                    SubjectName = s.SubjectName ?? "-",
                    AcademicYearName = s.AcademicYearName ?? "All Years",
                    CS_SequenceNo = s.CS_SequenceNo,
                    CS_IsMandatory = s.CS_IsMandatory,
                    CS_SubjectType = s.CS_SubjectType ?? (s.CS_IsMandatory ? "Core" : "Elective"),
                    CS_Stream = s.CS_Stream,
                    CS_WeeklyPeriods = s.CS_WeeklyPeriods,
                    CS_MaxMarks = s.CS_MaxMarks,
                    CS_PassMarks = s.CS_PassMarks
                })
            };
        }

        public async Task<CourseSubjectFormViewModel?> GetForEditAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null)
        {
            var item = await _repo.GetByIdAsync(courseId, subjectId, tenantId, academicYearId);
            if (item == null) return null;

            var vm = new CourseSubjectFormViewModel
            {
                CS_Id = item.CS_Id,
                CS_CourseId = item.CS_CourseId,
                CS_SubjectId = item.CS_SubjectId,
                CS_AcademicYearId = item.CS_AcademicYearId,
                CS_SequenceNo = item.CS_SequenceNo,
                CS_IsMandatory = item.CS_IsMandatory,
                CS_SubjectType = item.CS_SubjectType,
                CS_Stream = item.CS_Stream,
                CS_WeeklyPeriods = item.CS_WeeklyPeriods,
                CS_MaxMarks = item.CS_MaxMarks,
                CS_PassMarks = item.CS_PassMarks
            };
            PopulateDropdowns(vm, tenantId);
            return vm;
        }

        public async Task<int> GetNextSequenceNoAsync(Guid courseId, Guid tenantId, Guid? academicYearId = null)
        {
            if (courseId == Guid.Empty) return 1;
            return await _repo.GetNextSequenceNoAsync(courseId, tenantId, academicYearId);
        }

        public async Task<ServiceResult> CreateAsync(CourseSubjectFormViewModel model, Guid tenantId)
        {
            if (model == null)
                return ServiceResult.Fail("Invalid form data.");

            if (model.CS_CourseId == Guid.Empty)
                return ServiceResult.Fail("Please select a Course / Class.");

            if (model.CS_SubjectId == Guid.Empty)
                return ServiceResult.Fail("Please select a Subject.");

            if (await _repo.ExistsAsync(model.CS_CourseId, model.CS_SubjectId, tenantId, model.CS_AcademicYearId))
                return ServiceResult.Fail("This subject is already assigned to this course for the selected academic year.");

            if (model.CS_SequenceNo <= 0)
            {
                model.CS_SequenceNo = await _repo.GetNextSequenceNoAsync(model.CS_CourseId, tenantId, model.CS_AcademicYearId);
            }
            else if (await _repo.SequenceExistsAsync(model.CS_CourseId, model.CS_SequenceNo, null, tenantId, model.CS_AcademicYearId))
            {
                var nextSeq = await _repo.GetNextSequenceNoAsync(model.CS_CourseId, tenantId, model.CS_AcademicYearId);
                return ServiceResult.Fail($"Sequence number {model.CS_SequenceNo} is already assigned in this course. Next available sequence is {nextSeq}.");
            }

            if (model.CS_PassMarks.HasValue && model.CS_MaxMarks.HasValue && model.CS_PassMarks.Value > model.CS_MaxMarks.Value)
                return ServiceResult.Fail("Pass Marks cannot exceed Maximum Marks.");

            var entity = MapToEntity(model);
            var success = await _repo.CreateAsync(entity);
            return success
                ? ServiceResult.Ok("Subject mapping saved successfully.")
                : ServiceResult.Fail("Failed to save subject mapping.");
        }

        public async Task<ServiceResult> UpdateAsync(CourseSubjectFormViewModel model, Guid tenantId)
        {
            if (model == null || model.CS_CourseId == Guid.Empty || model.CS_SubjectId == Guid.Empty)
                return ServiceResult.Fail("Invalid Course or Subject.");

            if (model.CS_SequenceNo <= 0)
            {
                model.CS_SequenceNo = await _repo.GetNextSequenceNoAsync(model.CS_CourseId, tenantId, model.CS_AcademicYearId);
            }
            else if (await _repo.SequenceExistsAsync(model.CS_CourseId, model.CS_SequenceNo, model.CS_SubjectId, tenantId, model.CS_AcademicYearId))
            {
                return ServiceResult.Fail($"Sequence number {model.CS_SequenceNo} is already assigned to another subject in this course.");
            }

            if (model.CS_PassMarks.HasValue && model.CS_MaxMarks.HasValue && model.CS_PassMarks.Value > model.CS_MaxMarks.Value)
                return ServiceResult.Fail("Pass Marks cannot exceed Maximum Marks.");

            var entity = MapToEntity(model);
            var success = await _repo.UpdateAsync(entity, tenantId);
            return success
                ? ServiceResult.Ok("Course subject updated successfully.")
                : ServiceResult.Fail("Record not found or update failed.");
        }

        public async Task<ServiceResult> DeleteAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null)
        {
            var impact = await _repo.GetMappingImpactAsync(courseId, subjectId);
            if (impact.TimetableCount > 0 || impact.HomeTaskCount > 0 || impact.AllocationCount > 0 || impact.StudentCount > 0)
            {
                return ServiceResult.Fail(
                    $"Mapping is currently in use ({impact.AllocationCount} teacher allocation(s), {impact.TimetableCount} timetable slot(s), {impact.HomeTaskCount} homework task(s), {impact.StudentCount} enrolled student(s)) and cannot be deleted.");
            }

            var success = await _repo.DeleteAsync(courseId, subjectId, tenantId, academicYearId);
            return success
                ? ServiceResult.Ok("Subject removed from course successfully.")
                : ServiceResult.Fail("Unable to remove subject from course.");
        }

        public async Task<ServiceResult> CopyFromPreviousYearAsync(Guid tenantId, Guid sourceAcademicYearId, Guid targetAcademicYearId, Guid? courseId = null)
        {
            if (sourceAcademicYearId == Guid.Empty || targetAcademicYearId == Guid.Empty)
                return ServiceResult.Fail("Both source and target academic years are required.");
            if (sourceAcademicYearId == targetAcademicYearId)
                return ServiceResult.Fail("Source and target academic years must be different.");

            var count = await _repo.CopyYearAsync(tenantId, sourceAcademicYearId, targetAcademicYearId, courseId);
            return count > 0
                ? ServiceResult.Ok($"Copied {count} active course-subject mapping(s) into the target academic year.")
                : ServiceResult.Fail("No new active mappings found to copy from the source academic year.");
        }

        public async Task<ServiceResult> BulkAssignAsync(Guid tenantId, Guid courseId, Guid? academicYearId, List<Guid> subjectIds, string subjectType = "Core")
        {
            if (courseId == Guid.Empty) return ServiceResult.Fail("Please select a Course / Class.");
            if (subjectIds == null || subjectIds.Count == 0) return ServiceResult.Fail("Please select at least one subject.");

            int added = 0;
            foreach (var subId in subjectIds.Distinct().Where(id => id != Guid.Empty))
            {
                if (await _repo.ExistsAsync(courseId, subId, tenantId, academicYearId)) continue;
                var nextSeq = await _repo.GetNextSequenceNoAsync(courseId, tenantId, academicYearId);
                var isMandatory = string.Equals(subjectType, "Core", StringComparison.OrdinalIgnoreCase);
                await _repo.CreateAsync(new CourseSubject
                {
                    CS_Id = Guid.NewGuid(),
                    CS_CourseId = courseId,
                    CS_SubjectId = subId,
                    CS_AcademicYearId = academicYearId,
                    CS_SequenceNo = nextSeq,
                    CS_IsMandatory = isMandatory,
                    CS_SubjectType = string.IsNullOrWhiteSpace(subjectType) ? "Core" : subjectType,
                    CS_MaxMarks = 100,
                    CS_PassMarks = 30,
                    CS_IsActive = true
                });
                added++;
            }

            return added > 0
                ? ServiceResult.Ok($"Bulk assigned {added} subject(s) successfully.")
                : ServiceResult.Fail("Selected subjects are already mapped to this course.");
        }

        public Task<MappingImpactSummary> GetImpactAsync(Guid courseId, Guid subjectId) =>
            _repo.GetMappingImpactAsync(courseId, subjectId);

        public void PopulateDropdowns(CourseSubjectFormViewModel vm, Guid tenantId)
        {
            vm.CourseOptions = GetDropdownSelectList("Course", vm.CS_CourseId != Guid.Empty ? vm.CS_CourseId.ToString() : null);
            vm.SubjectOptions = GetDropdownSelectList("Subject", vm.CS_SubjectId != Guid.Empty ? vm.CS_SubjectId.ToString() : null);
            vm.AcademicYearOptions = GetDropdownSelectList("AcademicYear", vm.CS_AcademicYearId?.ToString());
        }

        private List<SelectListItem> GetDropdownSelectList(string entityType, string? selectedValue = null) =>
            MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, entityType, selectedValue, activeOnly: true);

        private static CourseSubject MapToEntity(CourseSubjectFormViewModel m)
        {
            var subjType = string.IsNullOrWhiteSpace(m.CS_SubjectType)
                ? (m.CS_IsMandatory ? "Core" : "Elective")
                : m.CS_SubjectType.Trim();
            return new CourseSubject
            {
                CS_Id = m.CS_Id ?? Guid.Empty,
                CS_CourseId = m.CS_CourseId,
                CS_SubjectId = m.CS_SubjectId,
                CS_AcademicYearId = m.CS_AcademicYearId,
                CS_SequenceNo = m.CS_SequenceNo,
                CS_IsMandatory = string.Equals(subjType, "Core", StringComparison.OrdinalIgnoreCase) && m.CS_IsMandatory,
                CS_SubjectType = subjType,
                CS_Stream = m.CS_Stream?.Trim(),
                CS_WeeklyPeriods = m.CS_WeeklyPeriods,
                CS_MaxMarks = m.CS_MaxMarks,
                CS_PassMarks = m.CS_PassMarks,
                CS_IsActive = true
            };
        }
    }
}
