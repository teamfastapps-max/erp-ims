using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Modules.Admission;
using IMS.Models.Modules.Admission;
using IMS.Models.ViewModels;
using IMS.Services.Interfaces;
using IMS.Services.Modules.Admission.Infrastructure;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Services.Modules.Admission.UseCases
{
    public interface IAdmissionQueryService
    {
        Task<AdmissionQueuePageViewModel> GetQueuePageAsync(Guid tenantId, AdmissionQueueFilter filter, AdmissionUserContext user);
        Task<AdmissionApplyPageViewModel> GetApplyPageAsync(Guid tenantId, Guid? applicationId, Guid? existingStudentId, AdmissionUserContext user);
        Task<AdmissionDetailPageViewModel?> GetDetailPageAsync(Guid tenantId, Guid applicationId, AdmissionUserContext user);
        Task<StudentApplication?> GetForTrackingAsync(string applicationNo, string? tokenOrPhone);
        Task<List<ReadmissionLookupCandidate>> SearchReadmissionCandidatesAsync(Guid tenantId, string term);
        Task<UseCaseResult<bool>> AddNoteAsync(Guid tenantId, Guid applicationId, string noteText, AdmissionUserContext user);
        Task<(bool Allowed, string? PhysicalPath, string? FileName, string? Error)> AuthorizeApplicationDocumentDownloadAsync(Guid tenantId, Guid applicationId, string docTypeCode, AdmissionUserContext user);
        Task<(bool Allowed, string? PhysicalPath, string? FileName, string? Error)> AuthorizeSignedDocumentDownloadAsync(string token);
        Task<byte[]> ExportQueueExcelAsync(Guid tenantId, AdmissionQueueFilter filter);
        Task<byte[]?> RenderAdmissionLetterPdfAsync(Guid tenantId, Guid applicationId);
        Task<List<SelectListItem>> GetDependentSectionsAsync(Guid tenantId, Guid? sessionId, Guid? classId);
        Task<List<SelectListItem>> GetDependentFeeStructuresAsync(Guid tenantId, Guid? sessionId, Guid? classId, string admissionType);
        Task<AdmissionFeeBreakdownResult?> CalculateFeeAsync(Guid tenantId, Guid applicationId, Guid? feeStructureId, Guid? discountId, string? installmentPlan);
    }

    public class AdmissionQueryService : IAdmissionQueryService
    {
        private readonly IAdmissionRepository _repo;
        private readonly IAdmissionWindowService _windowService;
        private readonly IPrivateAdmissionDocumentStorage _storage;
        private readonly IAdmissionFeeAdapter _feeAdapter;

        public AdmissionQueryService(
            IAdmissionRepository repo,
            IAdmissionWindowService windowService,
            IPrivateAdmissionDocumentStorage storage,
            IAdmissionFeeAdapter feeAdapter)
        {
            _repo = repo;
            _windowService = windowService;
            _storage = storage;
            _feeAdapter = feeAdapter;
        }

        public async Task<AdmissionQueuePageViewModel> GetQueuePageAsync(Guid tenantId, AdmissionQueueFilter filter, AdmissionUserContext user)
        {
            var dashboard = await _repo.GetDashboardStatsAsync(tenantId, filter.SessionId);
            var (items, total) = await _repo.GetQueueAsync(tenantId, filter);
            var lookups = await _repo.LoadMasterLookupsAsync(tenantId, filter.SessionId, filter.ClassId);

            dashboard.NewWindow = await _windowService.CheckAsync(tenantId, filter.SessionId, "NEW", user.ToWindowUserContext());
            dashboard.ReadmissionWindow = await _windowService.CheckAsync(tenantId, filter.SessionId, "READMISSION", user.ToWindowUserContext());

            return new AdmissionQueuePageViewModel
            {
                Dashboard = dashboard,
                User = user,
                Items = items,
                TotalCount = total,
                Filter = filter,
                SessionOptions = lookups.Sessions,
                ClassOptions = lookups.Classes
            };
        }

        public async Task<AdmissionApplyPageViewModel> GetApplyPageAsync(Guid tenantId, Guid? applicationId, Guid? existingStudentId, AdmissionUserContext user)
        {
            var form = new SaveApplicationRequest();
            if (applicationId.HasValue && applicationId.Value != Guid.Empty)
            {
                var existing = await _repo.GetByIdAsync(tenantId, applicationId.Value, includeChildren: false);
                if (existing != null) form = MapToForm(existing);
            }
            else if (existingStudentId.HasValue && existingStudentId.Value != Guid.Empty)
            {
                var pre = await _repo.BuildReadmissionPreFillAsync(tenantId, existingStudentId.Value);
                if (pre != null) form = MapToForm(pre);
            }

            var lookups = await _repo.LoadMasterLookupsAsync(tenantId, form.AcademicSessionId, form.ClassAppliedId);
            var targetSession = form.AcademicSessionId ?? (Guid.TryParse(lookups.Sessions.FirstOrDefault()?.Value, out var sy) ? sy : null);

            if (!form.AcademicSessionId.HasValue && targetSession.HasValue)
                form.AcademicSessionId = targetSession;
            if (!form.BranchId.HasValue && Guid.TryParse(lookups.Branches.FirstOrDefault()?.Value, out var br))
                form.BranchId = br;

            return new AdmissionApplyPageViewModel
            {
                Form = form,
                User = user,
                NewWindowStatus = await _windowService.CheckAsync(tenantId, targetSession, "NEW", user.ToWindowUserContext()),
                ReadmissionWindowStatus = await _windowService.CheckAsync(tenantId, targetSession, "READMISSION", user.ToWindowUserContext()),
                SessionOptions = lookups.Sessions,
                BranchOptions = lookups.Branches,
                ClassOptions = lookups.Classes,
                SectionOptions = lookups.Sections,
                BloodGroupOptions = new()
                {
                    new("A+", "A+"), new("A-", "A-"), new("B+", "B+"), new("B-", "B-"),
                    new("AB+", "AB+"), new("AB-", "AB-"), new("O+", "O+"), new("O-", "O-")
                }
            };
        }

        public async Task<AdmissionDetailPageViewModel?> GetDetailPageAsync(Guid tenantId, Guid applicationId, AdmissionUserContext user)
        {
            var app = await _repo.GetByIdAsync(tenantId, applicationId, includeChildren: true);
            if (app == null) return null;

            foreach (var d in app.Documents)
            {
                if (!string.IsNullOrEmpty(d.StoragePath))
                    d.DownloadUrl = _storage.CreateApplicationDocUrl(tenantId, app.Id, d.DocTypeCode);
            }

            var lookups = await _repo.LoadMasterLookupsAsync(tenantId, app.AcademicSessionId, app.ClassAppliedId);
            var feeStructures = await _repo.GetDependentFeeStructuresAsync(tenantId, app.AcademicSessionId, app.ClassAppliedId, app.AdmissionType.ToString());
            var payments = await _repo.GetPaymentsAsync(tenantId, applicationId);
            var seats = app.PreferredSectionId.HasValue
                ? await _repo.GetSectionCapacityAsync(tenantId, app.PreferredSectionId.Value)
                : null;

            return new AdmissionDetailPageViewModel
            {
                Application = app,
                User = user,
                AllowedNextStatuses = AdmissionStatusStateMachine.GetAllowedNextStatuses(app.Status, user.IsAdminOrPrincipal),
                PrimaryNextStatus = AdmissionStatusStateMachine.GetPrimaryNextStatus(app.Status),
                SectionSeats = seats,
                SectionOptions = lookups.Sections,
                FeeStructureOptions = feeStructures,
                DiscountOptions = lookups.Discounts,
                PaymentMethodOptions = lookups.PaymentMethods,
                Payments = payments,
                WindowStatus = await _windowService.CheckAsync(
                    tenantId, app.AcademicSessionId,
                    app.AdmissionType == AdmissionType.READMISSION ? "READMISSION" : "NEW",
                    user.ToWindowUserContext(), applicationId: app.Id)
            };
        }

        public async Task<StudentApplication?> GetForTrackingAsync(string applicationNo, string? tokenOrPhone)
        {
            var app = await _repo.GetByAppNoAndTokenAsync(applicationNo, tokenOrPhone);
            if (app == null) return null;

            foreach (var d in app.Documents)
            {
                if (!string.IsNullOrEmpty(d.StoragePath))
                    d.DownloadUrl = _storage.CreateApplicationDocUrl(app.TenantId, app.Id, d.DocTypeCode);
            }
            return app;
        }

        public Task<List<ReadmissionLookupCandidate>> SearchReadmissionCandidatesAsync(Guid tenantId, string term)
            => _repo.SearchReadmissionCandidatesAsync(tenantId, term);

        public async Task<UseCaseResult<bool>> AddNoteAsync(Guid tenantId, Guid applicationId, string noteText, AdmissionUserContext user)
        {
            if (string.IsNullOrWhiteSpace(noteText))
                return UseCaseResult<bool>.Fail("Note cannot be empty.", 400);

            await _repo.AddNoteAsync(tenantId, applicationId, user.UserId, user.UserName, noteText.Trim(), isInternal: true);
            return UseCaseResult<bool>.Ok("Internal note added.", true);
        }

        public async Task<(bool Allowed, string? PhysicalPath, string? FileName, string? Error)> AuthorizeApplicationDocumentDownloadAsync(
            Guid tenantId, Guid applicationId, string docTypeCode, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanReview && !user.CanApprove && !user.CanEnroll)
                return (false, null, null, "You do not have permission to download applicant documents.");

            var storagePath = await _repo.GetDocumentStoragePathAsync(tenantId, applicationId, docTypeCode);
            if (string.IsNullOrEmpty(storagePath)) return (false, null, null, "Document not uploaded.");

            var physical = _storage.ResolvePhysicalPath(storagePath);
            if (physical == null) return (false, null, null, "Stored document file was not found on disk.");
            return (true, physical, System.IO.Path.GetFileName(physical), null);
        }

        public async Task<(bool Allowed, string? PhysicalPath, string? FileName, string? Error)> AuthorizeSignedDocumentDownloadAsync(string token)
        {
            if (!_storage.TryValidateAppDocToken(token, out var tenantId, out var appId, out var docTypeCode))
                return (false, null, null, "Download link is invalid or has expired.");

            var storagePath = await _repo.GetDocumentStoragePathAsync(tenantId, appId, docTypeCode);
            if (string.IsNullOrEmpty(storagePath)) return (false, null, null, "Document not found.");

            var physical = _storage.ResolvePhysicalPath(storagePath);
            if (physical == null) return (false, null, null, "Stored document file was not found on disk.");
            return (true, physical, System.IO.Path.GetFileName(physical), null);
        }

        public async Task<byte[]> ExportQueueExcelAsync(Guid tenantId, AdmissionQueueFilter filter)
        {
            filter.Page = 1;
            filter.PageSize = 5000;
            var (items, _) = await _repo.GetQueueAsync(tenantId, filter);
            return AdmissionExcelExporter.ExportQueue(items, filter);
        }

        public async Task<byte[]?> RenderAdmissionLetterPdfAsync(Guid tenantId, Guid applicationId)
        {
            var app = await _repo.GetByIdAsync(tenantId, applicationId, includeChildren: true);
            if (app == null) return null;
            var payments = await _repo.GetPaymentsAsync(tenantId, applicationId);
            return AdmissionLetterPdfRenderer.RenderConfirmationLetter(app, payments);
        }

        public Task<List<SelectListItem>> GetDependentSectionsAsync(Guid tenantId, Guid? sessionId, Guid? classId)
            => _repo.GetDependentSectionsAsync(tenantId, sessionId, classId);

        public Task<List<SelectListItem>> GetDependentFeeStructuresAsync(Guid tenantId, Guid? sessionId, Guid? classId, string admissionType)
            => _repo.GetDependentFeeStructuresAsync(tenantId, sessionId, classId, admissionType);

        public async Task<AdmissionFeeBreakdownResult?> CalculateFeeAsync(Guid tenantId, Guid applicationId, Guid? feeStructureId, Guid? discountId, string? installmentPlan)
        {
            var app = await _repo.GetByIdAsync(tenantId, applicationId, includeChildren: false);
            if (app == null) return null;
            return await _feeAdapter.CalculateForApplicationAsync(tenantId, app, feeStructureId, discountId, installmentPlan);
        }

        private static SaveApplicationRequest MapToForm(StudentApplication s) => new()
        {
            ApplicationId = s.Id == Guid.Empty ? null : s.Id,
            AcademicSessionId = s.AcademicSessionId,
            BranchId = s.BranchId == Guid.Empty ? null : s.BranchId,
            AdmissionType = s.AdmissionType == AdmissionType.READMISSION ? "READMISSION" : "NEW",
            ExistingStudentId = s.ExistingStudentId,
            ClassAppliedId = s.ClassAppliedId,
            PreferredSectionId = s.PreferredSectionId,
            FirstName = s.FirstName,
            MiddleName = s.MiddleName,
            LastName = s.LastName,
            DateOfBirth = s.DateOfBirth,
            Gender = s.Gender,
            Email = s.Email,
            Phone = s.Phone ?? string.Empty,
            AlternatePhone = s.AlternatePhone,
            BloodGroup = s.BloodGroup,
            Category = s.Category,
            Nationality = s.Nationality,
            Religion = s.Religion,
            AadhaarNumber = s.AadhaarNumber,
            MotherTongue = s.MotherTongue,
            SecondLanguage = s.SecondLanguage,
            FatherName = s.FatherName,
            FatherPhone = s.FatherPhone,
            FatherEmail = s.FatherEmail,
            FatherOccupation = s.FatherOccupation,
            MotherName = s.MotherName,
            MotherPhone = s.MotherPhone,
            MotherEmail = s.MotherEmail,
            MotherOccupation = s.MotherOccupation,
            GuardianName = s.GuardianName,
            GuardianRelation = s.GuardianRelation,
            GuardianPhone = s.GuardianPhone,
            GuardianEmail = s.GuardianEmail,
            EmergencyContactName = s.EmergencyContactName,
            EmergencyContactPhone = s.EmergencyContactPhone,
            EmergencyRelation = s.EmergencyRelation,
            AddressLine1 = s.AddressLine1,
            City = s.City,
            District = s.District,
            State = s.State,
            PostalCode = s.PostalCode,
            Country = s.Country,
            SameAsCurrentAddress = s.SameAsCurrentAddress,
            PermAddressLine1 = s.PermAddressLine1,
            PermCity = s.PermCity,
            PermDistrict = s.PermDistrict,
            PermState = s.PermState,
            PermPostalCode = s.PermPostalCode,
            PermCountry = s.PermCountry,
            PreviousSchool = s.PreviousSchool,
            PreviousBoard = s.PreviousBoard,
            PreviousGrade = s.PreviousGrade,
            PreviousMarks = s.PreviousMarks,
            TransferCertificateNo = s.TransferCertificateNo,
            TransferCertificateDate = s.TransferCertificateDate,
            Medium = s.Medium,
            Stream = s.Stream,
            ElectiveSubjects = s.ElectiveSubjects,
            RequiresTransport = s.RequiresTransport,
            RequiresHostel = s.RequiresHostel,
            HasSibling = s.HasSibling,
            SiblingStudentId = s.SiblingStudentId,
            MedicalConditions = s.MedicalConditions
        };
    }
}
