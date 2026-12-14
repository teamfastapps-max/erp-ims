using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.HomeTask;
using IMS.Services.Common;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Services
{
    public class HomeTaskService : IHomeTaskService
    {
        private readonly IHomeTaskDAL _repo;
        private readonly IMasterService _masterService;
        private readonly IDropdownService _dropdownService;

        public HomeTaskService(IHomeTaskDAL repo, IMasterService masterService, IDropdownService dropdownService)
        {
            _repo = repo;
            _masterService = masterService;
            _dropdownService = dropdownService;
        }

        public async Task<HomeTaskIndexViewModel> GetListAsync(
            Guid tenantId, Guid? batchId, Guid? subjectId, string? status, string? search, int page, int pageSize, Guid? teacherId = null)
        {
            page = page < 1 ? 1 : page;
            pageSize = pageSize is < 1 or > 100 ? 10 : pageSize;

            var (items, total) = await _repo.GetPagedAsync(tenantId, batchId, subjectId, status, search, page, pageSize, teacherId);

            return new HomeTaskIndexViewModel
            {
                BatchFilter = batchId,
                SubjectFilter = subjectId,
                StatusFilter = status,
                SearchTerm = search,
                PageNumber = page,
                PageSize = pageSize,
                TotalCount = total,
                BatchOptions = GetDropdownSelectList("Batch", batchId?.ToString()),
                SubjectOptions = GetDropdownSelectList("Subject", subjectId?.ToString()),
                StatusOptions = new()
                {
                    new() { Value = "Draft", Text = "Draft", Selected = status == "Draft" },
                    new() { Value = "Published", Text = "Published", Selected = status == "Published" },
                    new() { Value = "Active", Text = "Active", Selected = status == "Active" },
                    new() { Value = "Closed", Text = "Closed", Selected = status == "Closed" }
                },
                Tasks = items.Select(t => new HomeTaskListItemViewModel
                {
                    HT_Id = t.HT_Id,
                    BatchName = t.BatchName ?? "-",
                    SubjectName = t.SubjectName ?? "-",
                    TeacherName = t.TeacherName,
                    HT_Title = t.HT_Title,
                    HT_AssignedDate = t.HT_AssignedDate,
                    HT_DueDate = t.HT_DueDate,
                    HT_MaxMarks = t.HT_MaxMarks,
                    HT_Status = t.HT_Status,
                    HT_IsActive = t.HT_IsActive,
                    SubmissionCount = t.SubmissionCount
                }).ToList()
            };
        }

        public async Task<HomeTaskFormViewModel> GetEmptyFormAsync(Guid tenantId)
        {
            var vm = new HomeTaskFormViewModel();
            PopulateDropdowns(vm, tenantId);
            return await Task.FromResult(vm);
        }

        public async Task<HomeTaskFormViewModel?> GetForEditAsync(Guid id, Guid tenantId)
        {
            var task = await _repo.GetByIdAsync(id, tenantId);
            if (task == null) return null;

            var vm = new HomeTaskFormViewModel
            {
                HT_Id = task.HT_Id,
                HT_BatchId = task.HT_BatchId,
                HT_SubjectId = task.HT_SubjectId,
                HT_TeacherId = task.HT_TeacherId,
                HT_Title = task.HT_Title,
                HT_Description = task.HT_Description,
                HT_AssignedDate = task.HT_AssignedDate,
                HT_DueDate = task.HT_DueDate,
                HT_AttachmentUrl = task.HT_AttachmentUrl,
                HT_MaxMarks = task.HT_MaxMarks,
                HT_Status = task.HT_Status,
                HT_IsLateAllowed = task.HT_IsLateAllowed,
                HT_AllowResubmit = task.HT_AllowResubmit,
                HT_AcademicYearId = task.HT_AcademicYearId
            };

            PopulateDropdowns(vm, tenantId);
            return vm;
        }

        public async Task<HomeTaskDetailsViewModel?> GetDetailsAsync(Guid id, Guid tenantId)
        {
            return await _repo.GetDetailsByIdAsync(id, tenantId);
        }

        public async Task<ServiceResult> CreateAsync(HomeTaskFormViewModel model, Guid tenantId)
        {
            if (model.HT_BatchId == Guid.Empty) return ServiceResult.Fail("Batch is required.");
            if (model.HT_SubjectId == Guid.Empty) return ServiceResult.Fail("Subject is required.");
            if (string.IsNullOrWhiteSpace(model.HT_Title)) return ServiceResult.Fail("Task title is required.");
            if (string.IsNullOrWhiteSpace(model.HT_Description)) return ServiceResult.Fail("Task description is required.");
            if (model.HT_DueDate.Date < DateTime.Today) return ServiceResult.Fail("Due date cannot be in the past.");
            if (model.HT_DueDate.Date < model.HT_AssignedDate.Date) return ServiceResult.Fail("Due date cannot be earlier than assigned date.");
            if (model.HT_MaxMarks.HasValue && model.HT_MaxMarks.Value < 0) return ServiceResult.Fail("Maximum marks cannot be negative.");

            var status = string.IsNullOrWhiteSpace(model.HT_Status) ? "Published" : model.HT_Status.Trim();
            var entity = new HomeTask
            {
                HT_Id = Guid.NewGuid(),
                HT_TenantId = tenantId,
                HT_BatchId = model.HT_BatchId,
                HT_SubjectId = model.HT_SubjectId,
                HT_TeacherId = model.HT_TeacherId,
                HT_Title = model.HT_Title.Trim(),
                HT_Description = model.HT_Description.Trim(),
                HT_AssignedDate = model.HT_AssignedDate,
                HT_DueDate = model.HT_DueDate,
                HT_AttachmentUrl = model.HT_AttachmentUrl?.Trim(),
                HT_MaxMarks = model.HT_MaxMarks,
                HT_Status = status,
                HT_IsLateAllowed = model.HT_IsLateAllowed,
                HT_AllowResubmit = model.HT_AllowResubmit,
                HT_AcademicYearId = model.HT_AcademicYearId
            };

            var id = await _repo.CreateAsync(entity);
            return ServiceResult.Ok(status == "Draft" ? "Homework saved as draft." : "Homework published successfully.", id);
        }

        public async Task<ServiceResult> UpdateAsync(HomeTaskFormViewModel model, Guid tenantId)
        {
            if (!model.HT_Id.HasValue || model.HT_Id == Guid.Empty)
                return ServiceResult.Fail("Task Id is required.");
            if (model.HT_BatchId == Guid.Empty) return ServiceResult.Fail("Batch is required.");
            if (model.HT_SubjectId == Guid.Empty) return ServiceResult.Fail("Subject is required.");
            if (string.IsNullOrWhiteSpace(model.HT_Title)) return ServiceResult.Fail("Task title is required.");
            if (string.IsNullOrWhiteSpace(model.HT_Description)) return ServiceResult.Fail("Task description is required.");
            if (model.HT_DueDate.Date < model.HT_AssignedDate.Date) return ServiceResult.Fail("Due date cannot be earlier than assigned date.");
            if (model.HT_MaxMarks.HasValue && model.HT_MaxMarks.Value < 0) return ServiceResult.Fail("Maximum marks cannot be negative.");

            var entity = new HomeTask
            {
                HT_Id = model.HT_Id.Value,
                HT_TenantId = tenantId,
                HT_BatchId = model.HT_BatchId,
                HT_SubjectId = model.HT_SubjectId,
                HT_TeacherId = model.HT_TeacherId,
                HT_Title = model.HT_Title.Trim(),
                HT_Description = model.HT_Description.Trim(),
                HT_AssignedDate = model.HT_AssignedDate,
                HT_DueDate = model.HT_DueDate,
                HT_AttachmentUrl = model.HT_AttachmentUrl?.Trim(),
                HT_MaxMarks = model.HT_MaxMarks,
                HT_Status = string.IsNullOrWhiteSpace(model.HT_Status) ? "Published" : model.HT_Status.Trim(),
                HT_IsLateAllowed = model.HT_IsLateAllowed,
                HT_AllowResubmit = model.HT_AllowResubmit,
                HT_AcademicYearId = model.HT_AcademicYearId
            };

            var success = await _repo.UpdateAsync(entity);
            return success ? ServiceResult.Ok("Home task updated successfully.", model.HT_Id) : ServiceResult.Fail("Failed to update home task.");
        }

        public async Task<ServiceResult> DeleteAsync(Guid id, Guid tenantId, bool confirmWithSubmissions = false)
        {
            var count = await _repo.GetSubmissionCountAsync(id);
            if (count > 0 && !confirmWithSubmissions)
            {
                return ServiceResult.Fail($"This homework already has {count} student submission(s). Please confirm deletion to remove all associated submissions.");
            }

            var success = await _repo.DeleteAsync(id, tenantId);
            return success ? ServiceResult.Ok("Home task deleted successfully.") : ServiceResult.Fail("Unable to delete home task.");
        }

        public async Task<ServiceResult> ToggleActiveAsync(Guid id, Guid tenantId, bool isActive)
        {
            var success = await _repo.ToggleActiveAsync(id, tenantId, isActive);
            return success ? ServiceResult.Ok(isActive ? "Task activated." : "Task deactivated.") : ServiceResult.Fail("Unable to update status.");
        }

        public async Task<ServiceResult> GradeSubmissionAsync(GradeHomeTaskSubmissionRequest model, Guid tenantId, Guid evaluatedBy)
        {
            if (model == null || model.HTS_Id == Guid.Empty || model.HomeTaskId == Guid.Empty)
                return ServiceResult.Fail("Submission reference is required.");

            var task = await _repo.GetByIdAsync(model.HomeTaskId, tenantId);
            if (task == null)
                return ServiceResult.Fail("Home task not found.");

            if (model.MarksObtained.HasValue)
            {
                if (model.MarksObtained.Value < 0)
                    return ServiceResult.Fail("Marks obtained cannot be negative.");
                if (task.HT_MaxMarks.HasValue && model.MarksObtained.Value > task.HT_MaxMarks.Value)
                    return ServiceResult.Fail($"Marks obtained cannot exceed maximum marks ({task.HT_MaxMarks.Value:0.##}).");
            }

            var ok = await _repo.GradeSubmissionAsync(model.HTS_Id, tenantId, model.MarksObtained, model.TeacherRemarks?.Trim(), evaluatedBy);
            return ok ? ServiceResult.Ok("Submission graded and feedback saved.") : ServiceResult.Fail("Submission not found.");
        }

        public void PopulateDropdowns(HomeTaskFormViewModel vm, Guid tenantId)
        {
            vm.BatchOptions = GetDropdownSelectList("Batch", vm.HT_BatchId.ToString());
            vm.SubjectOptions = GetDropdownSelectList("Subject", vm.HT_SubjectId.ToString());
            vm.TeacherOptions = GetDropdownSelectList("Teacher", vm.HT_TeacherId?.ToString());
            if (vm.TeacherOptions.Count == 0)
                vm.TeacherOptions = GetDropdownSelectList("Staff", vm.HT_TeacherId?.ToString());
            vm.StatusOptions = new()
            {
                new() { Value = "Draft", Text = "Draft (Hidden from Students)", Selected = vm.HT_Status == "Draft" },
                new() { Value = "Published", Text = "Published", Selected = vm.HT_Status == "Published" || vm.HT_Status == "Active" },
                new() { Value = "Closed", Text = "Closed", Selected = vm.HT_Status == "Closed" }
            };
        }

        private List<SelectListItem> GetDropdownSelectList(string entityType, string? selectedValue = null) =>
            MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, entityType, selectedValue, activeOnly: true);
    }
}
