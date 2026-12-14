using System;
using System.Threading.Tasks;
using IMS.DAL.Modules.Admission;
using IMS.Models.Modules.Admission;
using IMS.Services.Interfaces;
using IMS.Services.Modules.Admission.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace IMS.Services.Modules.Admission.UseCases
{
    /// <summary>
    /// Step 3 Use Case: approves an application after checking permissions, Maker-Checker, Admission Window,
    /// section seat capacity (auto-waitlists if full & enabled), and generates the Step 4 Finance Invoice.
    /// </summary>
    public class ApproveApplicationUseCase
    {
        private readonly IAdmissionRepository _repo;
        private readonly IAdmissionWindowService _windowService;
        private readonly IAdmissionFeeAdapter _feeAdapter;
        private readonly IAdmissionEventDispatcher _events;
        private readonly IConfiguration _configuration;

        public ApproveApplicationUseCase(
            IAdmissionRepository repo,
            IAdmissionWindowService windowService,
            IAdmissionFeeAdapter feeAdapter,
            IAdmissionEventDispatcher events,
            IConfiguration configuration)
        {
            _repo = repo;
            _windowService = windowService;
            _feeAdapter = feeAdapter;
            _events = events;
            _configuration = configuration;
        }

        public async Task<UseCaseResult<StudentApplication>> ExecuteAsync(
            Guid tenantId, ApproveApplicationRequest req, AdmissionUserContext user, bool? overrideMakerCheckerFlag = null)
        {
            if (!user.IsAdminOrPrincipal && !user.CanApprove)
                return UseCaseResult<StudentApplication>.Fail("You do not have permission to approve admission applications.", 403, "FORBIDDEN");

            var app = await _repo.GetByIdAsync(tenantId, req.ApplicationId, includeChildren: true);
            if (app == null)
                return UseCaseResult<StudentApplication>.Fail("Application not found.", 404);

            try
            {
                bool enforceMakerChecker = overrideMakerCheckerFlag ?? _configuration.GetValue<bool>("Admission:EnforceMakerChecker", false);
                Guid? recId = null;
                if (!string.IsNullOrWhiteSpace(app.RecommendedByName))
                {
                    var part = app.RecommendedByName.Split('|')[0];
                    if (Guid.TryParseExact(part, "N", out var g) || Guid.TryParse(part, out g))
                        recId = g;
                }
                AdmissionDomainPolicies.EnsureMakerChecker(recId, user.UserId, enforceMakerChecker);

                var winOutcome = await _windowService.EnforceAsync(
                    tenantId, app.AcademicSessionId,
                    app.AdmissionType == AdmissionType.READMISSION ? "READMISSION" : "NEW",
                    user.ToWindowUserContext(), req.WindowOverrideRequested, req.WindowOverrideReason,
                    "ApproveApplication", app.Id, null, app.ExistingStudentId, app.FullName);

                if (!winOutcome.Allowed)
                    return UseCaseResult<StudentApplication>.Warn(winOutcome.Message, winOutcome.HttpStatusCode, "ADMISSION_WINDOW_CLOSED");

                var targetSectionId = req.AllocatedSectionId ?? app.PreferredSectionId;
                if (targetSectionId.HasValue && targetSectionId.Value != Guid.Empty && !req.AllowCapacityOverride)
                {
                    var seats = await _repo.GetSectionCapacityAsync(tenantId, targetSectionId.Value);
                    if (seats != null && seats.IsFull)
                    {
                        if (req.WaitlistIfFull)
                        {
                            AdmissionStatusStateMachine.EnsureCanTransition(app.Status, ApplicationStatus.WAITLISTED, user.IsAdminOrPrincipal);
                            await _repo.TransitionStatusAsync(
                                tenantId, app.Id, app.Status, ApplicationStatus.WAITLISTED,
                                user.UserId, user.UserName,
                                $"Section {seats.SectionName} full ({seats.Occupied}/{seats.Capacity}). Moved to Waiting List.",
                                allocatedSectionId: targetSectionId, isWaitingList: true);
                            var waitlisted = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: true);
                            return UseCaseResult<StudentApplication>.Warn(
                                $"Section {seats.SectionName} is full. Application moved to Waiting List.",
                                200, "WAITLISTED", waitlisted);
                        }

                        return UseCaseResult<StudentApplication>.Warn(
                            $"Section {seats.SectionName} is full ({seats.Occupied}/{seats.Capacity}). Move to Waiting List or choose another section?",
                            422, "SECTION_FULL");
                    }
                }

                AdmissionStatusStateMachine.EnsureCanTransition(app.Status, ApplicationStatus.APPROVED, user.IsAdminOrPrincipal, req.Remarks);

                await _repo.TransitionStatusAsync(
                    tenantId, app.Id, app.Status, ApplicationStatus.APPROVED,
                    user.UserId, user.UserName,
                    string.IsNullOrWhiteSpace(req.Remarks) ? "Application approved." : req.Remarks,
                    allocatedSectionId: targetSectionId, isWaitingList: false);

                // Step 4 Integration: automatically generate Finance Invoice if a Fee Structure matches
                var refreshed = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: false) ?? app;
                var fee = await _feeAdapter.CalculateForApplicationAsync(tenantId, refreshed, req.FeeStructureId, req.DiscountId, refreshed.InstallmentPlan);
                if (fee != null)
                    await _repo.CreateOrUpdateFinanceInvoiceAsync(tenantId, refreshed, fee, req.DiscountId, user.UserId, user.UserName);

                var updated = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: true);
                if (updated != null)
                    await _events.DispatchApprovedAsync(updated);

                return UseCaseResult<StudentApplication>.Ok($"Application {app.ApplicationNo} approved.", updated, app.Id);
            }
            catch (AdmissionDomainException ex)
            {
                return UseCaseResult<StudentApplication>.Warn(ex.Message, ex.StatusCode, ex.Code);
            }
        }
    }

    public class RejectApplicationUseCase
    {
        private readonly IAdmissionRepository _repo;
        private readonly IAdmissionEventDispatcher _events;

        public RejectApplicationUseCase(IAdmissionRepository repo, IAdmissionEventDispatcher events)
        {
            _repo = repo;
            _events = events;
        }

        public async Task<UseCaseResult<StudentApplication>> ExecuteAsync(Guid tenantId, StatusReasonRequest req, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanApprove)
                return UseCaseResult<StudentApplication>.Fail("You do not have permission to reject admission applications.", 403, "FORBIDDEN");

            var app = await _repo.GetByIdAsync(tenantId, req.ApplicationId, includeChildren: false);
            if (app == null) return UseCaseResult<StudentApplication>.Fail("Application not found.", 404);

            try
            {
                AdmissionStatusStateMachine.EnsureCanTransition(app.Status, ApplicationStatus.REJECTED, user.IsAdminOrPrincipal, req.Reason);
                await _repo.TransitionStatusAsync(
                    tenantId, app.Id, app.Status, ApplicationStatus.REJECTED,
                    user.UserId, user.UserName, req.Reason.Trim(), isWaitingList: false);

                var updated = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: true);
                if (updated != null)
                    await _events.DispatchRejectedAsync(updated, req.Reason.Trim());

                return UseCaseResult<StudentApplication>.Ok($"Application {app.ApplicationNo} rejected.", updated, app.Id);
            }
            catch (AdmissionDomainException ex)
            {
                return UseCaseResult<StudentApplication>.Warn(ex.Message, ex.StatusCode, ex.Code);
            }
        }
    }

    public class WaitlistApplicationUseCase
    {
        private readonly IAdmissionRepository _repo;

        public WaitlistApplicationUseCase(IAdmissionRepository repo) => _repo = repo;

        public async Task<UseCaseResult<StudentApplication>> ExecuteAsync(Guid tenantId, Guid applicationId, string? remarks, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanApprove && !user.CanReview)
                return UseCaseResult<StudentApplication>.Fail("You do not have permission to waitlist applications.", 403, "FORBIDDEN");

            var app = await _repo.GetByIdAsync(tenantId, applicationId, includeChildren: false);
            if (app == null) return UseCaseResult<StudentApplication>.Fail("Application not found.", 404);

            try
            {
                AdmissionStatusStateMachine.EnsureCanTransition(app.Status, ApplicationStatus.WAITLISTED, user.IsAdminOrPrincipal, remarks);
                await _repo.TransitionStatusAsync(
                    tenantId, app.Id, app.Status, ApplicationStatus.WAITLISTED,
                    user.UserId, user.UserName,
                    string.IsNullOrWhiteSpace(remarks) ? "Added to Waiting List." : remarks,
                    isWaitingList: true);

                var updated = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: true);
                return UseCaseResult<StudentApplication>.Warn($"Application {app.ApplicationNo} moved to Waiting List.", 200, "WAITLISTED", updated);
            }
            catch (AdmissionDomainException ex)
            {
                return UseCaseResult<StudentApplication>.Warn(ex.Message, ex.StatusCode, ex.Code);
            }
        }
    }

    public class ReopenApplicationUseCase
    {
        private readonly IAdmissionRepository _repo;

        public ReopenApplicationUseCase(IAdmissionRepository repo) => _repo = repo;

        public async Task<UseCaseResult<StudentApplication>> ExecuteAsync(Guid tenantId, StatusReasonRequest req, AdmissionUserContext user)
        {
            var app = await _repo.GetByIdAsync(tenantId, req.ApplicationId, includeChildren: false);
            if (app == null) return UseCaseResult<StudentApplication>.Fail("Application not found.", 404);

            try
            {
                AdmissionStatusStateMachine.EnsureCanTransition(app.Status, ApplicationStatus.UNDER_REVIEW, user.IsAdminOrPrincipal, req.Reason);
                await _repo.TransitionStatusAsync(
                    tenantId, app.Id, app.Status, ApplicationStatus.UNDER_REVIEW,
                    user.UserId, user.UserName, $"Reopened by Admin: {req.Reason.Trim()}", isWaitingList: false);

                var updated = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: true);
                return UseCaseResult<StudentApplication>.Ok($"Application {app.ApplicationNo} reopened for review.", updated, app.Id);
            }
            catch (AdmissionDomainException ex)
            {
                return UseCaseResult<StudentApplication>.Fail(ex.Message, ex.StatusCode, ex.Code);
            }
        }
    }

    public class CancelApplicationUseCase
    {
        private readonly IAdmissionRepository _repo;

        public CancelApplicationUseCase(IAdmissionRepository repo) => _repo = repo;

        public async Task<UseCaseResult<StudentApplication>> ExecuteAsync(Guid tenantId, StatusReasonRequest req, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanApprove && !user.IsApplicantOrParent)
                return UseCaseResult<StudentApplication>.Fail("You do not have permission to cancel this application.", 403, "FORBIDDEN");

            var app = await _repo.GetByIdAsync(tenantId, req.ApplicationId, includeChildren: false);
            if (app == null) return UseCaseResult<StudentApplication>.Fail("Application not found.", 404);

            try
            {
                AdmissionStatusStateMachine.EnsureCanTransition(app.Status, ApplicationStatus.CANCELLED, user.IsAdminOrPrincipal, req.Reason);
                await _repo.TransitionStatusAsync(
                    tenantId, app.Id, app.Status, ApplicationStatus.CANCELLED,
                    user.UserId, user.UserName,
                    string.IsNullOrWhiteSpace(req.Reason) ? "Application cancelled." : $"Cancelled: {req.Reason.Trim()}",
                    isWaitingList: false);

                var updated = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: true);
                return UseCaseResult<StudentApplication>.Ok($"Application {app.ApplicationNo} cancelled.", updated, app.Id);
            }
            catch (AdmissionDomainException ex)
            {
                return UseCaseResult<StudentApplication>.Warn(ex.Message, ex.StatusCode, ex.Code);
            }
        }
    }
}
