using System;

namespace IMS.Models.Entities
{
    public class AdmissionApplication
    {
        public Guid AA_Id { get; set; }
        public Guid AA_TenantId { get; set; }
        public Guid AA_BranchId { get; set; }
        public string? AA_ApplicationNumber { get; set; }
        
        // Student Personal Details
        public string AA_FirstName { get; set; } = string.Empty;
        public string? AA_MiddleName { get; set; }
        public string AA_LastName { get; set; } = string.Empty;
        public DateTime? AA_DateOfBirth { get; set; }
        public string? AA_Gender { get; set; }
        public string? AA_BloodGroup { get; set; }
        public string? AA_Nationality { get; set; }
        public string? AA_Category { get; set; }
        public string? AA_Religion { get; set; }
        public string? AA_AadhaarNumber { get; set; }
        public string? AA_EmergencyContactName { get; set; }
        public string? AA_EmergencyContactPhone { get; set; }
        public string? AA_Email { get; set; }
        public string AA_Phone { get; set; } = string.Empty;

        // Parent / Guardian Details
        public string? AA_FatherName { get; set; }
        public string? AA_FatherPhone { get; set; }
        public string? AA_FatherOccupation { get; set; }
        public string? AA_FatherEmail { get; set; }

        public string? AA_MotherName { get; set; }
        public string? AA_MotherPhone { get; set; }
        public string? AA_MotherOccupation { get; set; }
        public string? AA_MotherEmail { get; set; }

        public string? AA_GuardianName { get; set; }
        public string? AA_GuardianPhone { get; set; }
        public string? AA_GuardianRelation { get; set; }
        public string? AA_GuardianEmail { get; set; }
        public string? AA_GuardianOccupation { get; set; }

        // Address Details
        public string? AA_AddressLine1 { get; set; }
        public string? AA_AddressLine2 { get; set; }
        public string? AA_City { get; set; }
        public string? AA_State { get; set; }
        public string? AA_PostalCode { get; set; }
        public string? AA_Country { get; set; }

        // Previous Academic Record
        public string? AA_PreviousSchool { get; set; }
        public string? AA_PreviousBoard { get; set; }
        public string? AA_PreviousGrade { get; set; }
        public string? AA_PreviousMarks { get; set; }
        public string? AA_TransferCertificateNumber { get; set; }

        // Academic Program Mapping
        public Guid? AA_ClassId { get; set; }
        public Guid? AA_CourseId { get; set; }
        public Guid AA_AcademicYearId { get; set; }

        // Application Workflow & Status
        public string? AA_Status { get; set; }
        public DateTime? AA_SubmittedAt { get; set; }
        public DateTime? AA_ReviewedAt { get; set; }
        public Guid? AA_ReviewedBy { get; set; }
        public string? AA_Notes { get; set; }

        // Document & Media Attachments
        public string? AA_StudentPhotoUrl { get; set; }
        public string? AA_BirthCertificateUrl { get; set; }
        public string? AA_TransferCertificateUrl { get; set; }
        public string? AA_MarksheetUrl { get; set; }
        public string? AA_NationalIdDocUrl { get; set; }

        // Health & Medical
        public string? AA_MedicalConditions { get; set; }

        // Transport & Facility Preferences
        public bool AA_RequiresTransport { get; set; }
        public string? AA_TransportPickupPoint { get; set; }
        public bool AA_RequiresHostel { get; set; }

        // Language & Sibling Preferences
        public string? AA_SecondLanguage { get; set; }
        public string? AA_MotherTongue { get; set; }
        public bool AA_HasSibling { get; set; }
        public string? AA_SiblingDetails { get; set; }

        // Financial & Conversion Bridge
        public Guid? AA_FeeStructureId { get; set; }
        public Guid? AA_AdmittedStudentId { get; set; }
        public Guid? AA_EnrollmentId { get; set; }

        // Extended Admission, Draft, Readmission, Address, Subjects, Documents & Fee Snapshot
        public string AA_AdmissionType { get; set; } = "New Admission";
        public Guid? AA_ExistingStudentId { get; set; }
        public bool AA_IsDraft { get; set; }
        public Guid? AA_SectionId { get; set; }
        public Guid? AA_BatchId { get; set; }
        public string? AA_Medium { get; set; }
        public string? AA_Stream { get; set; }
        public string? AA_ElectiveSubjects { get; set; }
        public DateTime? AA_TransferCertificateDate { get; set; }
        public bool AA_SameAsCurrentAddress { get; set; } = true;
        public string? AA_PermAddressLine1 { get; set; }
        public string? AA_PermAddressLine2 { get; set; }
        public string? AA_PermCity { get; set; }
        public string? AA_PermState { get; set; }
        public string? AA_PermPostalCode { get; set; }
        public string? AA_PermCountry { get; set; }
        public string? AA_DocumentVerificationJson { get; set; }
        public Guid? AA_DiscountId { get; set; }
        public decimal AA_GrossAmount { get; set; }
        public decimal AA_DiscountAmount { get; set; }
        public decimal AA_TaxAmount { get; set; }
        public decimal AA_LateFeeAmount { get; set; }
        public decimal AA_NetPayableAmount { get; set; }
        public decimal AA_AdmissionPayableAmount { get; set; }
        public string? AA_InstallmentPlan { get; set; }
        public string? AA_FeeOverrideReason { get; set; }
        public int? AA_WaitingListPosition { get; set; }
        public Guid? AA_WindowId { get; set; }
        public bool AA_WindowOverrideUsed { get; set; }
        public string? AA_WindowOverrideReason { get; set; }
        public Guid? AA_WindowOverrideBy { get; set; }
        public DateTime? AA_WindowOverrideAt { get; set; }

        public DateTime AA_CreatedAt { get; set; }
        public DateTime AA_UpdatedAt { get; set; }

        // Joined Display Properties
        public string? CourseName { get; set; }
        public string? AcademicYearName { get; set; }
        public string? ClassName { get; set; }
        public string? BranchName { get; set; }
        public string? BatchName { get; set; }
        public string? FeeStructureName { get; set; }
        public string? DiscountName { get; set; }
        public string? AdmittedStudentCode { get; set; }
        public string? AdmittedStudentAdmissionNumber { get; set; }
        public string? ExistingStudentAdmissionNumber { get; set; }
        public string? ExistingStudentCode { get; set; }
    }
}
