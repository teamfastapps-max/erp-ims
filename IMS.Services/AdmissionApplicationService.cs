using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Helpers.Constants;
using IMS.Models.Academic;
using IMS.Models.Entities;
using IMS.Models.ViewModels;
using IMS.Services.Admission;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace IMS.Services
{
    public class AdmissionApplicationService : IAdmissionApplicationService
    {
        private readonly IAdmissionApplicationDAL _repo;
        private readonly IMasterService _masterService;
        private readonly IStudentService _studentService;
        private readonly IEnrollmentDAL _enrollmentDAL;
        private readonly IStudentDAL _studentDAL;
        private readonly IEmailService _emailService;
        private readonly INotificationConfigDAL _configDAL;
        private readonly IFeeStructureDAL _feeStructureDAL;
        private readonly IFeeStructureItemDAL _feeStructureItemDAL;
        private readonly IFeeInvoiceDAL _feeInvoiceDAL;
        private readonly IPaymentDAL _paymentDAL;
        private readonly IAdmissionWindowService? _windowService;
        private readonly ILogger<AdmissionApplicationService> _logger;
        private readonly string _webhookSecret;

        public AdmissionApplicationService(
            IAdmissionApplicationDAL repo,
            IMasterService masterService,
            IStudentService studentService,
            IEnrollmentDAL enrollmentDAL,
            IStudentDAL studentDAL,
            IEmailService emailService,
            INotificationConfigDAL configDAL,
            IFeeStructureDAL feeStructureDAL,
            IFeeStructureItemDAL feeStructureItemDAL,
            IFeeInvoiceDAL feeInvoiceDAL,
            IPaymentDAL paymentDAL,
            ILogger<AdmissionApplicationService> logger,
            IConfiguration? configuration = null,
            IAdmissionWindowService? windowService = null)
        {
            _repo = repo;
            _masterService = masterService;
            _studentService = studentService;
            _enrollmentDAL = enrollmentDAL;
            _studentDAL = studentDAL;
            _emailService = emailService;
            _configDAL = configDAL;
            _feeStructureDAL = feeStructureDAL;
            _feeStructureItemDAL = feeStructureItemDAL;
            _feeInvoiceDAL = feeInvoiceDAL;
            _paymentDAL = paymentDAL;
            _logger = logger;
            _webhookSecret = configuration?["PaymentGateway:WebhookSecret"] ?? "IMS-ADMISSION-GATEWAY-SECRET-2026";
            _windowService = windowService;
        }

        private static int GetStatusSortOrder(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return 1;
            return status.Trim().ToUpperInvariant() switch
            {
                "DRAFT" => 0,
                "SUBMITTED" => 1,
                "UNDER_REVIEW" or "UNDER REVIEW" or "UNDERREVIEW" => 2,
                "WAITLISTED" or "WAITLIST" => 3,
                "APPROVED" => 4,
                "REJECTED" => 5,
                "CANCELLED" => 6,
                "ENROLLED" => 7,
                _ => 8
            };
        }

        public async Task<AdmissionApplicationIndexViewModel> GetListAsync(
            Guid tenantId, string? searchTerm, Guid? branchId, Guid? classId,
            Guid? courseId, Guid? academicYearId, string? status, int page, int pageSize,
            string? admissionType = null)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            page = page < 1 ? 1 : page;
            var (items, totalCount) = await _repo.GetPagedAsync(tenantId, searchTerm, branchId, classId, courseId, academicYearId, status, page, pageSize, admissionType);

            if (items != null && items.Count > 1)
            {
                items = items
                    .OrderBy(a => GetStatusSortOrder(a.AA_Status))
                    .ThenByDescending(a => a.AA_SubmittedAt ?? a.AA_CreatedAt)
                    .ToList();
            }

            return new AdmissionApplicationIndexViewModel
            {
                SearchTerm = searchTerm,
                BranchFilter = branchId,
                ClassFilter = classId,
                CourseFilter = courseId,
                AcademicYearFilter = academicYearId,
                StatusFilter = status,
                AdmissionTypeFilter = admissionType,
                PageNumber = page,
                PageSize = pageSize,
                TotalCount = totalCount,
                BranchOptions = HardcodedMasterData.GetBranchSelectList(branchId),
                ClassOptions = HardcodedMasterData.GetClassSelectList(classId),
                CourseOptions = GetMasterSelectList("Course", courseId?.ToString()),
                AcademicYearOptions = GetMasterSelectList("AcademicYear", academicYearId?.ToString()),
                StatusOptions = GetStatusSelectList(status),
                AdmissionTypeOptions = GetAdmissionTypeSelectList(admissionType),
                Applications = (items ?? new List<AdmissionApplication>()).ConvertAll(a => new AdmissionApplicationListItemViewModel
                {
                    AA_Id = a.AA_Id,
                    AA_ApplicationNumber = a.AA_ApplicationNumber ?? "-",
                    AA_FirstName = a.AA_FirstName,
                    AA_MiddleName = a.AA_MiddleName,
                    AA_LastName = a.AA_LastName,
                    AA_Gender = a.AA_Gender ?? "-",
                    AA_Phone = a.AA_Phone,
                    AA_Email = a.AA_Email ?? "-",
                    AA_FatherName = a.AA_FatherName,
                    AA_MotherName = a.AA_MotherName,
                    AA_GuardianName = a.AA_GuardianName,
                    AA_StudentPhotoUrl = a.AA_StudentPhotoUrl,
                    AA_RequiresTransport = a.AA_RequiresTransport,
                    AA_RequiresHostel = a.AA_RequiresHostel,
                    AA_AdmissionType = a.AA_AdmissionType ?? "New Admission",
                    AA_IsDraft = a.AA_IsDraft,
                    AA_WaitingListPosition = a.AA_WaitingListPosition,
                    BranchName = a.BranchName ?? "-",
                    ClassName = !string.IsNullOrEmpty(a.ClassName) ? a.ClassName : HardcodedMasterData.GetClassName(a.AA_ClassId),
                    CourseName = a.CourseName ?? "-",
                    BatchName = a.BatchName,
                    AcademicYearName = a.AcademicYearName ?? "-",
                    AA_SubmittedAt = a.AA_SubmittedAt,
                    AA_Status = a.AA_Status ?? "Submitted",
                    AA_AdmittedStudentId = a.AA_AdmittedStudentId,
                    AdmittedStudentCode = a.AdmittedStudentCode,
                    AA_NetPayableAmount = a.AA_NetPayableAmount
                })
            };
        }

        public async Task<List<FeeStructureItemSummaryViewModel>> GetFeeStructureItemsAsync(Guid feeStructureId)
        {
            var list = new List<FeeStructureItemSummaryViewModel>();
            if (feeStructureId == Guid.Empty) return list;

            try
            {
                var items = await _feeStructureItemDAL.GetByFeeStructureIdAsync(feeStructureId);
                if (items != null)
                {
                    foreach (var it in items)
                    {
                        list.Add(new FeeStructureItemSummaryViewModel
                        {
                            FSI_Id = it.FSI_Id,
                            FeeCategoryName = !string.IsNullOrWhiteSpace(it.FeeCategoryName) ? it.FeeCategoryName : "Fee Component",
                            Amount = it.FSI_Amount,
                            IsMandatory = it.FSI_IsMandatory,
                            DueDays = it.FSI_DueDays
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not fetch fee structure items for {FsId}", feeStructureId);
            }

            return list;
        }

        public async Task<AdmissionApplicationDetailsViewModel?> GetDetailsAsync(Guid id, Guid tenantId)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var a = await _repo.GetByIdAsync(id, tenantId);
            if (a == null) return null;
            return await BuildDetailsViewModelAsync(a, tenantId);
        }

        public async Task<AdmissionApplicationDetailsViewModel?> GetDetailsByNumberAsync(string applicationNumber, string? phone = null)
        {
            if (string.IsNullOrWhiteSpace(applicationNumber)) return null;
            var a = await _repo.GetByApplicationNumberAsync(applicationNumber, phone);
            if (a == null) return null;
            return await BuildDetailsViewModelAsync(a, a.AA_TenantId);
        }

        private async Task<AdmissionApplicationDetailsViewModel> BuildDetailsViewModelAsync(AdmissionApplication a, Guid tenantId)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var admissionType = AdmissionFeeCalculator.NormalizeAdmissionType(a.AA_AdmissionType);

            var feeBreakdown = await CalculateAdmissionFeeAsync(
                tenantId, a.AA_Id, a.AA_FeeStructureId, a.AA_AcademicYearId, a.AA_CourseId, a.AA_BatchId,
                a.AA_DiscountId, admissionType, a.AA_RequiresTransport, a.AA_RequiresHostel, a.AA_InstallmentPlan);

            string? feeStructureName = feeBreakdown?.FeeStructureName ?? a.FeeStructureName;
            var feeItems = new List<FeeStructureItemSummaryViewModel>();
            if (feeBreakdown != null)
            {
                feeItems = feeBreakdown.Lines.Select(l => new FeeStructureItemSummaryViewModel
                {
                    FSI_FeeCategoryId = l.FeeCategoryId,
                    FeeHeadName = l.FeeHeadName,
                    Amount = l.NetAmount,
                    GrossAmount = l.GrossAmount,
                    DiscountAmount = l.DiscountAmount,
                    TaxAmount = l.TaxAmount,
                    IsMandatory = l.IsMandatory,
                    IsAdmissionTime = l.IsAdmissionTime,
                    InstallmentNo = l.InstallmentNo,
                    DueDays = l.DueDays
                }).ToList();
            }

            BatchCapacityInfo? batchCap = null;
            if (a.AA_BatchId.HasValue && a.AA_BatchId.Value != Guid.Empty)
                batchCap = await _repo.GetBatchCapacityInfoAsync(a.AA_BatchId.Value, tenantId);

            decimal? prevDues = null;
            if (a.AA_ExistingStudentId.HasValue && a.AA_ExistingStudentId.Value != Guid.Empty)
                prevDues = await _repo.GetStudentPendingDuesAsync(a.AA_ExistingStudentId.Value, tenantId);

            var reviewDate = a.AA_ReviewedAt ?? a.AA_UpdatedAt;
            var vm = new AdmissionApplicationDetailsViewModel
            {
                AA_Id = a.AA_Id,
                AA_TenantId = a.AA_TenantId,
                AA_BranchId = a.AA_BranchId,
                AA_ApplicationNumber = a.AA_ApplicationNumber ?? "-",
                AA_AdmissionType = admissionType,
                AA_ExistingStudentId = a.AA_ExistingStudentId,
                AA_IsDraft = a.AA_IsDraft,
                ExistingStudentPendingDues = prevDues,

                AA_FirstName = a.AA_FirstName,
                AA_MiddleName = a.AA_MiddleName,
                AA_LastName = a.AA_LastName,
                AA_DateOfBirth = a.AA_DateOfBirth,
                AA_Gender = a.AA_Gender,
                AA_BloodGroup = a.AA_BloodGroup,
                AA_Nationality = a.AA_Nationality,
                AA_Category = a.AA_Category,
                AA_Religion = a.AA_Religion,
                AA_AadhaarNumber = a.AA_AadhaarNumber,
                AA_EmergencyContactName = a.AA_EmergencyContactName,
                AA_EmergencyContactPhone = a.AA_EmergencyContactPhone,
                AA_Email = a.AA_Email,
                AA_Phone = a.AA_Phone,

                AA_FatherName = a.AA_FatherName,
                AA_FatherPhone = a.AA_FatherPhone,
                AA_FatherOccupation = a.AA_FatherOccupation,
                AA_FatherEmail = a.AA_FatherEmail,

                AA_MotherName = a.AA_MotherName,
                AA_MotherPhone = a.AA_MotherPhone,
                AA_MotherOccupation = a.AA_MotherOccupation,
                AA_MotherEmail = a.AA_MotherEmail,

                AA_GuardianName = a.AA_GuardianName,
                AA_GuardianPhone = a.AA_GuardianPhone,
                AA_GuardianRelation = a.AA_GuardianRelation,
                AA_GuardianEmail = a.AA_GuardianEmail,
                AA_GuardianOccupation = a.AA_GuardianOccupation,

                AA_AddressLine1 = a.AA_AddressLine1,
                AA_AddressLine2 = a.AA_AddressLine2,
                AA_City = a.AA_City,
                AA_State = a.AA_State,
                AA_PostalCode = a.AA_PostalCode,
                AA_Country = a.AA_Country,
                AA_SameAsCurrentAddress = a.AA_SameAsCurrentAddress,
                AA_PermAddressLine1 = a.AA_PermAddressLine1,
                AA_PermAddressLine2 = a.AA_PermAddressLine2,
                AA_PermCity = a.AA_PermCity,
                AA_PermState = a.AA_PermState,
                AA_PermPostalCode = a.AA_PermPostalCode,
                AA_PermCountry = a.AA_PermCountry,

                AA_PreviousSchool = a.AA_PreviousSchool,
                AA_PreviousBoard = a.AA_PreviousBoard,
                AA_PreviousGrade = a.AA_PreviousGrade,
                AA_PreviousMarks = a.AA_PreviousMarks,
                AA_TransferCertificateNumber = a.AA_TransferCertificateNumber,
                AA_TransferCertificateDate = a.AA_TransferCertificateDate,

                AA_ClassId = a.AA_ClassId,
                AA_CourseId = a.AA_CourseId,
                AA_AcademicYearId = a.AA_AcademicYearId,
                AA_SectionId = a.AA_SectionId,
                AA_BatchId = a.AA_BatchId,
                AA_Medium = a.AA_Medium,
                AA_Stream = a.AA_Stream,
                AA_ElectiveSubjects = a.AA_ElectiveSubjects,

                BranchName = a.BranchName ?? "-",
                ClassName = !string.IsNullOrEmpty(a.ClassName) ? a.ClassName : HardcodedMasterData.GetClassName(a.AA_ClassId),
                CourseName = a.CourseName ?? "-",
                BatchName = a.BatchName ?? batchCap?.BatchName,
                BatchCapacity = batchCap?.Capacity,
                BatchSeatsAvailable = batchCap?.AvailableSeats,
                AcademicYearName = a.AcademicYearName ?? "-",

                AA_StudentPhotoUrl = a.AA_StudentPhotoUrl,
                AA_BirthCertificateUrl = a.AA_BirthCertificateUrl,
                AA_TransferCertificateUrl = a.AA_TransferCertificateUrl,
                AA_MarksheetUrl = a.AA_MarksheetUrl,
                AA_NationalIdDocUrl = a.AA_NationalIdDocUrl,
                DocumentVerifications = BuildDocumentChecklist(a),

                AA_MedicalConditions = a.AA_MedicalConditions,
                AA_RequiresTransport = a.AA_RequiresTransport,
                AA_TransportPickupPoint = a.AA_TransportPickupPoint,
                AA_RequiresHostel = a.AA_RequiresHostel,

                AA_SecondLanguage = a.AA_SecondLanguage,
                AA_MotherTongue = a.AA_MotherTongue,
                AA_HasSibling = a.AA_HasSibling,
                AA_SiblingDetails = a.AA_SiblingDetails,

                AA_FeeStructureId = feeBreakdown?.FeeStructureId ?? a.AA_FeeStructureId,
                AA_DiscountId = a.AA_DiscountId,
                DiscountName = feeBreakdown?.DiscountName ?? a.DiscountName,
                FeeStructureName = feeStructureName ?? "-",
                FeeStructureItems = feeItems,
                FeeBreakdown = feeBreakdown,
                GrossFeeAmount = feeBreakdown?.GrossAmount ?? a.AA_GrossAmount,
                DiscountAmount = feeBreakdown?.DiscountAmount ?? a.AA_DiscountAmount,
                TaxAmount = feeBreakdown?.TaxAmount ?? a.AA_TaxAmount,
                LateFeeAmount = feeBreakdown?.LateFeeAmount ?? a.AA_LateFeeAmount,
                TotalFeeAmount = feeBreakdown?.NetTotalAmount ?? a.AA_NetPayableAmount,
                AdmissionPayableAmount = feeBreakdown?.AdmissionTimePayable ?? a.AA_AdmissionPayableAmount,
                AA_InstallmentPlan = a.AA_InstallmentPlan ?? "Full",
                ContactStartDate = reviewDate.Date,
                ContactEndDate = reviewDate.Date.AddDays(14),

                AA_Status = a.AA_Status ?? "Submitted",
                AA_WaitingListPosition = a.AA_WaitingListPosition,
                AA_SubmittedAt = a.AA_SubmittedAt,
                AA_ReviewedAt = a.AA_ReviewedAt,
                AA_ReviewedBy = a.AA_ReviewedBy,
                AA_Notes = a.AA_Notes,

                AA_AdmittedStudentId = a.AA_AdmittedStudentId,
                AA_EnrollmentId = a.AA_EnrollmentId,
                AdmittedStudentCode = a.AdmittedStudentCode,
                AdmittedStudentAdmissionNumber = a.AdmittedStudentAdmissionNumber,
                AA_WindowId = a.AA_WindowId,
                AA_WindowOverrideUsed = a.AA_WindowOverrideUsed,
                AA_WindowOverrideReason = a.AA_WindowOverrideReason,
                DiscountOptions = await GetActiveDiscountOptionsAsync(tenantId),
                PaymentMethodOptions = await GetActivePaymentMethodOptionsAsync(tenantId)
            };

            return vm;
        }

        public async Task<AdmissionApplicationFormViewModel?> GetForEditAsync(Guid id, Guid tenantId)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var a = await _repo.GetByIdAsync(id, tenantId);
            if (a == null) return null;

            var vm = new AdmissionApplicationFormViewModel
            {
                AA_Id = a.AA_Id,
                AA_BranchId = a.AA_BranchId,
                AA_ApplicationNumber = a.AA_ApplicationNumber,
                AA_AdmissionType = a.AA_AdmissionType ?? "New Admission",
                AA_ExistingStudentId = a.AA_ExistingStudentId,
                AA_IsDraft = a.AA_IsDraft,

                AA_FirstName = a.AA_FirstName,
                AA_MiddleName = a.AA_MiddleName,
                AA_LastName = a.AA_LastName,
                AA_DateOfBirth = a.AA_DateOfBirth,
                AA_Gender = a.AA_Gender,
                AA_BloodGroup = a.AA_BloodGroup,
                AA_Nationality = a.AA_Nationality,
                AA_Category = a.AA_Category,
                AA_Religion = a.AA_Religion,
                AA_AadhaarNumber = a.AA_AadhaarNumber,
                AA_EmergencyContactName = a.AA_EmergencyContactName,
                AA_EmergencyContactPhone = a.AA_EmergencyContactPhone,
                AA_Email = a.AA_Email,
                AA_Phone = a.AA_Phone,

                AA_FatherName = a.AA_FatherName,
                AA_FatherPhone = a.AA_FatherPhone,
                AA_FatherOccupation = a.AA_FatherOccupation,
                AA_FatherEmail = a.AA_FatherEmail,

                AA_MotherName = a.AA_MotherName,
                AA_MotherPhone = a.AA_MotherPhone,
                AA_MotherOccupation = a.AA_MotherOccupation,
                AA_MotherEmail = a.AA_MotherEmail,

                AA_GuardianName = a.AA_GuardianName,
                AA_GuardianPhone = a.AA_GuardianPhone,
                AA_GuardianRelation = a.AA_GuardianRelation,
                AA_GuardianEmail = a.AA_GuardianEmail,
                AA_GuardianOccupation = a.AA_GuardianOccupation,

                AA_AddressLine1 = a.AA_AddressLine1,
                AA_AddressLine2 = a.AA_AddressLine2,
                AA_City = a.AA_City,
                AA_State = a.AA_State,
                AA_PostalCode = a.AA_PostalCode,
                AA_Country = a.AA_Country,
                AA_SameAsCurrentAddress = a.AA_SameAsCurrentAddress,
                AA_PermAddressLine1 = a.AA_PermAddressLine1,
                AA_PermAddressLine2 = a.AA_PermAddressLine2,
                AA_PermCity = a.AA_PermCity,
                AA_PermState = a.AA_PermState,
                AA_PermPostalCode = a.AA_PermPostalCode,
                AA_PermCountry = a.AA_PermCountry,

                AA_PreviousSchool = a.AA_PreviousSchool,
                AA_PreviousBoard = a.AA_PreviousBoard,
                AA_PreviousGrade = a.AA_PreviousGrade,
                AA_PreviousMarks = a.AA_PreviousMarks,
                AA_TransferCertificateNumber = a.AA_TransferCertificateNumber,
                AA_TransferCertificateDate = a.AA_TransferCertificateDate,

                AA_ClassId = a.AA_ClassId,
                AA_CourseId = a.AA_CourseId,
                AA_AcademicYearId = a.AA_AcademicYearId,
                AA_SectionId = a.AA_SectionId,
                AA_BatchId = a.AA_BatchId,
                AA_Medium = a.AA_Medium,
                AA_Stream = a.AA_Stream,
                AA_ElectiveSubjects = a.AA_ElectiveSubjects,

                AA_StudentPhotoUrl = a.AA_StudentPhotoUrl,
                AA_BirthCertificateUrl = a.AA_BirthCertificateUrl,
                AA_TransferCertificateUrl = a.AA_TransferCertificateUrl,
                AA_MarksheetUrl = a.AA_MarksheetUrl,
                AA_NationalIdDocUrl = a.AA_NationalIdDocUrl,

                AA_MedicalConditions = a.AA_MedicalConditions,
                AA_RequiresTransport = a.AA_RequiresTransport,
                AA_TransportPickupPoint = a.AA_TransportPickupPoint,
                AA_RequiresHostel = a.AA_RequiresHostel,

                AA_SecondLanguage = a.AA_SecondLanguage,
                AA_MotherTongue = a.AA_MotherTongue,
                AA_HasSibling = a.AA_HasSibling,
                AA_SiblingDetails = a.AA_SiblingDetails,

                AA_FeeStructureId = a.AA_FeeStructureId,
                AA_DiscountId = a.AA_DiscountId,
                AA_InstallmentPlan = string.IsNullOrWhiteSpace(a.AA_InstallmentPlan) ? "Full" : a.AA_InstallmentPlan,
                AA_Status = a.AA_Status,
                AA_Notes = a.AA_Notes
            };

            PopulateDropdowns(vm);
            return vm;
        }

        public async Task<ServiceResult> SaveDraftAsync(AdmissionApplicationFormViewModel model, Guid tenantId, Guid currentUserId = default, AdmissionWindowUserContext? windowUser = null)
        {
            model.SaveAsDraft = true;
            model.AA_IsDraft = true;
            model.AA_Status = "Draft";
            if (model.AA_Id.HasValue && model.AA_Id.Value != Guid.Empty)
                return await UpdateAsync(model, tenantId, currentUserId, windowUser);
            return await CreateAsync(model, tenantId, currentUserId, windowUser);
        }

        public async Task<ServiceResult> CreateAsync(AdmissionApplicationFormViewModel model, Guid tenantId, Guid currentUserId = default, AdmissionWindowUserContext? windowUser = null)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            bool isDraft = model.SaveAsDraft || string.Equals(model.AA_Status, "Draft", StringComparison.OrdinalIgnoreCase);
            model.AA_IsDraft = isDraft;
            model.AA_Status = isDraft ? "Draft" : (string.IsNullOrWhiteSpace(model.AA_Status) || model.AA_Status == "Draft" ? "Submitted" : model.AA_Status);
            model.AA_AdmissionType = AdmissionFeeCalculator.NormalizeAdmissionType(model.AA_AdmissionType);

            if (!string.IsNullOrWhiteSpace(model.AA_ApplicationNumber) &&
                await _repo.IsApplicationNumberTakenAsync(tenantId, model.AA_ApplicationNumber, null))
                return ServiceResult.Fail("This application number is already in use.");

            // Anti-bypass & Admission Window check FIRST before form nitpicks so closed window always blocks immediately
            EnsureDefaultAcademicContext(model);
            var newAppId = Guid.NewGuid();
            AdmissionWindowEnforcementOutcome? winOutcome = null;
            if (_windowService != null)
            {
                if (model.AA_AdmissionType != "Readmission")
                {
                    bool isExisting = (model.AA_ExistingStudentId.HasValue && model.AA_ExistingStudentId.Value != Guid.Empty)
                        || await _windowService.IsExistingStudentTryingNewAdmissionAsync(
                            tenantId, model.AA_FirstName, model.AA_LastName, model.AA_DateOfBirth, model.AA_Phone, model.AA_AadhaarNumber);
                    if (isExisting)
                    {
                        return new ServiceResult
                        {
                            Success = false,
                            Message = "An existing student record matches this applicant. Existing students must apply through the Re-admission flow (cannot use New Admission to bypass the Re-admission window).",
                            Data = new { httpStatusCode = 422 }
                        };
                    }
                }

                winOutcome = await _windowService.EnforceAsync(
                    tenantId,
                    model.AA_AcademicYearId,
                    model.AA_AdmissionType,
                    windowUser,
                    model.WindowOverrideRequested,
                    model.WindowOverrideReason,
                    isDraft ? "AdmissionApplication.SaveDraft" : "AdmissionApplication.Create",
                    newAppId,
                    null,
                    model.AA_ExistingStudentId,
                    $"{model.AA_FirstName} {model.AA_LastName}".Trim(),
                    isDraftSave: isDraft);

                if (!winOutcome.Allowed)
                {
                    return new ServiceResult
                    {
                        Success = false,
                        Message = winOutcome.Message,
                        Data = new
                        {
                            httpStatusCode = winOutcome.HttpStatusCode,
                            overrideAvailable = winOutcome.CheckResult.OverrideAvailable
                        }
                    };
                }
            }

            // Server-side validation (full rules for submission, minimal/format checks for Draft)
            var validationError = ValidateApplicationForm(model, isDraft);
            if (validationError != null) return ServiceResult.Fail(validationError);

            // Age eligibility vs class check
            if (!isDraft && model.AA_DateOfBirth.HasValue)
            {
                var ageError = ValidateAgeEligibility(model.AA_DateOfBirth.Value, model.AA_CourseId, model.AA_ClassId);
                if (ageError != null) return ServiceResult.Fail(ageError);
            }

            // Readmission Dues Gate vs New Admission Duplicate Check
            if (model.AA_AdmissionType == "Readmission")
            {
                if (!model.AA_ExistingStudentId.HasValue || model.AA_ExistingStudentId.Value == Guid.Empty)
                    return ServiceResult.Fail("Readmission requires selecting an existing/alumni/transferred student record.");

                var pendingDues = await _repo.GetStudentPendingDuesAsync(model.AA_ExistingStudentId.Value, tenantId);
                if (pendingDues > 0m && !model.OverridePendingDues)
                    return ServiceResult.Fail($"This student has unpaid previous dues of ₹{pendingDues:N2}. Clear dues first or enable Admin Dues Override with a valid reason.");

                if (pendingDues > 0m && model.OverridePendingDues && string.IsNullOrWhiteSpace(model.DuesOverrideReason))
                    return ServiceResult.Fail("Please enter an audit reason for overriding pending fee dues on Readmission.");
            }
            else if (!isDraft)
            {
                var dup = await _repo.CheckDuplicateCandidateAsync(
                    tenantId, model.AA_FirstName, model.AA_LastName, model.AA_DateOfBirth,
                    model.AA_Phone, model.AA_AadhaarNumber, model.AA_AcademicYearId!.Value, null);
                if (dup?.IsDuplicate == true)
                    return ServiceResult.Fail(dup.Reason ?? "A duplicate student or open application already exists.");
            }

            // Safe file validation & saving
            var uploadError = await ProcessFileUploadsAsync(model);
            if (uploadError != null) return ServiceResult.Fail(uploadError);

            // Sync permanent address if SameAsCurrentAddress
            if (model.AA_SameAsCurrentAddress)
            {
                model.AA_PermAddressLine1 = model.AA_AddressLine1;
                model.AA_PermAddressLine2 = model.AA_AddressLine2;
                model.AA_PermCity = model.AA_City;
                model.AA_PermState = model.AA_State;
                model.AA_PermPostalCode = model.AA_PostalCode;
                model.AA_PermCountry = model.AA_Country;
            }

            var entity = MapToEntity(model, tenantId, newAppId);
            if (!isDraft) entity.AA_SubmittedAt = DateTime.UtcNow;

            var id = await _repo.CreateAsync(entity);

            var feeBreakdown = await SyncApplicationFeeAssignmentAsync(
                id, tenantId, model.AA_FeeStructureId, model.AA_AcademicYearId, model.AA_CourseId, model.AA_BatchId,
                model.AA_DiscountId, model.AA_AdmissionType, model.AA_RequiresTransport, model.AA_RequiresHostel, model.AA_InstallmentPlan);

            if (_windowService != null && winOutcome != null)
            {
                await _windowService.LinkApplicationWindowAsync(
                    id, winOutcome.EffectiveWindowId, winOutcome.OverrideUsed, winOutcome.OverrideReason, currentUserId);
            }

            if (model.AA_AdmissionType == "Readmission" && model.OverridePendingDues && !string.IsNullOrWhiteSpace(model.DuesOverrideReason))
            {
                await _repo.WriteAuditLogAsync(tenantId, currentUserId == Guid.Empty ? null : currentUserId,
                    "READMISSION_DUES_OVERRIDE", "AdmissionApplication", id, null,
                    JsonSerializer.Serialize(new { StudentId = model.AA_ExistingStudentId, Reason = model.DuesOverrideReason }));
            }

            if (!isDraft)
            {
                _ = Task.Run(async () =>
                {
                    try { await SendApplicationSubmittedEmailAsync(entity, tenantId); }
                    catch (Exception ex) { _logger.LogError(ex, "Failed to send admission email for {AppNum}", entity.AA_ApplicationNumber); }
                });
            }

            return new ServiceResult
            {
                Success = true,
                Id = id,
                Message = isDraft ? "Application draft saved. You can resume it anytime." : $"Application {entity.AA_ApplicationNumber} submitted successfully.",
                Data = new
                {
                    id,
                    applicationNumber = entity.AA_ApplicationNumber,
                    isDraft,
                    feeStructureId = feeBreakdown?.FeeStructureId,
                    netPayableAmount = feeBreakdown?.NetTotalAmount ?? 0m,
                    admissionTimePayable = feeBreakdown?.AdmissionTimePayable ?? 0m
                }
            };
        }

        public async Task<ServiceResult> UpdateAsync(AdmissionApplicationFormViewModel model, Guid tenantId, Guid currentUserId = default, AdmissionWindowUserContext? windowUser = null)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            if (!model.AA_Id.HasValue || model.AA_Id.Value == Guid.Empty) return ServiceResult.Fail("Id required.");

            var existing = await _repo.GetByIdAsync(model.AA_Id.Value, tenantId)
                        ?? await _repo.GetByIdAsync(model.AA_Id.Value, HardcodedMasterData.CurrentTenantId);
            if (existing == null) return ServiceResult.Fail("Application not found.");

            if (string.Equals(existing.AA_Status, "Enrolled", StringComparison.OrdinalIgnoreCase))
                return ServiceResult.Fail("Enrolled applications cannot be edited directly. Use the Student profile instead.");

            if (!string.IsNullOrWhiteSpace(model.AA_ApplicationNumber) &&
                await _repo.IsApplicationNumberTakenAsync(tenantId, model.AA_ApplicationNumber, model.AA_Id))
                return ServiceResult.Fail("This application number is already in use.");

            bool isDraft = model.SaveAsDraft;
            model.AA_IsDraft = isDraft;
            if (isDraft)
            {
                model.AA_Status = "Draft";
            }
            else if (string.IsNullOrWhiteSpace(model.AA_Status) || string.Equals(model.AA_Status, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                model.AA_Status = string.Equals(existing.AA_Status, "Draft", StringComparison.OrdinalIgnoreCase)
                    ? "Submitted"
                    : existing.AA_Status;
            }

            model.AA_AdmissionType = AdmissionFeeCalculator.NormalizeAdmissionType(model.AA_AdmissionType ?? existing.AA_AdmissionType);
            EnsureDefaultAcademicContext(model);

            var validationError = ValidateApplicationForm(model, isDraft);
            if (validationError != null) return ServiceResult.Fail(validationError);

            AdmissionWindowEnforcementOutcome? winOutcome = null;
            if (_windowService != null)
            {
                if (model.AA_AdmissionType != "Readmission")
                {
                    bool isExisting = (model.AA_ExistingStudentId.HasValue && model.AA_ExistingStudentId.Value != Guid.Empty)
                        || await _windowService.IsExistingStudentTryingNewAdmissionAsync(
                            tenantId, model.AA_FirstName, model.AA_LastName, model.AA_DateOfBirth, model.AA_Phone, model.AA_AadhaarNumber);
                    if (isExisting)
                    {
                        return new ServiceResult
                        {
                            Success = false,
                            Message = "An existing student record matches this applicant. Existing students must apply through the Re-admission flow.",
                            Data = new { httpStatusCode = 422 }
                        };
                    }
                }

                bool alreadyApprovedOrEnrolled = string.Equals(existing.AA_Status, "Approved", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(existing.AA_Status, "Enrolled", StringComparison.OrdinalIgnoreCase);

                if (!alreadyApprovedOrEnrolled && !existing.AA_WindowOverrideUsed)
                {
                    winOutcome = await _windowService.EnforceAsync(
                        tenantId,
                        model.AA_AcademicYearId,
                        model.AA_AdmissionType,
                        windowUser,
                        model.WindowOverrideRequested,
                        model.WindowOverrideReason,
                        isDraft ? "AdmissionApplication.UpdateDraft" : "AdmissionApplication.SubmitDraftOrUpdate",
                        existing.AA_Id,
                        null,
                        model.AA_ExistingStudentId,
                        $"{model.AA_FirstName} {model.AA_LastName}".Trim(),
                        isDraftSave: isDraft);

                    if (!winOutcome.Allowed)
                    {
                        return new ServiceResult
                        {
                            Success = false,
                            Message = winOutcome.Message,
                            Data = new
                            {
                                httpStatusCode = winOutcome.HttpStatusCode,
                                overrideAvailable = winOutcome.CheckResult.OverrideAvailable
                            }
                        };
                    }
                }
            }

            if (!isDraft && model.AA_DateOfBirth.HasValue)
            {
                var ageError = ValidateAgeEligibility(model.AA_DateOfBirth.Value, model.AA_CourseId, model.AA_ClassId);
                if (ageError != null) return ServiceResult.Fail(ageError);
            }

            if (!isDraft && model.AA_AdmissionType != "Readmission")
            {
                var dup = await _repo.CheckDuplicateCandidateAsync(
                    tenantId, model.AA_FirstName, model.AA_LastName, model.AA_DateOfBirth,
                    model.AA_Phone, model.AA_AadhaarNumber, model.AA_AcademicYearId!.Value, model.AA_Id);
                if (dup?.IsDuplicate == true)
                    return ServiceResult.Fail(dup.Reason ?? "A duplicate student or open application already exists.");
            }

            var uploadError = await ProcessFileUploadsAsync(model);
            if (uploadError != null) return ServiceResult.Fail(uploadError);

            if (string.IsNullOrEmpty(model.AA_StudentPhotoUrl)) model.AA_StudentPhotoUrl = existing.AA_StudentPhotoUrl;
            if (string.IsNullOrEmpty(model.AA_BirthCertificateUrl)) model.AA_BirthCertificateUrl = existing.AA_BirthCertificateUrl;
            if (string.IsNullOrEmpty(model.AA_TransferCertificateUrl)) model.AA_TransferCertificateUrl = existing.AA_TransferCertificateUrl;
            if (string.IsNullOrEmpty(model.AA_MarksheetUrl)) model.AA_MarksheetUrl = existing.AA_MarksheetUrl;
            if (string.IsNullOrEmpty(model.AA_NationalIdDocUrl)) model.AA_NationalIdDocUrl = existing.AA_NationalIdDocUrl;

            if (model.AA_SameAsCurrentAddress)
            {
                model.AA_PermAddressLine1 = model.AA_AddressLine1;
                model.AA_PermAddressLine2 = model.AA_AddressLine2;
                model.AA_PermCity = model.AA_City;
                model.AA_PermState = model.AA_State;
                model.AA_PermPostalCode = model.AA_PostalCode;
                model.AA_PermCountry = model.AA_Country;
            }

            var entityTenant = existing.AA_TenantId != Guid.Empty ? existing.AA_TenantId : tenantId;
            var entity = MapToEntity(model, entityTenant, model.AA_Id.Value);
            entity.AA_ApplicationNumber = string.IsNullOrWhiteSpace(model.AA_ApplicationNumber) ? existing.AA_ApplicationNumber : model.AA_ApplicationNumber;
            entity.AA_SubmittedAt = !isDraft ? (existing.AA_SubmittedAt ?? DateTime.UtcNow) : existing.AA_SubmittedAt;

            var success = await _repo.UpdateAsync(entity);
            AdmissionFeeBreakdownResult? feeBreakdown = null;
            if (success)
            {
                feeBreakdown = await SyncApplicationFeeAssignmentAsync(
                    entity.AA_Id, entityTenant, model.AA_FeeStructureId, model.AA_AcademicYearId, model.AA_CourseId, model.AA_BatchId,
                    model.AA_DiscountId, model.AA_AdmissionType, model.AA_RequiresTransport, model.AA_RequiresHostel, model.AA_InstallmentPlan);
            }
            if (success && _windowService != null && winOutcome != null)
            {
                await _windowService.LinkApplicationWindowAsync(
                    entity.AA_Id, winOutcome.EffectiveWindowId, winOutcome.OverrideUsed, winOutcome.OverrideReason, currentUserId);
            }
            if (success && !isDraft && string.Equals(existing.AA_Status, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                _ = Task.Run(async () =>
                {
                    try { await SendApplicationSubmittedEmailAsync(entity, entityTenant); }
                    catch (Exception ex) { _logger.LogError(ex, "Failed email on draft submit {AppNum}", entity.AA_ApplicationNumber); }
                });
            }

            return success
                ? new ServiceResult
                {
                    Success = true,
                    Id = model.AA_Id,
                    Message = isDraft ? "Draft updated successfully." : "Application updated successfully.",
                    Data = new
                    {
                        id = model.AA_Id,
                        applicationNumber = entity.AA_ApplicationNumber,
                        feeStructureId = feeBreakdown?.FeeStructureId,
                        netPayableAmount = feeBreakdown?.NetTotalAmount ?? 0m,
                        admissionTimePayable = feeBreakdown?.AdmissionTimePayable ?? 0m
                    }
                }
                : ServiceResult.Fail("Application could not be updated.");
        }

        public async Task<ServiceResult> DeleteAsync(Guid id, Guid tenantId)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var existing = await _repo.GetByIdAsync(id, tenantId);
            if (existing != null && string.Equals(existing.AA_Status, "Enrolled", StringComparison.OrdinalIgnoreCase))
                return ServiceResult.Fail("Cannot delete an Enrolled application. Use Withdraw Admission instead.");

            var success = await _repo.DeleteAsync(id, tenantId);
            return success ? ServiceResult.Ok("Application deleted successfully.") : ServiceResult.Fail("Unable to delete application.");
        }

        public async Task<ServiceResult> ReviewAsync(AdmissionReviewViewModel model, Guid tenantId, Guid reviewedBy, AdmissionWindowUserContext? windowUser = null)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var app = await _repo.GetByIdAsync(model.AA_Id, tenantId);
            if (app == null) return ServiceResult.Fail("Application not found.");

            var currentStatus = (app.AA_Status ?? "Submitted").Trim();
            var targetStatus = NormalizeReviewStatus(model.AA_Status);

            if (!IsValidStatusTransition(currentStatus, targetStatus))
                return ServiceResult.Fail($"Invalid status transition from '{currentStatus}' to '{targetStatus}'.");

            if (_windowService != null && targetStatus == "Approved" && !app.AA_WindowOverrideUsed)
            {
                var winOutcome = await _windowService.EnforceAsync(
                    tenantId,
                    app.AA_AcademicYearId,
                    app.AA_AdmissionType,
                    windowUser,
                    model.WindowOverrideRequested,
                    model.WindowOverrideReason,
                    "AdmissionApplication.Approve",
                    app.AA_Id,
                    null,
                    app.AA_ExistingStudentId,
                    $"{app.AA_FirstName} {app.AA_LastName}".Trim());

                if (!winOutcome.Allowed)
                {
                    return new ServiceResult
                    {
                        Success = false,
                        Message = winOutcome.Message,
                        Data = new { httpStatusCode = winOutcome.HttpStatusCode, overrideAvailable = winOutcome.CheckResult.OverrideAvailable }
                    };
                }

                if (winOutcome.OverrideUsed)
                {
                    await _windowService.LinkApplicationWindowAsync(
                        app.AA_Id, winOutcome.EffectiveWindowId, true, winOutcome.OverrideReason, reviewedBy);
                }
            }

            // Check seat capacity if approving & batch is assigned
            int? waitlistPos = null;
            if (targetStatus == "Approved" && app.AA_BatchId.HasValue && !model.AllowWaitlistOverride)
            {
                var cap = await _repo.GetBatchCapacityInfoAsync(app.AA_BatchId.Value, tenantId);
                if (cap != null && cap.IsFull)
                {
                    return ServiceResult.Fail($"Batch '{cap.BatchName}' is at full capacity ({cap.EnrolledCount}/{cap.Capacity}). Move candidate to 'Waitlisted' or enable waitlist override.");
                }
            }
            if (targetStatus == "Waitlisted")
            {
                waitlistPos = await _repo.GetNextWaitlistPositionAsync(tenantId, app.AA_AcademicYearId, app.AA_CourseId);
            }

            // Auto-resolve FeeStructure if approving without explicit selection
            Guid? feeStructId = model.FeeStructureId ?? app.AA_FeeStructureId;
            if ((targetStatus == "Approved" || targetStatus == "UnderReview") && (!feeStructId.HasValue || feeStructId.Value == Guid.Empty))
            {
                var matches = await _feeStructureDAL.FindMatchingAsync(tenantId, app.AA_AcademicYearId, app.AA_CourseId, app.AA_BatchId, app.AA_AdmissionType);
                feeStructId = matches.FirstOrDefault()?.FS_Id;
            }

            var targetDiscountId = model.DiscountId ?? app.AA_DiscountId;
            var success = await _repo.ReviewAsync(
                model.AA_Id, targetStatus, model.AA_Notes, tenantId, reviewedBy,
                feeStructId, targetDiscountId, app.AA_BatchId, waitlistPos, null);

            if (success)
            {
                await SyncApplicationFeeAssignmentAsync(
                    model.AA_Id, tenantId, feeStructId, app.AA_AcademicYearId, app.AA_CourseId, app.AA_BatchId,
                    targetDiscountId, app.AA_AdmissionType, app.AA_RequiresTransport, app.AA_RequiresHostel, app.AA_InstallmentPlan);

                await _repo.WriteAuditLogAsync(tenantId, reviewedBy, "ADMISSION_REVIEW_" + targetStatus.ToUpperInvariant(),
                    "AdmissionApplication", model.AA_Id, currentStatus,
                    JsonSerializer.Serialize(new { ToStatus = targetStatus, FeeStructureId = feeStructId, DiscountId = targetDiscountId, WaitlistPosition = waitlistPos, Notes = model.AA_Notes }));
            }

            if (success && targetStatus == "Approved")
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await SendAdmissionApprovalEmailAsync(
                            model.AA_Id, model.AA_Notes,
                            model.ContactStartDate ?? DateTime.Today,
                            model.ContactEndDate ?? DateTime.Today.AddDays(14),
                            model.ContactOfficeNotes, feeStructId, tenantId);
                    }
                    catch (Exception ex) { _logger.LogError(ex, "Failed approval email for {AppId}", model.AA_Id); }
                });
            }

            var msg = targetStatus == "Waitlisted" && waitlistPos.HasValue
                ? $"Application placed on Waitlist (#{waitlistPos})."
                : $"Application status updated to '{targetStatus}'.";
            return success ? ServiceResult.Ok(msg, new { status = targetStatus, waitlistPosition = waitlistPos, feeStructureId = feeStructId }) : ServiceResult.Fail("Failed to update status.");
        }

        public async Task<ServiceResult> EnrollStudentAsync(AdmissionEnrollViewModel model, Guid tenantId, Guid currentUserId, AdmissionWindowUserContext? windowUser = null)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var app = await _repo.GetByIdAsync(model.AA_Id, tenantId);
            if (app == null) return ServiceResult.Fail("Application not found.");

            var statusNorm = (app.AA_Status ?? "").Trim();
            if (string.Equals(statusNorm, "Enrolled", StringComparison.OrdinalIgnoreCase) && app.AA_AdmittedStudentId.HasValue)
                return ServiceResult.Fail("This application is already enrolled as a student.");

            if (!string.Equals(statusNorm, "Approved", StringComparison.OrdinalIgnoreCase) &&
                !(string.Equals(statusNorm, "Waitlisted", StringComparison.OrdinalIgnoreCase) && model.AllowWaitlistOverride))
            {
                return ServiceResult.Fail($"Application must be 'Approved' before finalizing enrollment (current status: '{statusNorm}').");
            }

            bool isReadmission = string.Equals(app.AA_AdmissionType, "Readmission", StringComparison.OrdinalIgnoreCase) && app.AA_ExistingStudentId.HasValue;
            var targetCourseId = model.CourseId ?? app.AA_CourseId;
            var targetClassId = model.ClassId ?? app.AA_ClassId;
            var targetSectionId = model.SectionId ?? app.AA_SectionId;
            var targetBatchId = model.BatchId ?? app.AA_BatchId;
            var targetYearId = model.AcademicYearId ?? app.AA_AcademicYearId;
            var targetFeeStructureId = model.FeeStructureId ?? app.AA_FeeStructureId;
            var targetDiscountId = model.DiscountId ?? app.AA_DiscountId;

            AdmissionWindowEnforcementOutcome? enrollWindowOutcome = null;
            if (_windowService != null && !app.AA_WindowOverrideUsed)
            {
                bool isCompletingPaidGateway = model.GatewayOrderId.HasValue && model.GatewayOrderId.Value != Guid.Empty;
                enrollWindowOutcome = await _windowService.EnforceAsync(
                    tenantId,
                    targetYearId,
                    app.AA_AdmissionType,
                    windowUser,
                    model.WindowOverrideRequested,
                    model.WindowOverrideReason,
                    "AdmissionApplication.Enroll",
                    app.AA_Id,
                    null,
                    app.AA_ExistingStudentId,
                    $"{app.AA_FirstName} {app.AA_LastName}".Trim(),
                    isDraftSave: false,
                    isPaymentCallback: isCompletingPaidGateway);

                if (!enrollWindowOutcome.Allowed)
                {
                    return new ServiceResult
                    {
                        Success = false,
                        Message = enrollWindowOutcome.Message,
                        Data = new { httpStatusCode = enrollWindowOutcome.HttpStatusCode, overrideAvailable = enrollWindowOutcome.CheckResult.OverrideAvailable }
                    };
                }
            }

            // 1. Check Batch seat capacity before starting transaction
            if (targetBatchId.HasValue && targetBatchId.Value != Guid.Empty && !model.AllowCapacityOverride)
            {
                var cap = await _repo.GetBatchCapacityInfoAsync(targetBatchId.Value, tenantId);
                if (cap != null && cap.IsFull)
                    return ServiceResult.Fail($"Batch '{cap.BatchName}' has reached full capacity ({cap.EnrolledCount}/{cap.Capacity}). Place candidate on Waitlist or choose another section.");
            }

            // 2. Calculate strict Fee Master breakdown on the server
            AdmissionFeeBreakdownResult? breakdown = null;
            if (targetFeeStructureId.HasValue && targetFeeStructureId.Value != Guid.Empty)
            {
                breakdown = await CalculateAdmissionFeeAsync(
                    tenantId, app.AA_Id, targetFeeStructureId, targetYearId, targetCourseId, targetBatchId,
                    targetDiscountId, app.AA_AdmissionType, app.AA_RequiresTransport, app.AA_RequiresHostel, model.InstallmentPlan);
            }
            else
            {
                breakdown = await CalculateAdmissionFeeAsync(
                    tenantId, app.AA_Id, null, targetYearId, targetCourseId, targetBatchId,
                    targetDiscountId, app.AA_AdmissionType, app.AA_RequiresTransport, app.AA_RequiresHostel, model.InstallmentPlan);
                targetFeeStructureId = breakdown?.FeeStructureId;
            }

            // 3. Payment & Payment Mode Validation
            decimal payableNow = breakdown?.AdmissionTimePayable ?? 0m;
            decimal paidAmount = model.RecordPayment ? Math.Max(0m, model.PaidAmount) : 0m;
            Guid? paymentMethodId = model.PaymentMethodId;

            if (paidAmount > 0m)
            {
                if (!paymentMethodId.HasValue || paymentMethodId.Value == Guid.Empty)
                    paymentMethodId = await ResolvePaymentMethodIdAsync(tenantId, model.PaymentMethod);

                if (!paymentMethodId.HasValue || paymentMethodId.Value == Guid.Empty)
                    return ServiceResult.Fail("Please select a valid payment method.");

                var pmName = (model.PaymentMethod ?? "").ToLowerInvariant();
                if (pmName.Contains("cheque") || pmName.Contains("dd") || pmName.Contains("demand"))
                {
                    if (string.IsNullOrWhiteSpace(model.ChequeNumber) || string.IsNullOrWhiteSpace(model.BankName) || !model.ChequeDate.HasValue)
                        return ServiceResult.Fail("Cheque / Demand Draft payments require Cheque Number, Bank Name, and Cheque Date.");
                }
                else if (pmName.Contains("upi") || pmName.Contains("card") || pmName.Contains("net") || pmName.Contains("neft") || pmName.Contains("rtgs") || pmName.Contains("online") || pmName.Contains("gateway"))
                {
                    if (string.IsNullOrWhiteSpace(model.TransactionReference) && !model.GatewayOrderId.HasValue)
                        return ServiceResult.Fail("Online / UPI / Card / Bank Transfer payments require a Transaction Reference ID.");
                }

                if (paidAmount < payableNow && !model.AllowPartialPayment && !model.AllowFeeOverride)
                    return ServiceResult.Fail($"Paid amount (₹{paidAmount:N2}) is less than required admission payable (₹{payableNow:N2}). Enable Partial Payment or Fee Override with reason.");
            }
            else if (payableNow > 0m && !model.AllowFeeOverride)
            {
                return ServiceResult.Fail($"Admission payment of ₹{payableNow:N2} is required before finalizing enrollment, unless Fee Override is enabled with an audit reason.");
            }

            if ((model.AllowFeeOverride || model.AllowCapacityOverride) && string.IsNullOrWhiteSpace(model.FeeOverrideReason) && payableNow > paidAmount)
                return ServiceResult.Fail("Please provide an audit reason when overriding admission fee requirements.");

            // 4. Verify Gateway Order if present
            if (model.GatewayOrderId.HasValue && model.GatewayOrderId.Value != Guid.Empty && string.IsNullOrWhiteSpace(model.TransactionReference))
            {
                model.TransactionReference = $"GW-{model.GatewayOrderId.Value.ToString("N")[..10].ToUpperInvariant()}";
            }

            // 5. Execute Single Atomic SQL Transaction
            var atomicReq = new AtomicAdmissionEnrollmentRequest
            {
                TenantId = tenantId,
                ApplicationId = app.AA_Id,
                PerformedBy = currentUserId,
                Application = app,
                IsReadmission = isReadmission,
                ExistingStudentId = app.AA_ExistingStudentId,
                RequestedStudentCode = model.StudentCode,
                RequestedAdmissionNumber = model.AdmissionNumber,
                RollNumber = model.RollNumber,
                AdmissionDate = model.AdmissionDate ?? DateTime.Today,
                ClassId = targetClassId,
                SectionId = targetSectionId,
                CourseId = targetCourseId,
                BatchId = targetBatchId,
                AcademicYearId = targetYearId,
                AllowCapacityOverride = model.AllowCapacityOverride,
                Remarks = isReadmission ? $"Readmitted via Application #{app.AA_ApplicationNumber}" : $"Enrolled via Application #{app.AA_ApplicationNumber}",
                Guardians = BuildGuardianInputs(app),
                FeeStructureId = targetFeeStructureId,
                FeeBreakdown = breakdown,
                InstallmentPlan = model.InstallmentPlan ?? "Full",
                FeeOverrideReason = model.FeeOverrideReason,
                PaidAmount = paidAmount,
                PaymentMethodId = paymentMethodId,
                PaymentDate = model.PaymentDate ?? DateTime.Today,
                TransactionReference = model.TransactionReference,
                ChequeNumber = model.ChequeNumber,
                BankName = model.BankName,
                ChequeDate = model.ChequeDate,
                PaymentNotes = model.PaymentRemarks,
                GatewayOrderId = model.GatewayOrderId,
                SimulatePaymentFailure = model.SimulatePaymentFailure
            };

            try
            {
                var res = await _repo.ExecuteAtomicAdmissionEnrollmentAsync(atomicReq);

                if (_windowService != null)
                {
                    var effWinId = enrollWindowOutcome?.EffectiveWindowId ?? app.AA_WindowId;
                    var ovUsed = app.AA_WindowOverrideUsed || (enrollWindowOutcome?.OverrideUsed ?? false);
                    var ovReason = enrollWindowOutcome?.OverrideReason ?? app.AA_WindowOverrideReason;
                    await _windowService.LinkEnrollmentWindowAsync(res.EnrollmentId, effWinId, ovUsed, ovReason);
                    if (enrollWindowOutcome?.OverrideUsed == true)
                        await _windowService.LinkApplicationWindowAsync(app.AA_Id, effWinId, true, ovReason, currentUserId);
                }

                // Non-blocking welcome & credentials email (Step 3)
                var enrollmentInfo = new Enrollment
                {
                    E_Id = res.EnrollmentId,
                    E_EnrollmentNumber = res.EnrollmentNumber,
                    E_AcademicYearId = targetYearId,
                    E_SectionId = targetSectionId,
                    E_EnrollmentDate = atomicReq.AdmissionDate
                };
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await SendStudentEnrollmentCredentialsEmailAsync(
                            app, res.StudentId, enrollmentInfo, model,
                            breakdown?.NetTotalAmount ?? 0m, paidAmount, res.ReceiptNumber ?? "N/A", tenantId,
                            res.GeneratedPortalPassword);
                    }
                    catch (Exception ex) { _logger.LogError(ex, "Failed enrollment credentials email for {StudentId}", res.StudentId); }
                });

                var pwdSnippet = !string.IsNullOrWhiteSpace(res.GeneratedPortalPassword)
                    ? $" | Portal Temp Password: {res.GeneratedPortalPassword}"
                    : "";

                return new ServiceResult
                {
                    Success = true,
                    Id = res.StudentId,
                    Message = $"Admission enrolled cleanly! Adm#: {res.AdmissionNumber}, Enr#: {res.EnrollmentNumber}" +
                              (!string.IsNullOrWhiteSpace(res.ReceiptNumber) ? $", Receipt#: {res.ReceiptNumber}" : "") +
                              (res.AdvanceCredited > 0 ? $" (Advance Wallet Credited: ₹{res.AdvanceCredited:N2})" : "") +
                              pwdSnippet,
                    Data = res
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Atomic enrollment failed and rolled back for application {AppId}", app.AA_Id);
                return ServiceResult.Fail(ex.Message);
            }
        }

        public async Task<ServiceResult> WithdrawAdmissionAsync(Guid id, string reason, bool issueRefund, Guid? refundMethodId, Guid tenantId, Guid currentUserId)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            if (string.IsNullOrWhiteSpace(reason))
                return ServiceResult.Fail("Please specify a cancellation/withdrawal reason.");

            var res = await _repo.WithdrawAdmissionOrEnrollmentAsync(tenantId, id, null, reason.Trim(), issueRefund, refundMethodId, currentUserId);
            return res.Success ? ServiceResult.Ok(res.Message, id) : ServiceResult.Fail(res.Message);
        }

        public async Task<ServiceResult> VerifyDocumentAsync(Guid id, string docKey, string status, string? remarks, Guid tenantId, Guid verifiedBy)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var app = await _repo.GetByIdAsync(id, tenantId);
            if (app == null) return ServiceResult.Fail("Application not found.");

            var list = BuildDocumentChecklist(app);
            var item = list.FirstOrDefault(x => string.Equals(x.DocKey, docKey, StringComparison.OrdinalIgnoreCase));
            if (item == null) return ServiceResult.Fail("Unknown document type.");

            item.IsVerified = string.Equals(status, "Verified", StringComparison.OrdinalIgnoreCase);
            item.Status = status;
            item.Remarks = remarks;
            item.VerifiedAt = DateTime.UtcNow;

            var json = JsonSerializer.Serialize(list);
            var saved = await _repo.UpdateDocumentVerificationAsync(id, tenantId, json);
            if (saved)
            {
                await _repo.WriteAuditLogAsync(tenantId, verifiedBy, "DOCUMENT_" + status.ToUpperInvariant(),
                    "AdmissionApplication", id, null, JsonSerializer.Serialize(new { DocKey = docKey, Status = status, Remarks = remarks }));
            }
            return saved ? ServiceResult.Ok($"Document '{item.Label}' marked as {status}.", list) : ServiceResult.Fail("Failed to update document verification.");
        }

        public async Task<ServiceResult> DeleteAttachmentAsync(Guid id, string docType, Guid tenantId)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var app = await _repo.GetByIdAsync(id, tenantId);
            if (app == null) return ServiceResult.Fail("Application not found.");

            string? oldUrl = (docType ?? "").ToLowerInvariant() switch
            {
                "photo" => app.AA_StudentPhotoUrl,
                "birthcertificate" or "birth" => app.AA_BirthCertificateUrl,
                "transfercertificate" or "tc" => app.AA_TransferCertificateUrl,
                "marksheet" => app.AA_MarksheetUrl,
                "nationalid" or "aadhaar" => app.AA_NationalIdDocUrl,
                _ => null
            };

            var cleared = await _repo.ClearDocumentAsync(id, tenantId, docType);
            if (!cleared) return ServiceResult.Fail("Invalid document type or application not found.");

            TryDeleteWebFile(oldUrl);
            return ServiceResult.Ok("Document removed successfully.");
        }

        private async Task<AdmissionFeeBreakdownResult?> SyncApplicationFeeAssignmentAsync(
            Guid applicationId, Guid tenantId, Guid? feeStructureId, Guid? academicYearId,
            Guid? courseId, Guid? batchId, Guid? discountId, string? admissionType,
            bool requiresTransport, bool requiresHostel, string? installmentPlan)
        {
            if (applicationId == Guid.Empty) return null;
            try
            {
                var breakdown = await CalculateAdmissionFeeAsync(
                    tenantId, null, feeStructureId, academicYearId, courseId, batchId,
                    discountId, admissionType, requiresTransport, requiresHostel, installmentPlan ?? "Full");

                if (breakdown != null && breakdown.FeeStructureId != Guid.Empty)
                {
                    await _repo.UpsertApplicationFeeAssignmentAsync(
                        applicationId, breakdown.FeeStructureId, breakdown.DiscountId ?? discountId,
                        string.IsNullOrWhiteSpace(installmentPlan) ? "Full" : installmentPlan.Trim(),
                        breakdown.GrossAmount, breakdown.DiscountAmount, breakdown.NetTotalAmount);
                }
                else
                {
                    await _repo.UpsertApplicationFeeAssignmentAsync(
                        applicationId, null, null, null, 0m, 0m, 0m);
                }

                return breakdown;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to sync pre-conversion fee assignment for application {AppId}", applicationId);
                return null;
            }
        }

        public async Task<AdmissionFeeBreakdownResult?> CalculateAdmissionFeeAsync(
            Guid tenantId, Guid? applicationId, Guid? feeStructureId, Guid? academicYearId,
            Guid? courseId, Guid? batchId, Guid? discountId, string? admissionType,
            bool requiresTransport, bool requiresHostel, string? installmentPlan, DateTime? dueDate = null)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;

            if (applicationId.HasValue && applicationId.Value != Guid.Empty)
            {
                var app = await _repo.GetByIdAsync(applicationId.Value, tenantId);
                if (app != null)
                {
                    feeStructureId ??= app.AA_FeeStructureId;
                    academicYearId ??= app.AA_AcademicYearId;
                    courseId ??= app.AA_CourseId;
                    batchId ??= app.AA_BatchId;
                    discountId ??= app.AA_DiscountId;
                    admissionType ??= app.AA_AdmissionType;
                    requiresTransport = requiresTransport || app.AA_RequiresTransport;
                    requiresHostel = requiresHostel || app.AA_RequiresHostel;
                }
            }

            var normType = AdmissionFeeCalculator.NormalizeAdmissionType(admissionType);
            FeeStructure? structure = null;

            if (feeStructureId.HasValue && feeStructureId.Value != Guid.Empty)
                structure = await _feeStructureDAL.GetByIdAsync(feeStructureId.Value, tenantId);

            if (structure == null)
            {
                var candidates = await _feeStructureDAL.FindMatchingAsync(tenantId, academicYearId, courseId, batchId, normType);
                structure = candidates.FirstOrDefault();
            }

            if (structure == null) return null;

            var items = await _feeStructureItemDAL.GetByFeeStructureIdAsync(structure.FS_Id);
            DiscountRecord? discount = null;
            if (discountId.HasValue && discountId.Value != Guid.Empty)
                discount = await _feeStructureDAL.GetDiscountByIdAsync(discountId.Value, tenantId);

            return AdmissionFeeCalculator.Calculate(
                structure, items, discount, normType, requiresTransport, requiresHostel,
                installmentPlan ?? "Full", DateTime.Today, dueDate);
        }

        public Task<List<ReadmissionCandidateViewModel>> SearchReadmissionCandidatesAsync(Guid tenantId, string searchTerm)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            return _repo.SearchReadmissionCandidatesAsync(tenantId, searchTerm);
        }

        public async Task<ReadmissionRequestViewModel?> PrepareReadmissionAsync(Guid tenantId, Guid existingStudentId)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var s = await _studentDAL.GetByIdAsync(existingStudentId, tenantId);
            if (s == null) return null;

            var guardians = await _studentDAL.GetGuardiansByStudentIdAsync(existingStudentId);
            var primaryG = guardians?.FirstOrDefault(g => g.SG_IsPrimary) ?? guardians?.FirstOrDefault();
            var pendingDues = await _repo.GetStudentPendingDuesAsync(existingStudentId, tenantId);
            var enrollmentHist = await _enrollmentDAL.GetEnrollmentHistoryByStudentIdAsync(existingStudentId, tenantId);
            var lastEnr = enrollmentHist?.FirstOrDefault();

            var form = new AdmissionApplicationFormViewModel
            {
                AA_AdmissionType = "Readmission",
                AA_ExistingStudentId = s.S_Id,
                AA_BranchId = s.S_BranchId,
                AA_FirstName = s.S_FirstName,
                AA_MiddleName = s.S_MiddleName,
                AA_LastName = s.S_LastName,
                AA_DateOfBirth = s.S_DateOfBirth,
                AA_Gender = s.S_Gender,
                AA_BloodGroup = s.S_BloodGroup,
                AA_Email = s.S_Email,
                AA_Phone = s.S_Phone ?? "",
                AA_AddressLine1 = s.S_AddressLine1,
                AA_AddressLine2 = s.S_AddressLine2,
                AA_City = s.S_City,
                AA_State = s.S_State,
                AA_PostalCode = s.S_PostalCode,
                AA_Country = s.S_Country ?? "India",
                AA_SameAsCurrentAddress = true,
                AA_PreviousSchool = "Internal Readmission",
                AA_PreviousGrade = lastEnr?.CourseName ?? lastEnr?.ClassName,
                AA_FatherName = primaryG?.SG_Relation == "Father" ? $"{primaryG.G_FirstName} {primaryG.G_LastName}".Trim() : null,
                AA_FatherPhone = primaryG?.SG_Relation == "Father" ? primaryG.G_Phone : null,
                AA_FatherEmail = primaryG?.SG_Relation == "Father" ? primaryG.G_Email : null,
                AA_GuardianName = primaryG != null ? $"{primaryG.G_FirstName} {primaryG.G_LastName}".Trim() : null,
                AA_GuardianPhone = primaryG?.G_Phone,
                AA_GuardianEmail = primaryG?.G_Email,
                AA_GuardianRelation = primaryG?.SG_Relation,
                ExistingStudentPendingDues = pendingDues
            };
            EnsureDefaultAcademicContext(form);
            PopulateDropdowns(form);

            return new ReadmissionRequestViewModel
            {
                ExistingStudentId = s.S_Id,
                ReadmissionCategory = string.Equals(s.S_Status, "Transferred", StringComparison.OrdinalIgnoreCase) ? "ReEntryAfterTC"
                    : string.Equals(s.S_Status, "Inactive", StringComparison.OrdinalIgnoreCase) ? "ReturnAfterBreak"
                    : "Promotion",
                PendingFeeDues = pendingDues,
                Candidate = new ReadmissionCandidateViewModel
                {
                    StudentId = s.S_Id,
                    StudentCode = s.S_StudentCode,
                    AdmissionNumber = s.S_AdmissionNumber ?? "",
                    FirstName = s.S_FirstName,
                    MiddleName = s.S_MiddleName,
                    LastName = s.S_LastName,
                    CurrentStatus = s.S_Status,
                    PendingFeeDues = pendingDues,
                    LastCourseName = lastEnr?.CourseName,
                    LastAcademicYearName = lastEnr?.AcademicYearName
                },
                Application = form
            };
        }

        public Task<BatchCapacityInfo?> GetBatchCapacityAsync(Guid batchId, Guid tenantId)
            => _repo.GetBatchCapacityInfoAsync(batchId, tenantId == Guid.Empty ? HardcodedMasterData.CurrentTenantId : tenantId);

        public async Task<List<SelectListItem>> GetDependentFeeStructuresAsync(
            Guid tenantId, Guid? academicYearId, Guid? courseId, Guid? batchId, string? admissionType)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var list = await _feeStructureDAL.FindMatchingAsync(tenantId, academicYearId, courseId, batchId, admissionType);
            return list.Select(f => new SelectListItem
            {
                Value = f.FS_Id.ToString(),
                Text = $"{f.FS_Name} ({f.FS_AdmissionType})"
            }).ToList();
        }

        public async Task<List<SelectListItem>> GetActiveDiscountOptionsAsync(Guid tenantId)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var items = await _feeStructureDAL.GetActiveDiscountsAsync(tenantId);
            return items.Select(d => new SelectListItem
            {
                Value = d.DIS_Id.ToString(),
                Text = d.DIS_DiscountType == "percentage"
                    ? $"{d.DIS_Name} ({d.DIS_Value:0.##}%)"
                    : $"{d.DIS_Name} (₹{d.DIS_Value:N0})"
            }).ToList();
        }

        public Task<List<SelectListItem>> GetActivePaymentMethodOptionsAsync(Guid tenantId)
        {
            return Task.FromResult(GetMasterSelectList("PaymentMethod", null));
        }

        public async Task<ServiceResult> CreateGatewayCheckoutAsync(PaymentGatewayCheckoutRequest request, Guid tenantId, AdmissionWindowUserContext? windowUser = null)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            decimal expectedAmount = request.Amount;

            if (request.ApplicationId.HasValue && request.ApplicationId.Value != Guid.Empty)
            {
                if (_windowService != null)
                {
                    var app = await _repo.GetByIdAsync(request.ApplicationId.Value, tenantId);
                    if (app != null && !app.AA_WindowOverrideUsed)
                    {
                        var check = await _windowService.CheckAsync(tenantId, app.AA_AcademicYearId, app.AA_AdmissionType, windowUser, applicationId: app.AA_Id);
                        if (!check.Allowed && !check.OverrideAvailable)
                            return new ServiceResult { Success = false, Message = check.Message, Data = new { httpStatusCode = 403 } };
                        if (!check.Allowed && check.OverrideAvailable)
                            return new ServiceResult { Success = false, Message = $"{check.Message} Use Enrollment form with Admin override to proceed.", Data = new { httpStatusCode = 422 } };
                    }
                }

                var breakdown = await CalculateAdmissionFeeAsync(
                    tenantId, request.ApplicationId, request.FeeStructureId, null, null, null,
                    request.DiscountId, null, false, false, request.InstallmentPlan);
                if (breakdown != null && expectedAmount <= 0m)
                    expectedAmount = breakdown.AdmissionTimePayable;
            }

            if (expectedAmount <= 0m)
                return ServiceResult.Fail("Payable amount must be greater than zero for gateway checkout.");

            var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
                ? $"{request.ApplicationId?.ToString() ?? Guid.NewGuid().ToString()}-{expectedAmount:F2}-{DateTime.UtcNow:yyyyMMddHH}"
                : request.IdempotencyKey.Trim();

            var sig = ComputeGatewaySignature(idempotencyKey, expectedAmount, "created", tenantId);
            var order = await _repo.CreateOrGetGatewayOrderAsync(tenantId, request.ApplicationId, null, expectedAmount, idempotencyKey, sig);
            var callbackSig = ComputeGatewaySignature(order.PGO_OrderNumber, order.PGO_Amount, "paid", tenantId);

            return ServiceResult.Ok("Gateway checkout order initialized.", new
            {
                orderId = order.PGO_Id,
                orderNumber = order.PGO_OrderNumber,
                amount = order.PGO_Amount,
                status = order.PGO_Status,
                paidSignatureSample = callbackSig
            });
        }

        public async Task<ServiceResult> ProcessGatewayCallbackAsync(PaymentGatewayCallbackModel callback, Guid tenantId, Guid currentUserId, bool bypassSignatureCheck = false)
        {
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            if (string.IsNullOrWhiteSpace(callback.OrderNumber))
                return ServiceResult.Fail("Order number is required.");

            var order = await _repo.GetGatewayOrderByNumberAsync(tenantId, callback.OrderNumber);
            if (order == null)
                return ServiceResult.Fail("Payment gateway order not found.");

            // Edge Case 2: If window closed while payment was in-flight, permit completion ONLY when application was submitted inside window
            if (_windowService != null && order.PGO_ApplicationId.HasValue && order.PGO_ApplicationId.Value != Guid.Empty)
            {
                var linkedApp = await _repo.GetByIdAsync(order.PGO_ApplicationId.Value, order.PGO_TenantId);
                if (linkedApp != null && !linkedApp.AA_WindowOverrideUsed)
                {
                    var cbCheck = await _windowService.CheckAsync(
                        order.PGO_TenantId, linkedApp.AA_AcademicYearId, linkedApp.AA_AdmissionType, null,
                        applicationId: linkedApp.AA_Id, isPaymentCallback: true);
                    if (!cbCheck.Allowed)
                        return new ServiceResult { Success = false, Message = cbCheck.Message, Data = new { httpStatusCode = 403 } };
                }
            }

            var normStatus = (callback.Status ?? "").Trim().ToLowerInvariant();
            if (normStatus is not ("paid" or "failed" or "cancelled" or "timed_out" or "pending"))
                return ServiceResult.Fail($"Unsupported gateway callback status '{callback.Status}'.");

            if (!bypassSignatureCheck)
            {
                var expectedSig = ComputeGatewaySignature(order.PGO_OrderNumber, order.PGO_Amount, normStatus, order.PGO_TenantId);
                if (string.IsNullOrWhiteSpace(callback.Signature) || !ConstantTimeEquals(expectedSig, callback.Signature.Trim()))
                    return ServiceResult.Fail("Invalid gateway webhook signature. Request rejected.");
            }

            // Idempotent protection against duplicate/double callbacks
            if (string.Equals(order.PGO_Status, "paid", StringComparison.OrdinalIgnoreCase))
            {
                return ServiceResult.Ok("Payment callback already processed (idempotent).", new
                {
                    orderId = order.PGO_Id,
                    orderNumber = order.PGO_OrderNumber,
                    status = order.PGO_Status,
                    gatewayTransactionId = order.PGO_GatewayTransactionId,
                    paymentId = order.PGO_PaymentId,
                    alreadyProcessed = true
                });
            }

            var txnId = string.IsNullOrWhiteSpace(callback.GatewayTransactionId)
                ? $"TXN-GW-{DateTime.UtcNow:yyyyMMddHHmmss}"
                : callback.GatewayTransactionId.Trim();

            var payloadJson = JsonSerializer.Serialize(callback);
            await _repo.UpdateGatewayOrderCallbackAsync(
                order.PGO_TenantId, order.PGO_OrderNumber, normStatus, txnId,
                callback.Signature, callback.ErrorMessage, payloadJson);

            await _repo.WriteAuditLogAsync(order.PGO_TenantId, currentUserId == Guid.Empty ? null : currentUserId,
                "GATEWAY_CALLBACK_" + normStatus.ToUpperInvariant(), "PaymentGatewayOrder", order.PGO_Id,
                order.PGO_Status, payloadJson);

            return new ServiceResult
            {
                Success = normStatus == "paid" || normStatus == "pending",
                Id = order.PGO_Id,
                Message = normStatus switch
                {
                    "paid" => $"Online payment confirmed (Ref: {txnId}). You may now complete enrollment.",
                    "pending" => "Payment is pending confirmation from bank/UPI.",
                    "cancelled" => "Payment was cancelled by user.",
                    "timed_out" => "Payment session timed out. You may safely retry.",
                    _ => callback.ErrorMessage ?? "Payment failed at gateway."
                },
                Data = new { orderId = order.PGO_Id, orderNumber = order.PGO_OrderNumber, status = normStatus, gatewayTransactionId = txnId }
            };
        }

        public string ComputeGatewaySignature(string orderNumber, decimal amount, string status, Guid tenantId)
        {
            var payload = $"{tenantId:N}|{orderNumber}|{amount:F2}|{status.ToLowerInvariant()}";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_webhookSecret));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static bool ConstantTimeEquals(string a, string b)
        {
            var ab = Encoding.UTF8.GetBytes(a);
            var bb = Encoding.UTF8.GetBytes(b);
            return ab.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ab, bb);
        }

        public void PopulateDropdowns(AdmissionApplicationFormViewModel vm)
        {
            vm.BranchOptions = HardcodedMasterData.GetBranchSelectList(vm.AA_BranchId);
            vm.ClassOptions = HardcodedMasterData.GetClassSelectList(vm.AA_ClassId);
            vm.SectionOptions = HardcodedMasterData.GetSectionSelectList(vm.AA_SectionId);
            vm.CourseOptions = GetMasterSelectList("Course", vm.AA_CourseId?.ToString());
            vm.BatchOptions = GetMasterSelectList("Batch", vm.AA_BatchId?.ToString());
            vm.AcademicYearOptions = GetMasterSelectList("AcademicYear", vm.AA_AcademicYearId?.ToString());
            vm.FeeStructureOptions = GetMasterSelectList("FeeStructure", vm.AA_FeeStructureId?.ToString());
            vm.DiscountOptions = (_feeStructureDAL.GetActiveDiscountsAsync(HardcodedMasterData.CurrentTenantId).GetAwaiter().GetResult() ?? new())
                .Select(d => new SelectListItem(d.DIS_Name, d.DIS_Id.ToString(), d.DIS_Id == vm.AA_DiscountId)).ToList();

            vm.AdmissionTypeOptions = GetAdmissionTypeSelectList(vm.AA_AdmissionType);
            vm.GenderOptions = new() { new("Male", "Male"), new("Female", "Female"), new("Other", "Other") };
            vm.BloodGroupOptions = HardcodedMasterData.GetBloodGroupSelectList(vm.AA_BloodGroup);
            vm.CategoryOptions = new()
            {
                new("General", "General"), new("OBC", "OBC"), new("SC", "SC"),
                new("ST", "ST"), new("EWS", "EWS"), new("Other", "Other")
            };
            vm.StatusOptions = GetStatusSelectList(vm.AA_Status);
            vm.GuardianRelationOptions = HardcodedMasterData.GetRelationSelectList(vm.AA_GuardianRelation);
        }

        private static string ResolveWebRoot()
        {
            var candidates = new[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "IMS.Web", "wwwroot"),
                Path.Combine(Directory.GetCurrentDirectory(), "wwwroot"),
                Path.Combine(AppContext.BaseDirectory, "wwwroot"),
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "IMS.Web", "wwwroot"),
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "wwwroot")
            };

            foreach (var path in candidates)
            {
                try
                {
                    if (Directory.Exists(path)) return Path.GetFullPath(path);
                }
                catch { }
            }

            var fallback = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            if (!Directory.Exists(fallback))
            {
                try { Directory.CreateDirectory(fallback); } catch { }
            }
            return fallback;
        }

        private async Task<string?> ProcessFileUploadsAsync(AdmissionApplicationFormViewModel model)
        {
            var webRoot = ResolveWebRoot();
            var uploadsFolder = Path.Combine(webRoot, "uploads", "admissions");
            if (!Directory.Exists(uploadsFolder))
                Directory.CreateDirectory(uploadsFolder);

            if (model.StudentPhoto != null && model.StudentPhoto.Length > 0)
            {
                var (url, err) = await ValidateAndSaveFileAsync(model.StudentPhoto, "photo", uploadsFolder, allowPdf: false, maxBytes: 2 * 1024 * 1024);
                if (err != null) return err;
                model.AA_StudentPhotoUrl = url;
            }

            if (model.BirthCertificateDoc != null && model.BirthCertificateDoc.Length > 0)
            {
                var (url, err) = await ValidateAndSaveFileAsync(model.BirthCertificateDoc, "birthcert", uploadsFolder, allowPdf: true, maxBytes: 5 * 1024 * 1024);
                if (err != null) return err;
                model.AA_BirthCertificateUrl = url;
            }

            if (model.TransferCertificateDoc != null && model.TransferCertificateDoc.Length > 0)
            {
                var (url, err) = await ValidateAndSaveFileAsync(model.TransferCertificateDoc, "tc", uploadsFolder, allowPdf: true, maxBytes: 5 * 1024 * 1024);
                if (err != null) return err;
                model.AA_TransferCertificateUrl = url;
            }

            if (model.MarksheetDoc != null && model.MarksheetDoc.Length > 0)
            {
                var (url, err) = await ValidateAndSaveFileAsync(model.MarksheetDoc, "marksheet", uploadsFolder, allowPdf: true, maxBytes: 5 * 1024 * 1024);
                if (err != null) return err;
                model.AA_MarksheetUrl = url;
            }

            if (model.NationalIdDoc != null && model.NationalIdDoc.Length > 0)
            {
                var (url, err) = await ValidateAndSaveFileAsync(model.NationalIdDoc, "nationalid", uploadsFolder, allowPdf: true, maxBytes: 5 * 1024 * 1024);
                if (err != null) return err;
                model.AA_NationalIdDocUrl = url;
            }

            return null;
        }

        private static async Task<(string? Url, string? Error)> ValidateAndSaveFileAsync(
            IFormFile file, string prefix, string uploadsFolder, bool allowPdf, long maxBytes)
        {
            if (file.Length <= 0) return (null, "Uploaded file is empty.");
            if (file.Length > maxBytes)
                return (null, $"File '{file.FileName}' exceeds maximum allowed size of {maxBytes / (1024 * 1024)}MB.");

            var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? "";
            var allowedExts = allowPdf
                ? new[] { ".jpg", ".jpeg", ".png", ".webp", ".avif", ".pdf" }
                : new[] { ".jpg", ".jpeg", ".png", ".webp", ".avif" };

            if (Array.IndexOf(allowedExts, ext) < 0)
                return (null, $"Unsupported file extension '{ext}'. Allowed: {string.Join(", ", allowedExts)}.");

            // Magic-byte verification prevents spoofed executables/HTML
            byte[] header = new byte[12];
            using (var sniff = file.OpenReadStream())
            {
                int read = await sniff.ReadAsync(header, 0, header.Length);
                if (!MatchesMagicSignature(ext, header, read))
                    return (null, $"File '{file.FileName}' content signature does not match {ext.TrimStart('.').ToUpperInvariant()} format.");
            }

            var fileName = $"{prefix}_{Guid.NewGuid()}{ext}";
            var filePath = Path.Combine(uploadsFolder, fileName);
            using (var stream = new FileStream(filePath, FileMode.Create))
                await file.CopyToAsync(stream);

            return ($"/uploads/admissions/{fileName}", null);
        }

        private static bool MatchesMagicSignature(string ext, byte[] h, int len)
        {
            if (len < 4) return false;
            return ext switch
            {
                ".jpg" or ".jpeg" => h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
                ".png" => h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47,
                ".pdf" => h[0] == 0x25 && h[1] == 0x50 && h[2] == 0x44 && h[3] == 0x46, // %PDF
                ".webp" => len >= 12 && h[0] == 0x52 && h[1] == 0x49 && h[2] == 0x46 && h[3] == 0x46 && h[8] == 0x57 && h[9] == 0x45,
                ".avif" => len >= 8 && h[4] == 0x66 && h[5] == 0x74 && h[6] == 0x79 && h[7] == 0x70, // ftyp
                _ => false
            };
        }

        public async Task<ServiceResult> UploadAttachmentAsync(Guid id, string docType, IFormFile file, Guid tenantId)
        {
            if (file == null || file.Length == 0) return ServiceResult.Fail("No file provided.");
            tenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId;
            var app = await _repo.GetByIdAsync(id, tenantId);
            if (app == null) return ServiceResult.Fail("Admission application not found.");

            var webRoot = ResolveWebRoot();
            var uploadsFolder = Path.Combine(webRoot, "uploads", "admissions");
            if (!Directory.Exists(uploadsFolder)) Directory.CreateDirectory(uploadsFolder);

            var normalizedType = (docType ?? "").ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
            string prefix = normalizedType switch
            {
                var t when t.Contains("photo") || t.Contains("avatar") || t.Contains("picture") || t.Contains("image") => "photo",
                var t when t.Contains("birth") || t.Contains("dob") => "birthcert",
                var t when t.Contains("tc") || t.Contains("transfer") || t.Contains("migration") => "tc",
                var t when t.Contains("mark") || t.Contains("grade") || t.Contains("score") || t.Contains("result") => "marksheet",
                var t when t.Contains("national") || t.Contains("aadhaar") || t.Contains("aadhar") || t.Contains("id") || t.Contains("nid") => "nationalid",
                _ => "birthcert"
            };

            bool allowPdf = prefix != "photo";
            long maxBytes = prefix == "photo" ? 2 * 1024 * 1024 : 5 * 1024 * 1024;
            var (relativeUrl, err) = await ValidateAndSaveFileAsync(file, prefix, uploadsFolder, allowPdf, maxBytes);
            if (err != null || relativeUrl == null) return ServiceResult.Fail(err ?? "Upload rejected.");

            string? oldUrl = null;
            switch (prefix)
            {
                case "photo": oldUrl = app.AA_StudentPhotoUrl; app.AA_StudentPhotoUrl = relativeUrl; break;
                case "birthcert": oldUrl = app.AA_BirthCertificateUrl; app.AA_BirthCertificateUrl = relativeUrl; break;
                case "tc": oldUrl = app.AA_TransferCertificateUrl; app.AA_TransferCertificateUrl = relativeUrl; break;
                case "marksheet": oldUrl = app.AA_MarksheetUrl; app.AA_MarksheetUrl = relativeUrl; break;
                case "nationalid": oldUrl = app.AA_NationalIdDocUrl; app.AA_NationalIdDocUrl = relativeUrl; break;
            }

            var updated = await _repo.UpdateAsync(app);
            if (!updated) return ServiceResult.Fail("Failed to update application with uploaded attachment.");

            TryDeleteWebFile(oldUrl);
            return ServiceResult.Ok("Document uploaded and attached successfully.", relativeUrl);
        }

        // =========================================================================
        // Automated Email Notifications for Admissions Workflow (Steps 1, 2, 3)
        // =========================================================================

        private async Task SendApplicationSubmittedEmailAsync(AdmissionApplication app, Guid tenantId)
        {
            var recipientEmail = ResolveEmail(app.AA_Email, app.AA_FatherEmail, app.AA_MotherEmail, app.AA_GuardianEmail);
            if (string.IsNullOrWhiteSpace(recipientEmail)) return;

            var config = await _configDAL.GetConfigAsync(tenantId);
            var studentFullName = JoinName(app.AA_FirstName, app.AA_MiddleName, app.AA_LastName);
            var gradeOrCourse = ResolveGradeOrCourse(app.AA_ClassId, app.AA_CourseId);
            var branchName = HardcodedMasterData.GetBranchName(app.AA_BranchId);
            var academicYearName = ResolveAcademicYearName(app.AA_AcademicYearId);

            var subject = $"[IMS ERP] Admission Application Received: #{app.AA_ApplicationNumber} - {studentFullName}";
            var bodyHtml = $@"
<div style='font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",Roboto,Helvetica,Arial,sans-serif; max-width:620px; margin:0 auto; background:#ffffff; border:1px solid #e2e8f0; border-radius:12px; overflow:hidden; box-shadow:0 4px 6px -1px rgba(0,0,0,0.1);'>
    <div style='background:linear-gradient(135deg, #1e293b 0%, #0f172a 100%); padding:28px 24px; text-align:center;'>
        <h2 style='color:#ffffff; margin:0 0 6px 0; font-size:22px; font-weight:700;'>IMS ERP Admissions Portal</h2>
        <span style='background:#3b82f6; color:#ffffff; font-size:12px; font-weight:600; padding:4px 14px; border-radius:20px; text-transform:uppercase; letter-spacing:0.5px;'>Application Received (Step 1 of 3)</span>
    </div>
    <div style='padding:28px 24px;'>
        <h3 style='color:#0f172a; margin-top:0;'>Application Submitted Successfully!</h3>
        <p style='color:#475569; font-size:14px; line-height:1.6;'>
            Dear <strong>{studentFullName}</strong> &amp; Parents,
        </p>
        <p style='color:#475569; font-size:14px; line-height:1.6;'>
            Your admission application has been registered successfully in our system. You can now use your unique <strong>Application Reference Number</strong> below to track your application status in real-time.
        </p>
        
        <!-- Application Reference Card -->
        <div style='background:#f8fafc; border:2px solid #e2e8f0; border-radius:10px; padding:18px; margin:20px 0;'>
            <table style='width:100%; font-size:14px; color:#334155; border-collapse:collapse;'>
                <tr>
                    <td style='padding:6px 0; font-weight:600; width:45%; color:#64748b;'>Application Reference No:</td>
                    <td style='padding:6px 0; font-weight:700; color:#2563eb; font-size:16px; font-family:monospace;'>{app.AA_ApplicationNumber}</td>
                </tr>
                <tr>
                    <td style='padding:6px 0; font-weight:600; color:#64748b;'>Applicant Name:</td>
                    <td style='padding:6px 0; font-weight:600;'>{studentFullName}</td>
                </tr>
                <tr>
                    <td style='padding:6px 0; font-weight:600; color:#64748b;'>Applied Grade / Course:</td>
                    <td style='padding:6px 0;'>{gradeOrCourse}</td>
                </tr>
                <tr>
                    <td style='padding:6px 0; font-weight:600; color:#64748b;'>Campus / Branch:</td>
                    <td style='padding:6px 0;'>{branchName}</td>
                </tr>
                <tr>
                    <td style='padding:6px 0; font-weight:600; color:#64748b;'>Academic Session:</td>
                    <td style='padding:6px 0;'>{academicYearName}</td>
                </tr>
                <tr>
                    <td style='padding:6px 0; font-weight:600; color:#64748b;'>Current Status:</td>
                    <td style='padding:6px 0;'><span style='background:#fef3c7; color:#92400e; padding:3px 10px; border-radius:6px; font-weight:600; font-size:12px;'>Submitted / Under Review</span></td>
                </tr>
            </table>

            <div style='text-align:center; margin-top:16px; padding-top:14px; border-top:1px dashed #cbd5e1;'>
                <a href='/Home/TrackAdmission?appNumber={Uri.EscapeDataString(app.AA_ApplicationNumber ?? "")}' style='display:inline-block; background:#2563eb; color:#ffffff; padding:10px 24px; border-radius:6px; text-decoration:none; font-weight:600; font-size:13px;'>
                    Track Live Application Status &rarr;
                </a>
            </div>
        </div>

        <div style='background:#eff6ff; border-left:4px solid #3b82f6; padding:12px 16px; margin:20px 0; border-radius:0 8px 8px 0;'>
            <h4 style='color:#1e40af; margin:0 0 6px 0; font-size:13px; text-transform:uppercase;'>What Happens Next?</h4>
            <p style='color:#334155; font-size:13px; margin:0; line-height:1.5;'>
                Our admissions committee will review your application details and uploaded documents. Once approved, you will receive an official approval email detailing your <strong>Fee Structure &amp; components</strong> along with the scheduled date range to visit the campus and complete enrolment.
            </p>
        </div>
        
        <p style='color:#64748b; font-size:12px; line-height:1.5; margin-bottom:0;'>
            Please save your Application Number (<strong>{app.AA_ApplicationNumber}</strong>) for all future communications.
        </p>
    </div>
    <div style='background:#f1f5f9; padding:16px 24px; text-align:center; border-top:1px solid #e2e8f0;'>
        <p style='font-size:12px; color:#94a3b8; margin:0;'>&copy; IMS ERP Admissions Portal. Automated notification dispatch.</p>
    </div>
</div>";

            await _emailService.SendEmailAsync(recipientEmail, subject, bodyHtml, config);
        }

        private async Task SendAdmissionApprovalEmailAsync(
            Guid applicationId, 
            string? reviewNotes, 
            DateTime contactStartDate, 
            DateTime contactEndDate, 
            string? contactOfficeNotes, 
            Guid? feeStructureId, 
            Guid tenantId)
        {
            var app = await _repo.GetByIdAsync(applicationId, tenantId);
            if (app == null) return;

            var recipientEmail = ResolveEmail(app.AA_Email, app.AA_FatherEmail, app.AA_MotherEmail, app.AA_GuardianEmail);
            if (string.IsNullOrWhiteSpace(recipientEmail)) return;

            var config = await _configDAL.GetConfigAsync(tenantId);
            var studentFullName = JoinName(app.AA_FirstName, app.AA_MiddleName, app.AA_LastName);
            var gradeOrCourse = ResolveGradeOrCourse(app.AA_ClassId, app.AA_CourseId);
            var branchName = HardcodedMasterData.GetBranchName(app.AA_BranchId);
            var academicYearName = ResolveAcademicYearName(app.AA_AcademicYearId);

            // Fetch Fee Structure & Breakdown
            var targetFsId = feeStructureId ?? app.AA_FeeStructureId;
            string feeStructureTitle = "Standard Academic Fee Structure";
            var feeItems = new List<FeeStructureItemSummaryViewModel>();
            decimal totalFee = 0;

            if (targetFsId.HasValue && targetFsId.Value != Guid.Empty)
            {
                var fs = _masterService.GetById("FeeStructure", targetFsId.Value);
                if (fs != null && fs.TryGetValue("FS_Name", out var fsName) && fsName != null)
                {
                    feeStructureTitle = fsName.ToString()!;
                }

                feeItems = await GetFeeStructureItemsAsync(targetFsId.Value);
                totalFee = feeItems.Sum(x => x.Amount);
            }

            var subject = $"[IMS ERP] Congratulations! Admission Application #{app.AA_ApplicationNumber} Approved - Fee Structure & Enrolment Instructions";
            
            // Build fee items table HTML
            var feeRowsHtml = string.Empty;
            if (feeItems.Count > 0)
            {
                foreach (var item in feeItems)
                {
                    feeRowsHtml += $@"
                    <tr>
                        <td style='padding:8px 12px; border-bottom:1px solid #e2e8f0; color:#1e293b; font-size:13px;'>{item.FeeCategoryName}</td>
                        <td style='padding:8px 12px; border-bottom:1px solid #e2e8f0; text-align:center; color:#64748b; font-size:12px;'>{(item.IsMandatory ? "<span style='color:#059669; font-weight:600;'>Mandatory</span>" : "<span style='color:#6b7280;'>Optional</span>")}</td>
                        <td style='padding:8px 12px; border-bottom:1px solid #e2e8f0; text-align:right; font-weight:600; color:#0f172a; font-size:13px;'>Rs. {item.Amount:N2}</td>
                    </tr>";
                }
            }
            else
            {
                feeRowsHtml = @"
                <tr>
                    <td colspan='3' style='padding:10px 12px; text-align:center; color:#64748b; font-size:13px;'>Standard Tuition &amp; Academic Charges Applicable. Please contact admissions office for full component schedule.</td>
                </tr>";
            }

            var bodyHtml = $@"
<div style='font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",Roboto,Helvetica,Arial,sans-serif; max-width:620px; margin:0 auto; background:#ffffff; border:1px solid #e2e8f0; border-radius:12px; overflow:hidden; box-shadow:0 4px 6px -1px rgba(0,0,0,0.1);'>
    <div style='background:linear-gradient(135deg, #059669 0%, #047857 100%); padding:28px 24px; text-align:center;'>
        <h2 style='color:#ffffff; margin:0 0 6px 0; font-size:22px; font-weight:700;'>IMS ERP Admissions Office</h2>
        <span style='background:#ffffff; color:#047857; font-size:12px; font-weight:700; padding:4px 14px; border-radius:20px; text-transform:uppercase; letter-spacing:0.5px;'>Application Approved (Step 2 of 3) &#10004;</span>
    </div>
    <div style='padding:28px 24px;'>
        <h3 style='color:#065f46; margin-top:0;'>Congratulations! Your Application has been Approved</h3>
        <p style='color:#334155; font-size:14px; line-height:1.6;'>
            Dear <strong>{studentFullName}</strong> &amp; Parents,
        </p>
        <p style='color:#334155; font-size:14px; line-height:1.6;'>
            We are pleased to inform you that your admission application <strong style='color:#059669;'>#{app.AA_ApplicationNumber}</strong> has been verified and <strong style='color:#059669;'>APPROVED</strong> for admission into <strong>{gradeOrCourse}</strong> at <strong>{branchName}</strong> for Academic Session <strong>{academicYearName}</strong>.
        </p>
        
        <!-- Action Timeline / Contact Window Box -->
        <div style='background:#fffbeb; border:2px solid #f59e0b; border-radius:10px; padding:16px 18px; margin:22px 0;'>
            <div style='display:flex; align-items:center; margin-bottom:8px;'>
                <span style='background:#f59e0b; color:#ffffff; font-size:11px; font-weight:700; padding:2px 8px; border-radius:4px; text-transform:uppercase; letter-spacing:0.5px;'>Action Required</span>
                <span style='color:#92400e; font-weight:700; font-size:14px; margin-left:8px;'>Contact School &amp; Complete Enrolment</span>
            </div>
            <p style='color:#78350f; font-size:13px; line-height:1.5; margin:0 0 10px 0;'>
                Please contact our Admissions Desk / School Office within the scheduled date range below to complete document verification, fee payment, and final student enrolment:
            </p>
            <div style='background:#ffffff; border:1px solid #fde68a; border-radius:6px; padding:10px 14px; text-align:center;'>
                <span style='color:#92400e; font-size:12px; font-weight:600; display:block;'>OFFICIAL PAYMENT &amp; ENROLMENT WINDOW:</span>
                <span style='color:#b45309; font-size:16px; font-weight:800; font-family:monospace;'>
                    {contactStartDate:dd-MMM-yyyy} &nbsp; to &nbsp; {contactEndDate:dd-MMM-yyyy}
                </span>
            </div>
            {(string.IsNullOrWhiteSpace(contactOfficeNotes) ? "" : $"<p style='color:#92400e; font-size:12px; margin:8px 0 0 0;'><em>Note: {contactOfficeNotes}</em></p>")}
        </div>

        <!-- Approved Fee Structure Breakdown Box -->
        <div style='background:#f8fafc; border:1px solid #e2e8f0; border-radius:10px; overflow:hidden; margin:22px 0;'>
            <div style='background:#f1f5f9; padding:10px 16px; border-bottom:1px solid #e2e8f0; display:flex; justify-content:space-between; align-items:center;'>
                <strong style='color:#0f172a; font-size:13px; text-transform:uppercase; letter-spacing:0.5px;'>Fee Structure Breakdown: {feeStructureTitle}</strong>
            </div>
            <table style='width:100%; border-collapse:collapse;'>
                <thead>
                    <tr style='background:#f8fafc;'>
                        <th style='padding:8px 12px; text-align:left; font-size:12px; color:#64748b; font-weight:600; border-bottom:1px solid #e2e8f0;'>Fee Component</th>
                        <th style='padding:8px 12px; text-align:center; font-size:12px; color:#64748b; font-weight:600; border-bottom:1px solid #e2e8f0;'>Type</th>
                        <th style='padding:8px 12px; text-align:right; font-size:12px; color:#64748b; font-weight:600; border-bottom:1px solid #e2e8f0;'>Amount</th>
                    </tr>
                </thead>
                <tbody>
                    {feeRowsHtml}
                </tbody>
                {(totalFee > 0 ? $@"
                <tfoot>
                    <tr style='background:#f0fdf4;'>
                        <td colspan='2' style='padding:10px 12px; font-weight:700; color:#065f46; font-size:14px;'>Total Admission &amp; Enrolment Fee Payable:</td>
                        <td style='padding:10px 12px; text-align:right; font-weight:800; color:#059669; font-size:15px;'>Rs. {totalFee:N2}</td>
                    </tr>
                </tfoot>" : "")}
            </table>
        </div>

        <!-- Next Steps Checklist -->
        <div style='background:#f8fafc; border-left:4px solid #059669; padding:14px 16px; margin:20px 0; border-radius:0 8px 8px 0;'>
            <h4 style='color:#0f172a; margin:0 0 8px 0; font-size:14px;'>Checklist to Bring for Final Enrollment:</h4>
            <ol style='margin:0; padding-left:20px; color:#475569; font-size:13px; line-height:1.6;'>
                <li><strong>Original Certificates:</strong> Birth Certificate, Transfer Certificate (TC/Migration), and Previous Marksheet/Grade Report.</li>
                <li><strong>Identification:</strong> Student &amp; Parent Identity Proof (Aadhaar / Passport / Voter ID).</li>
                <li><strong>Photographs:</strong> 4 recent passport-size photographs of the student.</li>
                <li><strong>Fee Payment:</strong> Payable via Cash, Bank Transfer, Demand Draft, or UPI / Card POS at the school accounts desk.</li>
            </ol>
        </div>

        {(string.IsNullOrWhiteSpace(reviewNotes) ? "" : $@"
        <div style='background:#f8fafc; border:1px solid #e2e8f0; border-radius:8px; padding:12px 16px; margin:16px 0;'>
            <span style='color:#64748b; font-size:12px; font-weight:600; display:block;'>Reviewer / Committee Remarks:</span>
            <span style='color:#1e293b; font-size:13px;'>{reviewNotes}</span>
        </div>")}

        <p style='color:#64748b; font-size:13px; line-height:1.6; margin-bottom:0;'>
            If you have any questions or require assistance with payment schedules, please contact our Campus Admissions Desk.
        </p>
    </div>
    <div style='background:#f1f5f9; padding:16px 24px; text-align:center; border-top:1px solid #e2e8f0;'>
        <p style='font-size:12px; color:#94a3b8; margin:0;'>&copy; IMS ERP Admissions Portal. Automated notification dispatch.</p>
    </div>
</div>";

            await _emailService.SendEmailAsync(recipientEmail, subject, bodyHtml, config);
        }

        private async Task SendStudentEnrollmentCredentialsEmailAsync(
            AdmissionApplication app, 
            Guid studentId, 
            Enrollment enrollment, 
            AdmissionEnrollViewModel enrollVm,
            decimal totalFeeAmount,
            decimal paidAmount,
            string receiptNumber,
            Guid tenantId,
            string? generatedPortalPassword = null)
        {
            var student = await _studentDAL.GetByIdAsync(studentId, tenantId);
            if (student == null) return;

            var recipientEmail = ResolveEmail(student.S_Email, app.AA_Email, app.AA_FatherEmail, app.AA_MotherEmail, app.AA_GuardianEmail);
            if (string.IsNullOrWhiteSpace(recipientEmail)) return;

            var config = await _configDAL.GetConfigAsync(tenantId);
            var studentFullName = JoinName(student.S_FirstName, student.S_MiddleName, student.S_LastName);
            var className = HardcodedMasterData.GetClassName(student.S_ClassId);
            var sectionName = HardcodedMasterData.GetSectionName(enrollment.E_SectionId);
            var branchName = HardcodedMasterData.GetBranchName(student.S_BranchId);
            var academicYearName = ResolveAcademicYearName(enrollment.E_AcademicYearId);

            var loginIdentifier = !string.IsNullOrWhiteSpace(student.S_Email) ? student.S_Email : student.S_StudentCode;
            decimal balanceAmount = totalFeeAmount >= paidAmount ? (totalFeeAmount - paidAmount) : 0;
            string paymentStatusText = balanceAmount == 0 && paidAmount > 0 ? "Fully Paid" : (paidAmount > 0 ? "Partially Paid" : "Payment Pending");

            var subject = $"[IMS ERP] Welcome to Campus! Enrolment Confirmed, Fee Receipt & Portal Credentials - {studentFullName}";
            var bodyHtml = $@"
<div style='font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",Roboto,Helvetica,Arial,sans-serif; max-width:620px; margin:0 auto; background:#ffffff; border:1px solid #e2e8f0; border-radius:12px; overflow:hidden; box-shadow:0 4px 6px -1px rgba(0,0,0,0.1);'>
    <div style='background:linear-gradient(135deg, #1d4ed8 0%, #1e40af 100%); padding:28px 24px; text-align:center;'>
        <h2 style='color:#ffffff; margin:0 0 6px 0; font-size:22px; font-weight:700;'>IMS ERP Academic Management</h2>
        <span style='background:#38bdf8; color:#0f172a; font-size:12px; font-weight:700; padding:4px 14px; border-radius:20px; text-transform:uppercase; letter-spacing:0.5px;'>Enrolment &amp; Payment Complete (Step 3 of 3) &#10004;</span>
    </div>
    <div style='padding:28px 24px;'>
        <h3 style='color:#1e3a8a; margin-top:0;'>Welcome to the Campus Community!</h3>
        <p style='color:#334155; font-size:14px; line-height:1.6;'>
            Dear <strong>{studentFullName}</strong> &amp; Parents,
        </p>
        <p style='color:#334155; font-size:14px; line-height:1.6;'>
            We are thrilled to welcome you! Your fee payment has been acknowledged and your academic enrolment is now <strong style='color:#1d4ed8;'>OFFICIALLY CONFIRMED</strong>. Below are your official student profile details, fee receipt information, and your student portal credentials.
        </p>

        <!-- Credentials Highlight Box -->
        <div style='background:#eff6ff; border:2px solid #3b82f6; border-radius:10px; padding:18px; margin:22px 0;'>
            <div style='display:flex; justify-content:space-between; align-items:center; margin-bottom:12px; border-bottom:1px solid #bfdbfe; padding-bottom:8px;'>
                <h4 style='color:#1d4ed8; margin:0; font-size:15px; text-transform:uppercase; letter-spacing:0.5px;'>Your Student Portal Credentials</h4>
                <span style='background:#2563eb; color:#ffffff; font-size:11px; font-weight:700; padding:2px 8px; border-radius:4px;'>PORTAL ACCESS</span>
            </div>
            <table style='width:100%; font-size:14px; color:#1e293b; border-collapse:collapse;'>
                <tr>
                    <td style='padding:6px 0; font-weight:600; width:44%; color:#475569;'>Login Username / Email:</td>
                    <td style='padding:6px 0; font-weight:700; color:#1d4ed8; font-family:monospace; font-size:14px;'>{loginIdentifier}</td>
                </tr>
                <tr>
                    <td style='padding:6px 0; font-weight:600; color:#475569;'>Portal Password:</td>
                    <td style='padding:6px 0;'><span style='font-weight:700; color:#0f172a; font-family:monospace; font-size:14px; background:#dbeafe; padding:2px 8px; border-radius:4px;'>{(!string.IsNullOrWhiteSpace(generatedPortalPassword) ? System.Net.WebUtility.HtmlEncode(generatedPortalPassword) : "Existing portal password retained (use Forgot Password if needed)")}</span></td>
                </tr>
                <tr>
                    <td style='padding:6px 0; font-weight:600; color:#475569;'>Student User ID / Code:</td>
                    <td style='padding:6px 0; font-weight:700; color:#0f172a; font-family:monospace;'>{student.S_StudentCode}</td>
                </tr>
                <tr>
                    <td style='padding:6px 0; font-weight:600; color:#475569;'>Admission Number:</td>
                    <td style='padding:6px 0; font-weight:600;'>{student.S_AdmissionNumber}</td>
                </tr>
                <tr>
                    <td style='padding:6px 0; font-weight:600; color:#475569;'>Enrollment Number:</td>
                    <td style='padding:6px 0; font-weight:600;'>{enrollment.E_EnrollmentNumber}</td>
                </tr>
            </table>

            <div style='text-align:center; margin-top:18px;'>
                <a href='/Student/Login' style='display:inline-block; background:#2563eb; color:#ffffff; padding:12px 28px; border-radius:8px; text-decoration:none; font-weight:700; font-size:14px;'>
                    Log In to Student &amp; Guardian Portal &rarr;
                </a>
            </div>
            <p style='font-size:12px; color:#64748b; text-align:center; margin:10px 0 0 0;'>
                Direct Portal URL: <strong>/Student/Login</strong>
            </p>
        </div>

        <!-- Fee Payment Receipt Box -->
        <div style='background:#f0fdf4; border:1px solid #86efac; border-radius:10px; padding:16px; margin:22px 0;'>
            <h4 style='color:#166534; margin:0 0 10px 0; font-size:14px; text-transform:uppercase; letter-spacing:0.5px;'>Fee Payment Confirmation</h4>
            <table style='width:100%; font-size:13px; color:#1e293b; border-collapse:collapse;'>
                <tr>
                    <td style='padding:4px 0; font-weight:600; width:45%; color:#64748b;'>Receipt / Transaction No:</td>
                    <td style='padding:4px 0; font-weight:700; color:#15803d; font-family:monospace;'>{receiptNumber}</td>
                </tr>
                <tr>
                    <td style='padding:4px 0; font-weight:600; color:#64748b;'>Amount Paid:</td>
                    <td style='padding:4px 0; font-weight:700; color:#15803d;'>Rs. {paidAmount:N2}</td>
                </tr>
                <tr>
                    <td style='padding:4px 0; font-weight:600; color:#64748b;'>Payment Method:</td>
                    <td style='padding:4px 0;'>{(enrollVm.PaymentMethod ?? "Cash")}</td>
                </tr>
                <tr>
                    <td style='padding:4px 0; font-weight:600; color:#64748b;'>Payment Date:</td>
                    <td style='padding:4px 0;'>{(enrollVm.PaymentDate ?? DateTime.Today):dd-MMM-yyyy}</td>
                </tr>
                <tr>
                    <td style='padding:4px 0; font-weight:600; color:#64748b;'>Fee Status:</td>
                    <td style='padding:4px 0;'><span style='background:#dcfce7; color:#15803d; font-weight:700; padding:2px 8px; border-radius:4px; font-size:12px;'>{paymentStatusText}</span></td>
                </tr>
                {(balanceAmount > 0 ? $@"
                <tr>
                    <td style='padding:4px 0; font-weight:600; color:#b91c1c;'>Remaining Balance Due:</td>
                    <td style='padding:4px 0; font-weight:700; color:#b91c1c;'>Rs. {balanceAmount:N2}</td>
                </tr>" : "")}
            </table>
        </div>

        <!-- Academic Allocation Box -->
        <div style='background:#f8fafc; border:1px solid #e2e8f0; border-radius:8px; padding:16px; margin:20px 0;'>
            <h4 style='color:#0f172a; margin:0 0 10px 0; font-size:14px;'>Academic Allocation Details</h4>
            <table style='width:100%; font-size:13px; color:#334155; border-collapse:collapse;'>
                <tr>
                    <td style='padding:4px 0; font-weight:600; width:45%; color:#64748b;'>Enrolled Class / Grade:</td>
                    <td style='padding:4px 0; font-weight:600;'>{className}</td>
                </tr>
                <tr>
                    <td style='padding:4px 0; font-weight:600; color:#64748b;'>Section &amp; Roll No:</td>
                    <td style='padding:4px 0;'>Section {sectionName} {(string.IsNullOrWhiteSpace(enrollment.E_RollNumber) ? "" : $"(Roll #{enrollment.E_RollNumber})")}</td>
                </tr>
                <tr>
                    <td style='padding:4px 0; font-weight:600; color:#64748b;'>Campus / Branch:</td>
                    <td style='padding:4px 0;'>{branchName}</td>
                </tr>
                <tr>
                    <td style='padding:4px 0; font-weight:600; color:#64748b;'>Academic Session:</td>
                    <td style='padding:4px 0;'>{academicYearName}</td>
                </tr>
            </table>
        </div>

        <!-- Student Portal Features -->
        <div style='margin:20px 0; color:#475569; font-size:13px; line-height:1.6;'>
            <p style='margin:0 0 6px 0; font-weight:600; color:#0f172a;'>Through your Student &amp; Guardian Portal, you can:</p>
            <ul style='margin:0; padding-left:20px;'>
                <li>Check daily class timetable and schedules</li>
                <li>Monitor live attendance records</li>
                <li>Submit home tasks and download study materials</li>
                <li>View exam results and download digital report cards</li>
                <li>Track fee invoices and download official payment receipts</li>
            </ul>
        </div>

        <p style='color:#e11d48; font-size:12px; font-weight:600; margin:16px 0 0 0;'>
            &#9888; Security Tip: For your security, please update your temporary password immediately after logging in.
        </p>
    </div>
    <div style='background:#f1f5f9; padding:16px 24px; text-align:center; border-top:1px solid #e2e8f0;'>
        <p style='font-size:12px; color:#94a3b8; margin:0;'>&copy; IMS ERP Academic Management. Automated portal dispatch.</p>
    </div>
</div>";

            await _emailService.SendEmailAsync(recipientEmail, subject, bodyHtml, config);
        }

        private static string? ResolveEmail(params string?[] emails)
        {
            foreach (var email in emails)
            {
                if (!string.IsNullOrWhiteSpace(email) && email.Contains("@"))
                    return email.Trim();
            }
            return null;
        }

        private string ResolveGradeOrCourse(Guid? classId, Guid? courseId)
        {
            if (classId.HasValue)
            {
                var name = HardcodedMasterData.GetClassName(classId.Value);
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            if (courseId.HasValue)
            {
                var c = _masterService.GetById("Course", courseId.Value);
                if (c != null && c.TryGetValue("C_Name", out var cName) && cName != null)
                    return cName.ToString();
            }
            return "General Academic";
        }

        private string ResolveAcademicYearName(Guid? academicYearId)
        {
            if (academicYearId.HasValue)
            {
                var ay = _masterService.GetById("AcademicYear", academicYearId.Value);
                if (ay != null && ay.TryGetValue("AY_Name", out var ayName) && ayName != null)
                    return ayName.ToString();
            }
            return DateTime.Now.Year.ToString() + "-" + (DateTime.Now.Year + 1);
        }

        private static string JoinName(string? first, string? middle, string? last)
        {
            var parts = new[] { first, middle, last }.Where(s => !string.IsNullOrWhiteSpace(s));
            var full = string.Join(" ", parts);
            return string.IsNullOrWhiteSpace(full) ? "Student" : full;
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

                // Hide inactive masters unless currently selected
                bool isInactive = false;
                var isActiveEntry = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_IsActive", StringComparison.OrdinalIgnoreCase));
                if (isActiveEntry.Key != null && bool.TryParse(isActiveEntry.Value?.ToString(), out var activeFlag) && !activeFlag)
                    isInactive = true;
                var statusEntry = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_Status", StringComparison.OrdinalIgnoreCase));
                if (statusEntry.Key != null && string.Equals(statusEntry.Value?.ToString(), "inactive", StringComparison.OrdinalIgnoreCase))
                    isInactive = true;
                if (isInactive && !string.Equals(id, selectedValue, StringComparison.OrdinalIgnoreCase))
                    continue;

                string? displayName = null;
                var nameEntry = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_Name"));
                if (nameEntry.Value != null) displayName = nameEntry.Value.ToString();

                if (string.IsNullOrEmpty(displayName))
                {
                    var firstName = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_FirstName")).Value?.ToString() ?? "";
                    var lastName = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_LastName")).Value?.ToString() ?? "";
                    displayName = $"{firstName} {lastName}".Trim();
                }

                if (string.IsNullOrEmpty(displayName))
                    displayName = item.Values.ElementAtOrDefault(1)?.ToString() ?? id;

                list.Add(new SelectListItem { Value = id, Text = displayName, Selected = id == selectedValue });
            }
            return list;
        }

        private void EnsureDefaultAcademicContext(AdmissionApplicationFormViewModel model)
        {
            if (!model.AA_AcademicYearId.HasValue || model.AA_AcademicYearId == Guid.Empty)
            {
                var years = _masterService.GetAll("AcademicYear");
                var activeYear = years?.FirstOrDefault(y =>
                    (y.TryGetValue("AY_IsCurrent", out var curr) && (curr?.ToString() == "True" || curr?.ToString() == "1")) ||
                    (y.TryGetValue("AY_IsActive", out var act) && act?.ToString() == "True"))
                    ?? years?.FirstOrDefault();
                if (activeYear != null && activeYear.TryGetValue("AY_Id", out var yId) && Guid.TryParse(yId?.ToString(), out var gYear))
                    model.AA_AcademicYearId = gYear;
                else if (_windowService != null)
                    model.AA_AcademicYearId = _windowService.ResolveDefaultAcademicYearIdAsync(HardcodedMasterData.CurrentTenantId).GetAwaiter().GetResult();
            }

            if (!model.AA_BranchId.HasValue || model.AA_BranchId == Guid.Empty)
            {
                var branches = _masterService.GetAll("Branch");
                var firstActive = branches?.FirstOrDefault(b =>
                    !b.TryGetValue("B_Status", out var st) || !string.Equals(st?.ToString(), "inactive", StringComparison.OrdinalIgnoreCase));
                if (firstActive != null && firstActive.TryGetValue("B_Id", out var bId) && Guid.TryParse(bId?.ToString(), out var gBranch))
                    model.AA_BranchId = gBranch;
                else
                    model.AA_BranchId = HardcodedMasterData.Branches[0].Id;
            }
        }

        private static string? ValidateApplicationForm(AdmissionApplicationFormViewModel model, bool isDraft)
        {
            if (isDraft)
            {
                if (string.IsNullOrWhiteSpace(model.AA_FirstName) && string.IsNullOrWhiteSpace(model.AA_Phone))
                    return "Please enter at least the Applicant First Name or Mobile Phone before saving a draft.";
            }
            else
            {
                if (string.IsNullOrWhiteSpace(model.AA_FirstName) || string.IsNullOrWhiteSpace(model.AA_LastName))
                    return "Student First Name and Last Name are required.";
                if (string.IsNullOrWhiteSpace(model.AA_Phone))
                    return "Primary Contact Phone is required.";
                if (!model.AA_DateOfBirth.HasValue)
                    return "Date of Birth is required.";
                if (model.AA_DateOfBirth.Value.Date >= DateTime.Today)
                    return "Date of Birth cannot be today or in the future.";
                if (string.IsNullOrWhiteSpace(model.AA_Gender))
                    return "Gender is required.";
            }

            if (!string.IsNullOrWhiteSpace(model.AA_Phone) && !Regex.IsMatch(model.AA_Phone.Trim(), @"^[0-9+\-\s]{7,15}$"))
                return "Primary Contact Phone must be 7 to 15 digits.";

            if (!string.IsNullOrWhiteSpace(model.AA_FatherPhone) && !Regex.IsMatch(model.AA_FatherPhone.Trim(), @"^[0-9+\-\s]{7,15}$"))
                return "Father's Phone must be 7 to 15 digits.";

            if (!string.IsNullOrWhiteSpace(model.AA_MotherPhone) && !Regex.IsMatch(model.AA_MotherPhone.Trim(), @"^[0-9+\-\s]{7,15}$"))
                return "Mother's Phone must be 7 to 15 digits.";

            if (!string.IsNullOrWhiteSpace(model.AA_Email) && !IsValidEmail(model.AA_Email))
                return "Please provide a valid Student Email address.";

            if (!string.IsNullOrWhiteSpace(model.AA_AadhaarNumber))
            {
                var aadhaarClean = Regex.Replace(model.AA_AadhaarNumber, @"\s+", "");
                if (!Regex.IsMatch(aadhaarClean, @"^\d{12}$"))
                    return "Aadhaar Number must be exactly 12 digits.";
            }

            if (!string.IsNullOrWhiteSpace(model.AA_PostalCode) && !Regex.IsMatch(model.AA_PostalCode.Trim(), @"^\d{6}$"))
                return "PIN / Postal Code must be a valid 6-digit Indian postal code.";

            return null;
        }

        private string? ValidateAgeEligibility(DateTime dob, Guid? courseId, Guid? classId)
        {
            var classLabel = ResolveGradeOrCourse(classId, courseId)?.ToLowerInvariant() ?? "";
            if (string.IsNullOrWhiteSpace(classLabel) || classLabel == "general academic") return null;

            // Calculate age on April 1 of current academic calendar year (or admission date)
            var refDate = new DateTime(DateTime.Today.Year, 4, 1);
            var ageYears = (refDate - dob.Date).TotalDays / 365.2425;

            (double Min, double Max)? range = classLabel switch
            {
                var c when c.Contains("nursery") => (2.5, 5.5),
                var c when c.Contains("lkg") => (3.5, 6.5),
                var c when c.Contains("ukg") => (4.5, 7.5),
                var c when c.Contains("class xii") || c.Contains("xii") => (15.5, 20.5),
                var c when c.Contains("class xi") || c.Contains("xi") => (14.5, 19.5),
                var c when c.Contains("class x") => (13.5, 18.5),
                var c when c.Contains("class ix") || c.Contains("ix") => (12.5, 17.5),
                var c when c.Contains("class viii") || c.Contains("viii") => (11.5, 16.5),
                var c when c.Contains("class vii") || c.Contains("vii") => (10.5, 15.5),
                var c when c.Contains("class vi") || c.Contains("vi") => (9.5, 14.5),
                var c when c.Contains("class v") => (8.5, 13.5),
                var c when c.Contains("class iv") => (7.5, 12.5),
                var c when c.Contains("class iii") => (6.5, 11.5),
                var c when c.Contains("class ii") => (5.5, 10.5),
                var c when c.Contains("class i") => (4.8, 9.5),
                _ => null
            };

            if (range.HasValue && (ageYears < range.Value.Min || ageYears > range.Value.Max))
            {
                return $"Age eligibility mismatch: applicant age ({ageYears:0.0} yrs) does not satisfy the allowed {range.Value.Min:0.#}–{range.Value.Max:0.#} yrs range for '{ResolveGradeOrCourse(classId, courseId)}'.";
            }
            return null;
        }

        private static bool IsValidEmail(string email)
        {
            try
            {
                var addr = new MailAddress(email.Trim());
                return addr.Address == email.Trim();
            }
            catch { return false; }
        }

        private static string NormalizeReviewStatus(string? status)
        {
            var s = (status ?? "Approved").Trim().ToLowerInvariant();
            return s switch
            {
                "draft" => "Draft",
                "submitted" => "Submitted",
                "under_review" or "under review" or "underreview" => "UnderReview",
                "approved" => "Approved",
                "waitlisted" or "waitlist" => "Waitlisted",
                "rejected" => "Rejected",
                "cancelled" or "canceled" => "Cancelled",
                "enrolled" => "Enrolled",
                _ => "UnderReview"
            };
        }

        private static bool IsValidStatusTransition(string current, string target)
        {
            var cur = NormalizeReviewStatus(current);
            if (cur == target) return true;
            if (cur == "Enrolled") return false; // Must use WithdrawAdmission instead

            return cur switch
            {
                "Draft" => target is "Submitted" or "Cancelled",
                "Submitted" => target is "UnderReview" or "Approved" or "Waitlisted" or "Rejected" or "Cancelled",
                "UnderReview" => target is "Approved" or "Waitlisted" or "Rejected" or "Cancelled",
                "Waitlisted" => target is "Approved" or "UnderReview" or "Rejected" or "Cancelled",
                "Approved" => target is "Waitlisted" or "Rejected" or "Cancelled" or "UnderReview",
                "Rejected" => target is "UnderReview" or "Waitlisted" or "Cancelled",
                "Cancelled" => target is "Draft" or "Submitted",
                _ => true
            };
        }

        private static List<DocumentVerificationItemViewModel> BuildDocumentChecklist(AdmissionApplication a)
        {
            var saved = new Dictionary<string, DocumentVerificationItemViewModel>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(a.AA_DocumentVerificationJson))
            {
                try
                {
                    var parsed = JsonSerializer.Deserialize<List<DocumentVerificationItemViewModel>>(a.AA_DocumentVerificationJson);
                    if (parsed != null)
                        foreach (var p in parsed)
                            saved[p.DocKey] = p;
                }
                catch { }
            }

            var defs = new (string Key, string Label, string? Url)[]
            {
                ("Photo", "Student Photograph", a.AA_StudentPhotoUrl),
                ("BirthCertificate", "Birth Certificate", a.AA_BirthCertificateUrl),
                ("TransferCertificate", "Transfer Certificate (TC)", a.AA_TransferCertificateUrl),
                ("Marksheet", "Previous Marksheet / Report Card", a.AA_MarksheetUrl),
                ("NationalId", "Aadhaar / National ID Proof", a.AA_NationalIdDocUrl)
            };

            return defs.Select(d =>
            {
                saved.TryGetValue(d.Key, out var prev);
                return new DocumentVerificationItemViewModel
                {
                    DocKey = d.Key,
                    Label = d.Label,
                    Url = d.Url,
                    IsVerified = prev?.IsVerified ?? false,
                    Status = prev?.Status ?? (string.IsNullOrWhiteSpace(d.Url) ? "NotUploaded" : "Pending"),
                    Remarks = prev?.Remarks,
                    VerifiedAt = prev?.VerifiedAt
                };
            }).ToList();
        }

        private static List<GuardianLinkInput> BuildGuardianInputs(AdmissionApplication app)
        {
            var list = new List<GuardianLinkInput>();
            if (!string.IsNullOrWhiteSpace(app.AA_FatherName))
            {
                list.Add(new GuardianLinkInput
                {
                    FirstName = app.AA_FatherName.Trim(),
                    LastName = "",
                    Phone = !string.IsNullOrWhiteSpace(app.AA_FatherPhone) ? app.AA_FatherPhone.Trim() : app.AA_Phone,
                    Email = app.AA_FatherEmail,
                    Occupation = app.AA_FatherOccupation,
                    Relation = "Father",
                    IsPrimary = true
                });
            }
            if (!string.IsNullOrWhiteSpace(app.AA_MotherName))
            {
                list.Add(new GuardianLinkInput
                {
                    FirstName = app.AA_MotherName.Trim(),
                    LastName = "",
                    Phone = !string.IsNullOrWhiteSpace(app.AA_MotherPhone) ? app.AA_MotherPhone.Trim() : app.AA_Phone,
                    Email = app.AA_MotherEmail,
                    Occupation = app.AA_MotherOccupation,
                    Relation = "Mother",
                    IsPrimary = list.Count == 0
                });
            }
            if (!string.IsNullOrWhiteSpace(app.AA_GuardianName) && list.Count == 0)
            {
                list.Add(new GuardianLinkInput
                {
                    FirstName = app.AA_GuardianName.Trim(),
                    LastName = "",
                    Phone = !string.IsNullOrWhiteSpace(app.AA_GuardianPhone) ? app.AA_GuardianPhone.Trim() : app.AA_Phone,
                    Email = app.AA_GuardianEmail,
                    Occupation = app.AA_GuardianOccupation,
                    Relation = !string.IsNullOrWhiteSpace(app.AA_GuardianRelation) ? app.AA_GuardianRelation : "Guardian",
                    IsPrimary = true
                });
            }
            return list;
        }

        private Task<Guid?> ResolvePaymentMethodIdAsync(Guid tenantId, string? methodName)
        {
            try
            {
                var methods = _masterService.GetAll("PaymentMethod");
                if (methods != null && methods.Count > 0)
                {
                    var target = string.IsNullOrWhiteSpace(methodName) ? "Cash" : methodName.Trim();
                    var matched = methods.FirstOrDefault(m =>
                        (m.TryGetValue("PM_Name", out var n) && n?.ToString()?.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (m.TryGetValue("PM_Type", out var t) && t?.ToString()?.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0));
                    var entry = matched ?? methods.FirstOrDefault();
                    if (entry != null && entry.TryGetValue("PM_Id", out var idObj) && Guid.TryParse(idObj?.ToString(), out var gid))
                        return Task.FromResult<Guid?>(gid);
                }
            }
            catch { }
            return Task.FromResult<Guid?>(null);
        }

        private static void TryDeleteWebFile(string? relativeUrl)
        {
            if (string.IsNullOrWhiteSpace(relativeUrl)) return;
            try
            {
                var webRoot = ResolveWebRoot();
                var full = Path.GetFullPath(Path.Combine(webRoot, relativeUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
                if (full.StartsWith(webRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                    File.Delete(full);
            }
            catch { }
        }

        private static AdmissionApplication MapToEntity(AdmissionApplicationFormViewModel m, Guid tenantId, Guid id) => new()
        {
            AA_Id = id != Guid.Empty ? id : Guid.NewGuid(),
            AA_TenantId = tenantId != Guid.Empty ? tenantId : HardcodedMasterData.CurrentTenantId,
            AA_BranchId = m.AA_BranchId.HasValue && m.AA_BranchId.Value != Guid.Empty ? m.AA_BranchId.Value : HardcodedMasterData.Branches[0].Id,
            AA_AcademicYearId = m.AA_AcademicYearId.HasValue && m.AA_AcademicYearId.Value != Guid.Empty ? m.AA_AcademicYearId.Value : new Guid("33333333-3333-3333-3333-333333333303"),
            AA_ApplicationNumber = m.AA_ApplicationNumber,

            AA_AdmissionType = AdmissionFeeCalculator.NormalizeAdmissionType(m.AA_AdmissionType),
            AA_ExistingStudentId = m.AA_ExistingStudentId,
            AA_IsDraft = m.AA_IsDraft,

            AA_FirstName = m.AA_FirstName?.Trim() ?? "",
            AA_MiddleName = m.AA_MiddleName?.Trim(),
            AA_LastName = m.AA_LastName?.Trim() ?? "",
            AA_DateOfBirth = m.AA_DateOfBirth,
            AA_Gender = m.AA_Gender,
            AA_BloodGroup = m.AA_BloodGroup,
            AA_Nationality = m.AA_Nationality,
            AA_Category = m.AA_Category,
            AA_Religion = m.AA_Religion,
            AA_AadhaarNumber = m.AA_AadhaarNumber?.Trim(),
            AA_EmergencyContactName = m.AA_EmergencyContactName?.Trim(),
            AA_EmergencyContactPhone = m.AA_EmergencyContactPhone?.Trim(),
            AA_Email = m.AA_Email?.Trim(),
            AA_Phone = m.AA_Phone?.Trim() ?? "",

            AA_FatherName = m.AA_FatherName?.Trim(),
            AA_FatherPhone = m.AA_FatherPhone?.Trim(),
            AA_FatherOccupation = m.AA_FatherOccupation?.Trim(),
            AA_FatherEmail = m.AA_FatherEmail?.Trim(),

            AA_MotherName = m.AA_MotherName?.Trim(),
            AA_MotherPhone = m.AA_MotherPhone?.Trim(),
            AA_MotherOccupation = m.AA_MotherOccupation?.Trim(),
            AA_MotherEmail = m.AA_MotherEmail?.Trim(),

            AA_GuardianName = m.AA_GuardianName?.Trim(),
            AA_GuardianPhone = m.AA_GuardianPhone?.Trim(),
            AA_GuardianRelation = m.AA_GuardianRelation,
            AA_GuardianEmail = m.AA_GuardianEmail?.Trim(),
            AA_GuardianOccupation = m.AA_GuardianOccupation?.Trim(),

            AA_AddressLine1 = m.AA_AddressLine1?.Trim(),
            AA_AddressLine2 = m.AA_AddressLine2?.Trim(),
            AA_City = m.AA_City?.Trim(),
            AA_State = m.AA_State?.Trim(),
            AA_PostalCode = m.AA_PostalCode?.Trim(),
            AA_Country = m.AA_Country?.Trim(),
            AA_SameAsCurrentAddress = m.AA_SameAsCurrentAddress,
            AA_PermAddressLine1 = m.AA_PermAddressLine1?.Trim(),
            AA_PermAddressLine2 = m.AA_PermAddressLine2?.Trim(),
            AA_PermCity = m.AA_PermCity?.Trim(),
            AA_PermState = m.AA_PermState?.Trim(),
            AA_PermPostalCode = m.AA_PermPostalCode?.Trim(),
            AA_PermCountry = m.AA_PermCountry?.Trim(),

            AA_PreviousSchool = m.AA_PreviousSchool?.Trim(),
            AA_PreviousBoard = m.AA_PreviousBoard?.Trim(),
            AA_PreviousGrade = m.AA_PreviousGrade?.Trim(),
            AA_PreviousMarks = m.AA_PreviousMarks?.Trim(),
            AA_TransferCertificateNumber = m.AA_TransferCertificateNumber?.Trim(),
            AA_TransferCertificateDate = m.AA_TransferCertificateDate,

            AA_ClassId = m.AA_ClassId,
            AA_CourseId = m.AA_CourseId,
            AA_SectionId = m.AA_SectionId,
            AA_BatchId = m.AA_BatchId,
            AA_Medium = m.AA_Medium,
            AA_Stream = m.AA_Stream,
            AA_ElectiveSubjects = m.AA_ElectiveSubjects,

            AA_StudentPhotoUrl = m.AA_StudentPhotoUrl,
            AA_BirthCertificateUrl = m.AA_BirthCertificateUrl,
            AA_TransferCertificateUrl = m.AA_TransferCertificateUrl,
            AA_MarksheetUrl = m.AA_MarksheetUrl,
            AA_NationalIdDocUrl = m.AA_NationalIdDocUrl,

            AA_MedicalConditions = m.AA_MedicalConditions,
            AA_RequiresTransport = m.AA_RequiresTransport,
            AA_TransportPickupPoint = m.AA_TransportPickupPoint,
            AA_RequiresHostel = m.AA_RequiresHostel,

            AA_SecondLanguage = m.AA_SecondLanguage,
            AA_MotherTongue = m.AA_MotherTongue,
            AA_HasSibling = m.AA_HasSibling,
            AA_SiblingDetails = m.AA_SiblingDetails,

            AA_FeeStructureId = m.AA_FeeStructureId,
            AA_DiscountId = m.AA_DiscountId,
            AA_InstallmentPlan = string.IsNullOrWhiteSpace(m.AA_InstallmentPlan) ? "Full" : m.AA_InstallmentPlan.Trim(),
            AA_Status = m.AA_Status ?? (m.AA_IsDraft ? "Draft" : "Submitted"),
            AA_Notes = m.AA_Notes
        };

        private static List<SelectListItem> GetStatusSelectList(string? selected = null)
        {
            var statuses = new[] { "Draft", "Submitted", "UnderReview", "Approved", "Waitlisted", "Rejected", "Cancelled", "Enrolled" };
            return statuses.Select(s => new SelectListItem { Value = s, Text = s, Selected = s == selected }).ToList();
        }

        private static List<SelectListItem> GetAdmissionTypeSelectList(string? selected = null)
        {
            var types = new[] { "New Admission", "Readmission" };
            return types.Select(t => new SelectListItem { Value = t, Text = t, Selected = string.Equals(t, selected, StringComparison.OrdinalIgnoreCase) }).ToList();
        }
    }
}
