using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Entities;
using IMS.Models.ViewModels;
using IMS.Services.Common;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Services
{
    public class TimetableService : ITimetableService
    {
        private readonly ITimetableDAL _repo;
        private readonly IMasterService _masterService;
        private readonly IDropdownService _dropdownService;

        public TimetableService(ITimetableDAL repo, IMasterService masterService, IDropdownService dropdownService)
        {
            _repo = repo;
            _masterService = masterService;
            _dropdownService = dropdownService;
        }

        public async Task<TimetableIndexViewModel> GetListAsync(Guid tenantId, Guid? batchId, Guid? branchId, Guid? staffId = null, Guid? academicYearId = null)
        {
            var items = await _repo.GetAllAsync(tenantId, batchId, branchId, staffId, academicYearId);
            var distinctItems = items?.GroupBy(t => t.TT_Id).Select(g => g.First()).ToList() ?? new List<Timetable>();
            return new TimetableIndexViewModel
            {
                BatchFilter = batchId,
                BranchFilter = branchId,
                Entries = distinctItems.ConvertAll(t => new TimetableListItemViewModel
                {
                    TT_Id = t.TT_Id,
                    TT_DayOfWeek = t.TT_DayOfWeek,
                    TT_StartTime = t.TT_StartTime,
                    TT_EndTime = t.TT_EndTime,
                    BatchName = t.BatchName ?? "-",
                    SubjectName = t.SubjectName ?? "-",
                    StaffName = t.StaffName ?? "-",
                    ClassroomName = t.ClassroomName ?? "-",
                    PeriodSlotName = t.PeriodSlotName
                })
            };
        }

        public async Task<TimetableDetailsViewModel> GetDetailsAsync(Guid id, Guid tenantId)
        {
            var t = await _repo.GetByIdAsync(id, tenantId);
            if (t == null) return null;
            return new TimetableDetailsViewModel
            {
                TT_Id = t.TT_Id,
                DayName = GetDayName(t.TT_DayOfWeek),
                TT_StartTime = t.TT_StartTime,
                TT_EndTime = t.TT_EndTime,
                SubjectName = t.SubjectName ?? "-",
                StaffName = t.StaffName ?? "-",
                ClassroomName = t.ClassroomName ?? "-",
                BatchName = t.BatchName ?? "-",
                TT_EffectiveFrom = t.TT_EffectiveFrom,
                TT_EffectiveTo = t.TT_EffectiveTo,
                TT_CreatedAt = t.TT_CreatedAt
            };
        }

        public async Task<TimetableFormViewModel> GetForEditAsync(Guid id, Guid tenantId)
        {
            var t = await _repo.GetByIdAsync(id, tenantId);
            if (t == null) return null;
            return new TimetableFormViewModel
            {
                TT_Id = t.TT_Id,
                TT_BranchId = t.TT_BranchId,
                TT_AcademicYearId = t.TT_AcademicYearId,
                TT_BatchId = t.TT_BatchId,
                TT_SubjectId = t.TT_SubjectId,
                TT_StaffId = t.TT_StaffId,
                TT_ClassroomId = t.TT_ClassroomId,
                TT_PeriodSlotId = t.TT_PeriodSlotId,
                TT_DayOfWeek = t.TT_DayOfWeek,
                TT_StartTime = t.TT_StartTime.ToString(@"hh\:mm"),
                TT_EndTime = t.TT_EndTime.ToString(@"hh\:mm"),
                TT_EffectiveFrom = t.TT_EffectiveFrom,
                TT_EffectiveTo = t.TT_EffectiveTo,
                TT_Remarks = t.TT_Remarks
            };
        }

        public async Task<ServiceResult> CreateAsync(TimetableFormViewModel model, Guid tenantId)
        {
            if (model == null) return ServiceResult.Fail("Form data is required.");
            if (model.TT_BranchId == Guid.Empty) return ServiceResult.Fail("Please select a Branch.");
            if (model.TT_BatchId == Guid.Empty) return ServiceResult.Fail("Please select a Batch.");
            if (model.TT_SubjectId == Guid.Empty) return ServiceResult.Fail("Please select a Subject.");
            if (model.TT_StaffId == Guid.Empty) return ServiceResult.Fail("Please select a Staff member.");
            if (model.TT_DayOfWeek < 1 || model.TT_DayOfWeek > 7) return ServiceResult.Fail("Please select a valid Day of Week (Monday to Sunday).");

            if (!TimeSpan.TryParse(model.TT_StartTime, out var start) || !TimeSpan.TryParse(model.TT_EndTime, out var end))
                return ServiceResult.Fail("Invalid time format.");

            if (end <= start)
                return ServiceResult.Fail("End time must be after start time.");

            if (model.TT_EffectiveFrom.HasValue && model.TT_EffectiveTo.HasValue && model.TT_EffectiveTo.Value < model.TT_EffectiveFrom.Value)
                return ServiceResult.Fail("Effective To date must be on or after Effective From date.");

            var conflict = await _repo.GetConflictReasonAsync(
                tenantId, model.TT_BatchId, model.TT_StaffId, model.TT_ClassroomId,
                model.TT_DayOfWeek, start, end, model.TT_EffectiveFrom, model.TT_EffectiveTo, null);
            if (!string.IsNullOrWhiteSpace(conflict))
                return ServiceResult.Fail(conflict);

            try
            {
                var entity = MapToEntity(model, tenantId, Guid.NewGuid(), start, end);
                var id = await _repo.CreateAsync(entity);
                return ServiceResult.Ok("Timetable entry created successfully.", id);
            }
            catch (SqlException)
            {
                return ServiceResult.Fail("Unable to save timetable entry due to a database rule. Please verify selected masters.");
            }
            catch (Exception)
            {
                return ServiceResult.Fail("Something went wrong while saving. Please try again.");
            }
        }

        public async Task<ServiceResult> UpdateAsync(TimetableFormViewModel model, Guid tenantId)
        {
            if (model == null || !model.TT_Id.HasValue) return ServiceResult.Fail("Timetable Id is required.");
            if (model.TT_BranchId == Guid.Empty) return ServiceResult.Fail("Please select a Branch.");
            if (model.TT_BatchId == Guid.Empty) return ServiceResult.Fail("Please select a Batch.");
            if (model.TT_SubjectId == Guid.Empty) return ServiceResult.Fail("Please select a Subject.");
            if (model.TT_StaffId == Guid.Empty) return ServiceResult.Fail("Please select a Staff member.");
            if (model.TT_DayOfWeek < 1 || model.TT_DayOfWeek > 7) return ServiceResult.Fail("Please select a valid Day of Week (Monday to Sunday).");

            if (!TimeSpan.TryParse(model.TT_StartTime, out var start) || !TimeSpan.TryParse(model.TT_EndTime, out var end))
                return ServiceResult.Fail("Invalid time format.");

            if (end <= start) return ServiceResult.Fail("End time must be after start time.");

            if (model.TT_EffectiveFrom.HasValue && model.TT_EffectiveTo.HasValue && model.TT_EffectiveTo.Value < model.TT_EffectiveFrom.Value)
                return ServiceResult.Fail("Effective To date must be on or after Effective From date.");

            var conflict = await _repo.GetConflictReasonAsync(
                tenantId, model.TT_BatchId, model.TT_StaffId, model.TT_ClassroomId,
                model.TT_DayOfWeek, start, end, model.TT_EffectiveFrom, model.TT_EffectiveTo, model.TT_Id);
            if (!string.IsNullOrWhiteSpace(conflict))
                return ServiceResult.Fail(conflict);

            try
            {
                var entity = MapToEntity(model, tenantId, model.TT_Id.Value, start, end);
                var success = await _repo.UpdateAsync(entity);
                return success ? ServiceResult.Ok("Timetable entry updated successfully.", model.TT_Id) : ServiceResult.Fail("Timetable record not found.");
            }
            catch (SqlException)
            {
                return ServiceResult.Fail("Unable to update timetable entry due to a database rule. Please verify selected masters.");
            }
            catch (Exception)
            {
                return ServiceResult.Fail("Something went wrong while saving. Please try again.");
            }
        }

        public async Task<ServiceResult> DeleteAsync(Guid id, Guid tenantId)
        {
            try
            {
                var success = await _repo.DeleteAsync(id, tenantId);
                return success ? ServiceResult.Ok("Timetable entry deleted.") : ServiceResult.Fail("Unable to delete timetable entry.");
            }
            catch (Exception ex)
            {
                return ServiceResult.Fail(ex.Message ?? "Failed to delete.");
            }
        }

        public async Task<bool> CheckConflictAsync(Guid tenantId, Guid batchId, int dayOfWeek, string startTime, string endTime, Guid? excludeId)
        {
            if (!TimeSpan.TryParse(startTime, out var start) || !TimeSpan.TryParse(endTime, out var end)) return false;
            return await _repo.HasConflictAsync(tenantId, batchId, dayOfWeek, start, end, excludeId);
        }

        public async Task<string?> CheckDetailedConflictAsync(
            Guid tenantId, Guid batchId, Guid staffId, Guid? classroomId,
            int dayOfWeek, string startTime, string endTime,
            DateTime? effectiveFrom, DateTime? effectiveTo, Guid? excludeId)
        {
            if (!TimeSpan.TryParse(startTime, out var start) || !TimeSpan.TryParse(endTime, out var end))
                return "Invalid start/end time format.";
            if (end <= start)
                return "End time must be after start time.";
            return await _repo.GetConflictReasonAsync(tenantId, batchId, staffId, classroomId, dayOfWeek, start, end, effectiveFrom, effectiveTo, excludeId);
        }

        private static Timetable MapToEntity(TimetableFormViewModel m, Guid tenantId, Guid id, TimeSpan start, TimeSpan end) => new()
        {
            TT_Id = id,
            TT_TenantId = tenantId,
            TT_BranchId = m.TT_BranchId,
            TT_AcademicYearId = m.TT_AcademicYearId,
            TT_BatchId = m.TT_BatchId,
            TT_SubjectId = m.TT_SubjectId,
            TT_StaffId = m.TT_StaffId,
            TT_ClassroomId = m.TT_ClassroomId,
            TT_PeriodSlotId = m.TT_PeriodSlotId,
            TT_DayOfWeek = m.TT_DayOfWeek,
            TT_StartTime = start,
            TT_EndTime = end,
            TT_EffectiveFrom = m.TT_EffectiveFrom,
            TT_EffectiveTo = m.TT_EffectiveTo,
            TT_IsActive = true,
            TT_Remarks = m.TT_Remarks
        };

        public void PopulateDropdowns(TimetableFormViewModel vm)
        {
            vm.BranchOptions = GetDropdownSelectList("Branch", vm.TT_BranchId != Guid.Empty ? vm.TT_BranchId.ToString() : null);
            vm.AcademicYearOptions = GetDropdownSelectList("AcademicYear", vm.TT_AcademicYearId?.ToString());
            vm.BatchOptions = GetDropdownSelectList("Batch", vm.TT_BatchId != Guid.Empty ? vm.TT_BatchId.ToString() : null);
            vm.SubjectOptions = GetDropdownSelectList("Subject", vm.TT_SubjectId != Guid.Empty ? vm.TT_SubjectId.ToString() : null);
            vm.StaffOptions = GetDropdownSelectList("Teacher", vm.TT_StaffId != Guid.Empty ? vm.TT_StaffId.ToString() : null);
            if (vm.StaffOptions.Count == 0)
                vm.StaffOptions = GetDropdownSelectList("Staff", vm.TT_StaffId != Guid.Empty ? vm.TT_StaffId.ToString() : null);
            vm.ClassroomOptions = GetDropdownSelectList("Classroom", vm.TT_ClassroomId.HasValue && vm.TT_ClassroomId != Guid.Empty ? vm.TT_ClassroomId.ToString() : null);
            vm.PeriodSlotOptions = GetDropdownSelectList("PeriodSlot", vm.TT_PeriodSlotId?.ToString());
            vm.DayOfWeekOptions = GetDropdownSelectList("DayOfWeek", vm.TT_DayOfWeek > 0 ? vm.TT_DayOfWeek.ToString() : "1");
            if (vm.DayOfWeekOptions.Count == 0)
                vm.DayOfWeekOptions = GetDayOfWeekSelectList(vm.TT_DayOfWeek);
        }

        private List<SelectListItem> GetDropdownSelectList(string entityType, string? selectedValue = null) =>
            MasterSelectListHelper.BuildSelectList(_dropdownService, _masterService, entityType, selectedValue, activeOnly: true);

        public static List<SelectListItem> GetDayOfWeekSelectList(int selected = 0)
        {
            var days = new[]
            {
                new { Id = 1, Name = "Monday" },
                new { Id = 2, Name = "Tuesday" },
                new { Id = 3, Name = "Wednesday" },
                new { Id = 4, Name = "Thursday" },
                new { Id = 5, Name = "Friday" },
                new { Id = 6, Name = "Saturday" },
                new { Id = 7, Name = "Sunday" }
            };
            return days.Select(d => new SelectListItem
            {
                Value = d.Id.ToString(),
                Text = d.Name,
                Selected = (selected == 0 && d.Id == 1) || d.Id == selected
            }).ToList();
        }

        public static string GetDayName(int dayOfWeek) => dayOfWeek switch
        {
            1 => "Monday",
            2 => "Tuesday",
            3 => "Wednesday",
            4 => "Thursday",
            5 => "Friday",
            6 => "Saturday",
            7 => "Sunday",
            _ => "-"
        };
    }
}
