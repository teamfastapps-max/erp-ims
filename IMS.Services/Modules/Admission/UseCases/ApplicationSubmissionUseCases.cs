using System;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Modules.Admission;
using IMS.Models.Modules.Admission;
using IMS.Services.Interfaces;
using IMS.Services.Modules.Admission.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace IMS.Services.Modules.Admission.UseCases
{
    /// <summary>
    /// Step 1 Use Case: saves application personal, guardian, address & academic fields as a Draft.
    /// </summary>
    public class SaveDraftUseCase
    {
        private readonly IAdmissionRepository _repo;
        private readonly IAdmissionWindowService _windowService;
        private readonly ILogger<SaveDraftUseCase> _logger;

        public SaveDraftUseCase(IAdmissionRepository repo, IAdmissionWindowService windowService, ILogger<SaveDraftUseCase> logger)
        {
            _repo = repo;
            _windowService = windowService;
            _logger = logger;
        }

        public async Task<UseCaseResult<StudentApplication>> ExecuteAsync(Guid tenantId, SaveApplicationRequest req, AdmissionUserContext user)
        {
            if (string.IsNullOrWhiteSpace(req.FirstName) || string.IsNullOrWhiteSpace(req.Phone))
                return UseCaseResult<StudentApplication>.Fail("First name and phone number are required to save a draft.", 400);

            var admType = AdmissionStatusStateMachine.ParseAdmissionType(req.AdmissionType);
            if (admType == AdmissionType.READMISSION && (!req.ExistingStudentId.HasValue || req.ExistingStudentId == Guid.Empty))
                return UseCaseResult<StudentApplication>.Fail("Please select an existing student record for Re-admission.", 400);

            var winOutcome = await _windowService.EnforceAsync(
                tenantId, req.AcademicSessionId, admType == AdmissionType.READMISSION ? "READMISSION" : "NEW",
                user.ToWindowUserContext(), req.WindowOverrideRequested, req.WindowOverrideReason,
                "SaveDraft", req.ApplicationId, null, req.ExistingStudentId, $"{req.FirstName} {req.LastName}".Trim(),
                isDraftSave: true, isPaymentCallback: false);

            if (!winOutcome.Allowed)
                return UseCaseResult<StudentApplication>.Warn(winOutcome.Message, winOutcome.HttpStatusCode, "ADMISSION_WINDOW_CLOSED");

            var entity = await BuildAggregateAsync(tenantId, req, ApplicationStatus.DRAFT);
            entity.WindowId = winOutcome.EffectiveWindowId;
            entity.WindowOverrideUsed = winOutcome.OverrideUsed;
            entity.WindowOverrideReason = winOutcome.OverrideReason;

            var savedTuple = await _repo.SaveApplicationAsync(
                tenantId, entity, user.UserName, user.UserId == Guid.Empty ? null : user.UserId, "Draft saved.");

            var saved = await _repo.GetByIdAsync(tenantId, savedTuple.Id, includeChildren: true) ?? entity;
            saved.Id = savedTuple.Id;
            saved.ApplicationNo = savedTuple.AppNo;
            _logger.LogInformation("Admission draft saved: {AppNo} ({Id})", saved.ApplicationNo, saved.Id);
            return UseCaseResult<StudentApplication>.Ok($"Draft saved ({saved.ApplicationNo}).", saved, saved.Id);
        }

        internal async Task<StudentApplication> BuildAggregateAsync(Guid tenantId, SaveApplicationRequest req, ApplicationStatus targetStatus)
        {
            StudentApplication entity;
            bool isNew = !req.ApplicationId.HasValue || req.ApplicationId.Value == Guid.Empty;
            if (!isNew)
            {
                entity = await _repo.GetByIdAsync(tenantId, req.ApplicationId!.Value, includeChildren: false)
                    ?? new StudentApplication { Id = Guid.Empty, TenantId = tenantId, ApplicationNo = await _repo.GenerateNextApplicationNumberAsync(tenantId, DateTime.UtcNow.Year), Status = targetStatus };
            }
            else
            {
                entity = new StudentApplication
                {
                    Id = Guid.Empty,
                    TenantId = tenantId,
                    ApplicationNo = await _repo.GenerateNextApplicationNumberAsync(tenantId, DateTime.UtcNow.Year),
                    Status = targetStatus
                };
            }

            if (req.BranchId.HasValue && req.BranchId.Value != Guid.Empty)
                entity.BranchId = req.BranchId.Value;

            entity.AcademicSessionId = req.AcademicSessionId ?? entity.AcademicSessionId;
            entity.AdmissionType = AdmissionStatusStateMachine.ParseAdmissionType(req.AdmissionType);
            entity.ExistingStudentId = req.ExistingStudentId;
            entity.ClassAppliedId = req.ClassAppliedId;
            entity.PreferredSectionId = req.PreferredSectionId;
            entity.FirstName = req.FirstName.Trim();
            entity.MiddleName = string.IsNullOrWhiteSpace(req.MiddleName) ? null : req.MiddleName.Trim();
            entity.LastName = string.IsNullOrWhiteSpace(req.LastName) ? null : req.LastName.Trim();
            entity.DateOfBirth = req.DateOfBirth;
            entity.Gender = string.IsNullOrWhiteSpace(req.Gender) ? null : req.Gender.Trim().ToLowerInvariant();
            entity.Email = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim();
            entity.Phone = req.Phone.Trim();
            entity.AlternatePhone = req.AlternatePhone;
            entity.BloodGroup = req.BloodGroup;
            entity.Category = req.Category;
            entity.Nationality = string.IsNullOrWhiteSpace(req.Nationality) ? "Indian" : req.Nationality.Trim();
            entity.Religion = req.Religion;
            entity.AadhaarNumber = string.IsNullOrWhiteSpace(req.AadhaarNumber) ? null : req.AadhaarNumber.Trim();
            entity.MotherTongue = req.MotherTongue;
            entity.SecondLanguage = req.SecondLanguage;

            entity.FatherName = req.FatherName;
            entity.FatherPhone = req.FatherPhone;
            entity.FatherEmail = req.FatherEmail;
            entity.FatherOccupation = req.FatherOccupation;
            entity.MotherName = req.MotherName;
            entity.MotherPhone = req.MotherPhone;
            entity.MotherEmail = req.MotherEmail;
            entity.MotherOccupation = req.MotherOccupation;
            entity.GuardianName = req.GuardianName;
            entity.GuardianRelation = req.GuardianRelation;
            entity.GuardianPhone = req.GuardianPhone;
            entity.GuardianEmail = req.GuardianEmail;
            entity.EmergencyContactName = req.EmergencyContactName;
            entity.EmergencyContactPhone = req.EmergencyContactPhone;
            entity.EmergencyRelation = req.EmergencyRelation;

            entity.AddressLine1 = req.AddressLine1;
            entity.City = req.City;
            entity.District = req.District;
            entity.State = req.State;
            entity.PostalCode = req.PostalCode;
            entity.Country = req.Country ?? "India";
            entity.SameAsCurrentAddress = req.SameAsCurrentAddress;

            entity.PermAddressLine1 = req.SameAsCurrentAddress ? req.AddressLine1 : req.PermAddressLine1;
            entity.PermCity = req.SameAsCurrentAddress ? req.City : req.PermCity;
            entity.PermDistrict = req.SameAsCurrentAddress ? req.District : req.PermDistrict;
            entity.PermState = req.SameAsCurrentAddress ? req.State : req.PermState;
            entity.PermPostalCode = req.SameAsCurrentAddress ? req.PostalCode : req.PermPostalCode;
            entity.PermCountry = req.SameAsCurrentAddress ? (req.Country ?? "India") : (req.PermCountry ?? "India");

            entity.PreviousSchool = req.PreviousSchool;
            entity.PreviousBoard = req.PreviousBoard;
            entity.PreviousGrade = req.PreviousGrade;
            entity.PreviousMarks = req.PreviousMarks;
            entity.TransferCertificateNo = req.TransferCertificateNo;
            entity.TransferCertificateDate = req.TransferCertificateDate;
            entity.Medium = req.Medium;
            entity.Stream = req.Stream;
            entity.ElectiveSubjects = req.ElectiveSubjects;
            entity.RequiresTransport = req.RequiresTransport;
            entity.RequiresHostel = req.RequiresHostel;
            entity.HasSibling = req.HasSibling;
            entity.SiblingStudentId = req.SiblingStudentId;
            entity.MedicalConditions = req.MedicalConditions;

            return entity;
        }
    }

    /// <summary>
    /// Step 1 Use Case: validates and submits an Admission Application cleanly (`DRAFT -> SUBMITTED`).
    /// Never creates a Student record before Step 5 conversion.
    /// </summary>
    public class SubmitApplicationUseCase
    {
        private readonly IAdmissionRepository _repo;
        private readonly IAdmissionWindowService _windowService;
        private readonly SaveDraftUseCase _draftHelper;
        private readonly IAdmissionEventDispatcher _events;

        public SubmitApplicationUseCase(
            IAdmissionRepository repo,
            IAdmissionWindowService windowService,
            SaveDraftUseCase draftHelper,
            IAdmissionEventDispatcher events)
        {
            _repo = repo;
            _windowService = windowService;
            _draftHelper = draftHelper;
            _events = events;
        }

        public async Task<UseCaseResult<StudentApplication>> ExecuteAsync(Guid tenantId, SaveApplicationRequest req, AdmissionUserContext user)
        {
            if (string.IsNullOrWhiteSpace(req.FirstName) || string.IsNullOrWhiteSpace(req.LastName) || string.IsNullOrWhiteSpace(req.Phone))
                return UseCaseResult<StudentApplication>.Fail("Student first name, last name, and contact phone are required.", 400);

            if (!req.ClassAppliedId.HasValue || req.ClassAppliedId == Guid.Empty)
                return UseCaseResult<StudentApplication>.Fail("Please select the class / course applied for.", 400);

            var admType = AdmissionStatusStateMachine.ParseAdmissionType(req.AdmissionType);
            if (admType == AdmissionType.READMISSION && (!req.ExistingStudentId.HasValue || req.ExistingStudentId == Guid.Empty))
                return UseCaseResult<StudentApplication>.Fail("Re-admission requires selecting an existing student record.", 400);

            if (admType == AdmissionType.NEW)
            {
                bool isExistingTryingNew = await _windowService.IsExistingStudentTryingNewAdmissionAsync(
                    tenantId, req.FirstName, req.LastName, req.DateOfBirth, req.Phone, req.AadhaarNumber);
                if (isExistingTryingNew)
                    return UseCaseResult<StudentApplication>.Warn("An existing student profile matches these details. Use the Re-admission flow instead.", 422, "USE_READMISSION");
            }

            var winOutcome = await _windowService.EnforceAsync(
                tenantId, req.AcademicSessionId, admType == AdmissionType.READMISSION ? "READMISSION" : "NEW",
                user.ToWindowUserContext(), req.WindowOverrideRequested, req.WindowOverrideReason,
                "SubmitApplication", req.ApplicationId, null, req.ExistingStudentId, $"{req.FirstName} {req.LastName}".Trim(),
                isDraftSave: false, isPaymentCallback: false);

            if (!winOutcome.Allowed)
                return UseCaseResult<StudentApplication>.Warn(winOutcome.Message, winOutcome.HttpStatusCode, "ADMISSION_WINDOW_CLOSED");

            var (isDup, dupMsg) = await _repo.CheckDuplicateAsync(
                tenantId, req.ApplicationId, req.FirstName, req.LastName, req.DateOfBirth,
                req.Phone, req.Email, admType, req.ExistingStudentId);
            if (isDup && !req.ConfirmDuplicateProceed)
                return UseCaseResult<StudentApplication>.Warn(dupMsg, 409, "DUPLICATE_WARNING");

            var className = await _repo.ResolveClassNameAsync(tenantId, req.ClassAppliedId);
            var (eligible, ageMsg) = AdmissionDomainPolicies.CheckAgeEligibility(className, req.DateOfBirth);
            if (!eligible)
                return UseCaseResult<StudentApplication>.Warn(ageMsg, 422, "AGE_ELIGIBILITY_WARNING");

            var entity = await _draftHelper.BuildAggregateAsync(tenantId, req, ApplicationStatus.DRAFT);
            if (entity.Status != ApplicationStatus.DRAFT && entity.Status != ApplicationStatus.SUBMITTED)
                AdmissionStatusStateMachine.EnsureCanTransition(entity.Status, ApplicationStatus.SUBMITTED, user.IsAdminOrPrincipal);

            entity.Status = ApplicationStatus.SUBMITTED;
            entity.SubmittedAt ??= DateTime.UtcNow;
            entity.WindowId = winOutcome.EffectiveWindowId;
            entity.WindowOverrideUsed = winOutcome.OverrideUsed;
            entity.WindowOverrideReason = winOutcome.OverrideReason;

            var savedTuple = await _repo.SaveApplicationAsync(
                tenantId, entity, user.UserName, user.UserId == Guid.Empty ? null : user.UserId,
                $"Application submitted ({admType}).");

            var saved = await _repo.GetByIdAsync(tenantId, savedTuple.Id, includeChildren: true) ?? entity;
            saved.Id = savedTuple.Id;
            saved.ApplicationNo = savedTuple.AppNo;
            await _events.DispatchSubmittedAsync(saved);

            return UseCaseResult<StudentApplication>.Ok($"Application submitted successfully. Application No: {saved.ApplicationNo}", saved, saved.Id);
        }
    }

    /// <summary>
    /// Step 2 Use Case: uploads a document file privately and links its relative path to AdmissionApplications_AA.
    /// </summary>
    public class UploadApplicationDocumentUseCase
    {
        private readonly IAdmissionRepository _repo;
        private readonly IPrivateAdmissionDocumentStorage _storage;

        public UploadApplicationDocumentUseCase(IAdmissionRepository repo, IPrivateAdmissionDocumentStorage storage)
        {
            _repo = repo;
            _storage = storage;
        }

        public async Task<UseCaseResult<ApplicationDocument>> ExecuteAsync(
            Guid tenantId, Guid applicationId, string docTypeCode, IFormFile file, AdmissionUserContext user)
        {
            var app = await _repo.GetByIdAsync(tenantId, applicationId, includeChildren: true);
            if (app == null)
                return UseCaseResult<ApplicationDocument>.Fail("Application not found.", 404);

            if (app.Status == ApplicationStatus.ENROLLED || app.Status == ApplicationStatus.CANCELLED)
                return UseCaseResult<ApplicationDocument>.Warn("Documents cannot be modified after student conversion or cancellation.", 422);

            var existing = app.Documents.FirstOrDefault(d => string.Equals(d.DocTypeCode, docTypeCode, StringComparison.OrdinalIgnoreCase));
            var (ok, msg, relPath, safeName) = await _storage.SaveAsync(tenantId, applicationId, docTypeCode, file);
            if (!ok || string.IsNullOrEmpty(relPath) || string.IsNullOrEmpty(safeName))
                return UseCaseResult<ApplicationDocument>.Fail(msg, 400);

            if (!string.IsNullOrEmpty(existing?.StoragePath))
                _storage.DeletePhysicalFileIfExists(existing.StoragePath);

            await _repo.UpsertDocumentAsync(tenantId, applicationId, docTypeCode, relPath, user.UserId, string.IsNullOrWhiteSpace(user.UserName) ? "Applicant" : user.UserName);

            var doc = new ApplicationDocument
            {
                Id = Guid.NewGuid(),
                ApplicationId = applicationId,
                DocTypeCode = docTypeCode,
                Label = existing?.Label ?? docTypeCode,
                FileName = safeName,
                StoragePath = relPath,
                DownloadUrl = _storage.CreateApplicationDocUrl(tenantId, applicationId, docTypeCode),
                Status = DocumentReviewStatus.PENDING
            };

            return UseCaseResult<ApplicationDocument>.Ok($"Document '{doc.Label}' uploaded securely.", doc, doc.Id);
        }
    }
}
