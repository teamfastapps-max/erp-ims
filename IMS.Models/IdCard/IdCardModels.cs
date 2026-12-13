using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Models.IdCard
{
    public static class IdCardCardTypes
    {
        public const string Student = "STUDENT";
        public const string Staff = "STAFF";
    }

    public static class IdCardPaperLayouts
    {
        public const string SingleCr80 = "SINGLE_CR80";
        public const string A4EightUp = "A4_8UP";
        public const string A4TenUp = "A4_10UP";
    }

    public static class IdCardSides
    {
        public const string Front = "front";
        public const string Back = "back";
        public const string Both = "both";
    }

    public static class IdCardReasons
    {
        public const string New = "new";
        public const string Lost = "lost";
        public const string Damaged = "damaged";
        public const string Correction = "correction";

        public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
        {
            New, Lost, Damaged, Correction
        };
    }

    public class IdCardFieldSpec
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public bool Visible { get; set; } = true;
        public bool Bold { get; set; }
        public double FontSize { get; set; } = 7.5;
        public string? Color { get; set; }
        public double? XMm { get; set; }
        public double? YMm { get; set; }
    }

    public class IdCardLayoutSideSpec
    {
        public string HeaderBg { get; set; } = "#0F2A4A";
        public string AccentColor { get; set; } = "#2563EB";
        public string BodyBg { get; set; } = "#FFFFFF";
        public string TextColor { get; set; } = "#0F172A";
        public string MutedColor { get; set; } = "#475569";
        public string TitleText { get; set; } = "IDENTITY CARD";
        public string FooterNote { get; set; } = "If found, please return to the School Office.";
        public string FontFamily { get; set; } = "Nirmala UI";
        public bool ShowHeader { get; set; } = true;
        public bool ShowLogo { get; set; } = true;
        public bool ShowPhoto { get; set; } = true;
        public bool ShowQr { get; set; }
        public bool ShowSignature { get; set; }
        public List<IdCardFieldSpec> Fields { get; set; } = new();
    }

    public class IdCardTemplate
    {
        public Guid ICT_Id { get; set; }
        public Guid ICT_TenantId { get; set; }
        public string ICT_Name { get; set; } = string.Empty;
        public string ICT_CardType { get; set; } = IdCardCardTypes.Student;
        public string ICT_Orientation { get; set; } = "Landscape";
        public decimal ICT_WidthMm { get; set; } = 85.60m;
        public decimal ICT_HeightMm { get; set; } = 54.00m;
        public string ICT_FrontLayoutJson { get; set; } = "{}";
        public string? ICT_BackLayoutJson { get; set; }
        public string? ICT_FrontBgUrl { get; set; }
        public string? ICT_BackBgUrl { get; set; }
        public string? ICT_LogoUrl { get; set; }
        public string? ICT_SignatureUrl { get; set; }
        public bool ICT_IsDefault { get; set; }
        public bool ICT_IsActive { get; set; } = true;
        public Guid? ICT_CreatedBy { get; set; }
        public Guid? ICT_UpdatedBy { get; set; }
        public DateTime ICT_CreatedAt { get; set; }
        public DateTime ICT_UpdatedAt { get; set; }
    }

    public class IdCardTemplateSaveRequest
    {
        public Guid? ICT_Id { get; set; }
        public string ICT_Name { get; set; } = string.Empty;
        public string ICT_CardType { get; set; } = IdCardCardTypes.Student;
        public string ICT_Orientation { get; set; } = "Landscape";
        public decimal ICT_WidthMm { get; set; } = 85.60m;
        public decimal ICT_HeightMm { get; set; } = 54.00m;
        public string ICT_FrontLayoutJson { get; set; } = "{}";
        public string? ICT_BackLayoutJson { get; set; }
        public string? ICT_FrontBgUrl { get; set; }
        public string? ICT_BackBgUrl { get; set; }
        public string? ICT_LogoUrl { get; set; }
        public string? ICT_SignatureUrl { get; set; }
        public bool ICT_IsDefault { get; set; }
        public bool ICT_IsActive { get; set; } = true;
    }

    public class IdCardSchoolProfile
    {
        public Guid TenantId { get; set; }
        public string SchoolName { get; set; } = "Vidyasagar Memorial High School";
        public string? BranchName { get; set; }
        public string? Address { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Website { get; set; }
        public string? LogoUrl { get; set; }
        public string? SignatureUrl { get; set; }
        public string? Motto { get; set; }
    }

    public class IdCardPersonRow
    {
        public Guid PersonId { get; set; }
        public string PersonSource { get; set; } = "Student"; // Student | Staff | Teacher
        public string CardType { get; set; } = IdCardCardTypes.Student;
        public string FullName { get; set; } = string.Empty;
        public string PrimaryCode { get; set; } = string.Empty; // AdmissionNumber or EmployeeCode
        public string? StudentCode { get; set; }
        public string? RollNumber { get; set; }
        public Guid? AcademicYearId { get; set; }
        public string? SessionName { get; set; }
        public DateTime? SessionEndDate { get; set; }
        public Guid? CourseId { get; set; }
        public string? ClassName { get; set; }
        public Guid? BatchId { get; set; }
        public string? SectionName { get; set; }
        public string? StreamName { get; set; }
        public Guid? TransportRouteId { get; set; }
        public string? TransportRouteName { get; set; }
        public string? DepartmentName { get; set; }
        public string? DesignationName { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public DateTime? JoiningDate { get; set; }
        public string? Gender { get; set; }
        public string? BloodGroup { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
        public string? GuardianName { get; set; }
        public string? EmergencyContact { get; set; }
        public string? PhotoUrl { get; set; }
        public string Status { get; set; } = "Active";
        public bool HasActiveEnrollment { get; set; }
        public int PriorPrintCount { get; set; }
        public DateTime? LastPrintedAt { get; set; }
        public DateTime? LastValidUntil { get; set; }
        public string? LastCardNumber { get; set; }
        public string? LastCardStatus { get; set; }

        public bool IsPhotoMissing => string.IsNullOrWhiteSpace(PhotoUrl);
        public bool IsCardExpired => LastValidUntil.HasValue && LastValidUntil.Value.Date < DateTime.UtcNow.Date;
        public bool HasMissingRequiredField =>
            CardType == IdCardCardTypes.Student
                ? string.IsNullOrWhiteSpace(BloodGroup) || string.IsNullOrWhiteSpace(GuardianName) || string.IsNullOrWhiteSpace(EmergencyContact)
                : string.IsNullOrWhiteSpace(DesignationName) || string.IsNullOrWhiteSpace(Phone);
        public bool HasWarning => IsPhotoMissing || HasMissingRequiredField || IsCardExpired;
    }

    public class IdCardSelectionFilter
    {
        public string CardType { get; set; } = IdCardCardTypes.Student;
        public Guid? AcademicYearId { get; set; }
        public Guid? CourseId { get; set; }
        public Guid? BatchId { get; set; }
        public string? SectionName { get; set; }
        public string? StreamName { get; set; }
        public Guid? TransportRouteId { get; set; }
        public string? DepartmentName { get; set; }
        public string? Gender { get; set; }
        public string StatusFilter { get; set; } = "Active"; // Active | Inactive | All
        public bool OnlyPhotoMissing { get; set; }
        public bool OnlyNeverPrinted { get; set; }
        public bool OnlyPrintedBefore { get; set; }
        public string? Search { get; set; }
    }

    public class IdCardBatchGenerateRequest
    {
        public string CardType { get; set; } = IdCardCardTypes.Student;
        public Guid TemplateId { get; set; }
        public Guid? AcademicYearId { get; set; }
        public List<Guid> PersonIds { get; set; } = new();
        public string SideMode { get; set; } = IdCardSides.Both; // front | back | both
        public string PaperLayout { get; set; } = IdCardPaperLayouts.A4TenUp; // SINGLE_CR80 | A4_8UP | A4_10UP
        public bool IncludeCropMarks { get; set; } = true;
        public decimal BleedMm { get; set; } = 2.0m;
        public string Reason { get; set; } = IdCardReasons.New;
        public string? ReasonRemarks { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? ValidUntilOverride { get; set; }
        public bool SkipMissingPhoto { get; set; }
        public bool ConfirmMissingPhoto { get; set; }
        public bool ConfirmReprint { get; set; }
        public bool ApplyReprintFee { get; set; } = true;
        public string? FiltersSummaryJson { get; set; }
    }

    public class IdCardGenerateResult
    {
        public bool Success { get; set; }
        public bool RequiresConfirmation { get; set; }
        public string AlertType { get; set; } = "success"; // success | warning | error
        public string Message { get; set; } = string.Empty;
        public int StatusCode { get; set; } = 200;
        public Guid? BatchId { get; set; }
        public string? BatchCode { get; set; }
        public bool IsQueued { get; set; }
        public int GeneratedCount { get; set; }
        public int SkippedCount { get; set; }
        public int MissingPhotoCount { get; set; }
        public int ReprintCount { get; set; }
        public int ReprintFeeInvoicesCreated { get; set; }
        public string? DownloadTokenUrl { get; set; }
        public byte[]? InlinePdfBytes { get; set; }
    }

    public class IdCardPrintLog
    {
        public Guid ICPL_Id { get; set; }
        public Guid ICPL_TenantId { get; set; }
        public string ICPL_BatchCode { get; set; } = string.Empty;
        public string ICPL_CardType { get; set; } = IdCardCardTypes.Student;
        public Guid ICPL_TemplateId { get; set; }
        public string? TemplateName { get; set; }
        public Guid? ICPL_AcademicYearId { get; set; }
        public string? AcademicYearName { get; set; }
        public Guid? ICPL_PrintedBy { get; set; }
        public string? ICPL_PrintedByName { get; set; }
        public DateTime ICPL_PrintedAt { get; set; }
        public int ICPL_RequestedCount { get; set; }
        public int ICPL_ProcessedCount { get; set; }
        public int ICPL_SkippedCount { get; set; }
        public string? ICPL_FiltersJson { get; set; }
        public string? ICPL_OptionsJson { get; set; }
        public string? ICPL_OutputFilePath { get; set; }
        public string? ICPL_OutputMimeType { get; set; }
        public string ICPL_Status { get; set; } = "Pending";
        public string? ICPL_ErrorMessage { get; set; }
        public DateTime? ICPL_CompletedAt { get; set; }
    }

    public class IdCardPrintRecord
    {
        public Guid ICP_Id { get; set; }
        public Guid ICP_TenantId { get; set; }
        public Guid ICP_BatchId { get; set; }
        public string? BatchCode { get; set; }
        public string ICP_CardType { get; set; } = IdCardCardTypes.Student;
        public Guid ICP_PersonId { get; set; }
        public string ICP_PersonSource { get; set; } = "Student";
        public string? PersonName { get; set; }
        public string? PersonCode { get; set; }
        public string? ClassOrDept { get; set; }
        public Guid? ICP_AcademicYearId { get; set; }
        public string? SessionName { get; set; }
        public string ICP_CardNumber { get; set; } = string.Empty;
        public string ICP_VerifyToken { get; set; } = string.Empty;
        public DateTime ICP_IssueDate { get; set; }
        public DateTime ICP_ValidUntil { get; set; }
        public int ICP_ReprintCount { get; set; }
        public string ICP_Reason { get; set; } = IdCardReasons.New;
        public string? ICP_ReasonRemarks { get; set; }
        public Guid? ICP_FeeInvoiceId { get; set; }
        public string ICP_Status { get; set; } = "Generated";
        public string? ICP_CancelReason { get; set; }
        public DateTime? ICP_CancelledAt { get; set; }
        public string? ICP_SnapshotJson { get; set; }
        public DateTime ICP_CreatedAt { get; set; }
    }

    public class IdCardVerifyResult
    {
        public bool Found { get; set; }
        public bool IsValid { get; set; }
        public string StatusLabel { get; set; } = "INVALID"; // VALID | EXPIRED | CANCELLED | INVALID
        public string CardType { get; set; } = string.Empty;
        public string CardNumber { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? ClassOrDesignation { get; set; }
        public string? SessionName { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? ValidUntil { get; set; }
        public string? SchoolName { get; set; }
        public string? CancelReason { get; set; }
    }

    public class IdCardHistoryFilter
    {
        public string? CardType { get; set; }
        public Guid? AcademicYearId { get; set; }
        public string? Status { get; set; }
        public string? Search { get; set; }
    }

    public class IdCardUserContext
    {
        public Guid UserId { get; set; }
        public string? UserName { get; set; }
        public bool IsAdmin { get; set; }
        public bool CanManageTemplates { get; set; }
        public bool CanPrint { get; set; }
        public bool CanReprint { get; set; }
        public bool CanViewHistory { get; set; }
        public bool IsTeacher { get; set; }
        public bool IsStudentOrGuardian { get; set; }
        public Guid? TeacherId { get; set; }
        public HashSet<Guid> AssignedClassTeacherBatchIds { get; set; } = new();
    }

    public class IdCardIndexPageViewModel
    {
        public string CardType { get; set; } = IdCardCardTypes.Student;
        public Guid? SelectedAcademicYearId { get; set; }
        public bool StudentPortalEnabled { get; set; }
        public List<SelectListItem> SessionOptions { get; set; } = new();
        public List<SelectListItem> ClassOptions { get; set; } = new();
        public List<SelectListItem> BatchSectionOptions { get; set; } = new();
        public List<SelectListItem> StreamOptions { get; set; } = new();
        public List<SelectListItem> TransportRouteOptions { get; set; } = new();
        public List<SelectListItem> DepartmentOptions { get; set; } = new();
        public List<IdCardTemplate> Templates { get; set; } = new();
        public IdCardUserContext UserContext { get; set; } = new();
    }
}
