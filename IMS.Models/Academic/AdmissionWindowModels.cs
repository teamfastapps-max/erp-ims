using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Models.Academic
{
    public static class AdmissionWindowType
    {
        public const string New = "NEW";
        public const string Readmission = "READMISSION";

        public static string Normalize(string? admissionType)
        {
            if (!string.IsNullOrWhiteSpace(admissionType) &&
                admissionType.Trim().Contains("re", StringComparison.OrdinalIgnoreCase))
            {
                return Readmission;
            }
            return New;
        }

        public static string ToDisplayLabel(string? normalizedType)
            => string.Equals(normalizedType, Readmission, StringComparison.OrdinalIgnoreCase)
                ? "Re-admission"
                : "New Admission";
    }

    public enum AdmissionWindowLiveStatus
    {
        None = 0,
        Upcoming = 1,
        Open = 2,
        Closed = 3,
        Paused = 4,
        Inactive = 5
    }

    public class AdmissionWindow
    {
        public Guid AW_Id { get; set; }
        public Guid AW_TenantId { get; set; }
        public Guid AW_AcademicYearId { get; set; }
        public string AW_AdmissionType { get; set; } = AdmissionWindowType.New;
        public string AW_WindowName { get; set; } = "Regular Window";
        public DateTime AW_StartDate { get; set; }
        public DateTime AW_EndDate { get; set; }
        public bool AW_IsActive { get; set; } = true;
        public bool AW_IsPaused { get; set; }
        public string? AW_ClosedMessage { get; set; }
        public Guid? AW_CreatedBy { get; set; }
        public Guid? AW_UpdatedBy { get; set; }
        public DateTime AW_CreatedAt { get; set; }
        public DateTime AW_UpdatedAt { get; set; }
        public DateTime? AW_DeletedAt { get; set; }

        // Joined & computed properties
        public string AcademicYearName { get; set; } = "-";
        public DateTime? SessionStartDate { get; set; }
        public DateTime? SessionEndDate { get; set; }
        public int LinkedAdmissionsCount { get; set; }
    }

    public class AdmissionWindowFormModel
    {
        public Guid? AW_Id { get; set; }

        [Required(ErrorMessage = "Academic Session is required.")]
        public Guid AW_AcademicYearId { get; set; }

        [Required(ErrorMessage = "Admission Type is required.")]
        public string AW_AdmissionType { get; set; } = AdmissionWindowType.New;

        [Required(ErrorMessage = "Window Name is required.")]
        [StringLength(120)]
        public string AW_WindowName { get; set; } = "Round 1";

        [Required(ErrorMessage = "Start Date is required.")]
        [DataType(DataType.Date)]
        public DateTime? AW_StartDate { get; set; }

        [Required(ErrorMessage = "End Date is required.")]
        [DataType(DataType.Date)]
        public DateTime? AW_EndDate { get; set; }

        public bool AW_IsActive { get; set; } = true;
        public bool AW_IsPaused { get; set; }

        [StringLength(500)]
        public string? AW_ClosedMessage { get; set; }
    }

    public class AdmissionWindowPolicySettings
    {
        public string TimeZoneId { get; set; } = "Asia/Kolkata";
        public bool AdminOverrideEnabled { get; set; } = true;
        public int DraftGraceDays { get; set; }
    }

    public class AdmissionWindowUserContext
    {
        public Guid UserId { get; set; }
        public string? UserName { get; set; }
        public bool IsAdmin { get; set; }
        public bool HasOverridePermission { get; set; }
        public bool IsTeacherOrStudent { get; set; }
    }

    public class AdmissionWindowCheckResult
    {
        public bool Allowed { get; set; }
        public AdmissionWindowLiveStatus Status { get; set; } = AdmissionWindowLiveStatus.None;
        public string StatusBadgeText { get; set; } = "Closed";
        public string Reason { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string DateRangeDisplay { get; set; } = string.Empty;
        public int? DaysRemaining { get; set; }
        public int? DaysUntilOpen { get; set; }
        public AdmissionWindow? Window { get; set; }
        public AdmissionWindow? NextWindow { get; set; }
        public bool OverrideAvailable { get; set; }
        public bool OverrideUsed { get; set; }
        public string AcademicYearName { get; set; } = string.Empty;
        public string AdmissionType { get; set; } = AdmissionWindowType.New;
        public string TimeZoneId { get; set; } = "Asia/Kolkata";
        public DateTime CheckedLocalTime { get; set; }
    }

    public class AdmissionWindowOverrideLog
    {
        public Guid AWO_Id { get; set; }
        public Guid AWO_TenantId { get; set; }
        public Guid AWO_AcademicYearId { get; set; }
        public Guid? AWO_WindowId { get; set; }
        public string AWO_AdmissionType { get; set; } = AdmissionWindowType.New;
        public Guid? AWO_ApplicationId { get; set; }
        public Guid? AWO_EnrollmentId { get; set; }
        public Guid? AWO_StudentId { get; set; }
        public string? AWO_ApplicantName { get; set; }
        public string AWO_ActionSource { get; set; } = string.Empty;
        public string AWO_OverrideReason { get; set; } = string.Empty;
        public Guid? AWO_OverriddenBy { get; set; }
        public string? AWO_OverriddenByName { get; set; }
        public DateTime AWO_OverriddenAtUtc { get; set; }
        public string AWO_TimeZoneId { get; set; } = "Asia/Kolkata";

        public string AcademicYearName { get; set; } = "-";
        public string? ApplicationNumber { get; set; }
        public string? WindowName { get; set; }
    }

    public class AdmissionWindowListItemViewModel
    {
        public AdmissionWindow Window { get; set; } = new();
        public AdmissionWindowLiveStatus LiveStatus { get; set; }
        public string StatusBadgeText { get; set; } = "Closed";
        public int? DaysRemaining { get; set; }
        public int? DaysUntilOpen { get; set; }
        public bool OutsideSessionWarning { get; set; }
    }

    public class AdmissionWindowIndexViewModel
    {
        public Guid? AcademicYearFilter { get; set; }
        public string? AdmissionTypeFilter { get; set; }
        public AdmissionWindowPolicySettings Policy { get; set; } = new();
        public List<AdmissionWindowListItemViewModel> Windows { get; set; } = new();
        public List<SelectListItem> AcademicYearOptions { get; set; } = new();
        public List<SelectListItem> AdmissionTypeOptions { get; set; } = new()
        {
            new() { Value = AdmissionWindowType.New, Text = "New Admission" },
            new() { Value = AdmissionWindowType.Readmission, Text = "Re-admission" }
        };
        public string CurrentLocalTimeDisplay { get; set; } = string.Empty;
    }

    public class AdmissionWindowOverridesReportViewModel
    {
        public Guid? AcademicYearFilter { get; set; }
        public string? AdmissionTypeFilter { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public List<AdmissionWindowOverrideLog> Overrides { get; set; } = new();
        public List<SelectListItem> AcademicYearOptions { get; set; } = new();
    }

    public class AdmissionDashboardSummaryViewModel
    {
        public string TimeZoneId { get; set; } = "Asia/Kolkata";
        public DateTime LocalNow { get; set; }
        public int OpenWindowsCount { get; set; }
        public int ClosingWithin7DaysCount { get; set; }
        public int OverrideAdmissionsCount { get; set; }
        public List<AdmissionWindowListItemViewModel> ActiveWindows { get; set; } = new();
        public List<AdmissionWindowListItemViewModel> ClosingSoonWindows { get; set; } = new();
    }
}
