using System;
using System.Threading.Tasks;
using IMS.DAL.Modules.Admission;
using IMS.Models.Modules.Admission;
using IMS.Services.Interfaces;
using IMS.Services.Modules.Admission.Infrastructure;

namespace IMS.Services.Modules.Admission.UseCases
{
    /// <summary>
    /// Step 4 Use Case: Generates or recalculates the formal Finance Invoice in FeeInvoices_FI
    /// using Fee Master + Discount + Tax rules.
    /// </summary>
    public class GenerateAdmissionInvoiceUseCase
    {
        private readonly IAdmissionRepository _repo;
        private readonly IAdmissionFeeAdapter _feeAdapter;

        public GenerateAdmissionInvoiceUseCase(IAdmissionRepository repo, IAdmissionFeeAdapter feeAdapter)
        {
            _repo = repo;
            _feeAdapter = feeAdapter;
        }

        public async Task<UseCaseResult<object>> ExecuteAsync(
            Guid tenantId, Guid applicationId, Guid? feeStructureId, Guid? discountId, string installmentPlan, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanCollectFee && !user.CanApprove)
                return UseCaseResult<object>.Fail("You do not have permission to generate admission fee invoices.", 403, "FORBIDDEN");

            var app = await _repo.GetByIdAsync(tenantId, applicationId, includeChildren: false);
            if (app == null) return UseCaseResult<object>.Fail("Application not found.", 404);

            var breakdown = await _feeAdapter.CalculateForApplicationAsync(tenantId, app, feeStructureId, discountId, installmentPlan);
            if (breakdown == null)
                return UseCaseResult<object>.Warn("No matching Fee Structure found in Payment Master for this Class & Session.", 422, "FEE_MASTER_MISSING");

            var (invId, invNo) = await _repo.CreateOrUpdateFinanceInvoiceAsync(tenantId, app, breakdown, discountId, user.UserId, user.UserName);
            return UseCaseResult<object>.Ok(
                $"Finance Invoice {invNo} ready (Net: INR {breakdown.NetTotalAmount:N2}).",
                new { invoiceId = invId, invoiceNumber = invNo, breakdown },
                invId);
        }
    }

    /// <summary>
    /// Step 4 Use Case: Records idempotent payment into Payments_PAY + PaymentAllocations_PA and updates FeeInvoices_FI.
    /// </summary>
    public class RecordAdmissionPaymentUseCase
    {
        private readonly IAdmissionRepository _repo;
        private readonly IAdmissionFeeAdapter _feeAdapter;
        private readonly IAdmissionWindowService _windowService;

        public RecordAdmissionPaymentUseCase(
            IAdmissionRepository repo,
            IAdmissionFeeAdapter feeAdapter,
            IAdmissionWindowService windowService)
        {
            _repo = repo;
            _feeAdapter = feeAdapter;
            _windowService = windowService;
        }

        public async Task<UseCaseResult<AdmissionPaymentRecord>> ExecuteAsync(Guid tenantId, RecordAdmissionFeeRequest req, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanCollectFee && !user.IsApplicantOrParent)
                return UseCaseResult<AdmissionPaymentRecord>.Fail("You do not have permission to collect admission fees.", 403, "FORBIDDEN");

            if (req.Amount <= 0m)
                return UseCaseResult<AdmissionPaymentRecord>.Fail("Payment amount must be greater than zero.", 400);

            if (string.Equals(req.PaymentMode, "Cheque", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(req.ChequeNumber))
                return UseCaseResult<AdmissionPaymentRecord>.Fail("Cheque number is required for Cheque payments.", 400);

            if (string.Equals(req.PaymentMode, "Gateway", StringComparison.OrdinalIgnoreCase) && !req.SimulateGatewaySuccess)
                return UseCaseResult<AdmissionPaymentRecord>.Fail("Payment failed. No amount was deducted. Please try again.", 402, "GATEWAY_FAILED");

            var app = await _repo.GetByIdAsync(tenantId, req.ApplicationId, includeChildren: false);
            if (app == null) return UseCaseResult<AdmissionPaymentRecord>.Fail("Application not found.", 404);

            if (app.Status != ApplicationStatus.APPROVED && app.Status != ApplicationStatus.ENROLLED && app.Status != ApplicationStatus.UNDER_REVIEW)
                return UseCaseResult<AdmissionPaymentRecord>.Warn($"Admission payments are only accepted once under review or approved (current status: {app.Status}).", 422);

            var winOutcome = await _windowService.EnforceAsync(
                tenantId, app.AcademicSessionId,
                app.AdmissionType == AdmissionType.READMISSION ? "READMISSION" : "NEW",
                user.ToWindowUserContext(), false, null, "AdmissionPayment",
                app.Id, null, app.ExistingStudentId, app.FullName,
                isDraftSave: false, isPaymentCallback: true);

            if (!winOutcome.Allowed)
                return UseCaseResult<AdmissionPaymentRecord>.Warn(winOutcome.Message, winOutcome.HttpStatusCode, "ADMISSION_WINDOW_CLOSED");

            var breakdown = await _feeAdapter.CalculateForApplicationAsync(tenantId, app, req.FeeStructureId, req.DiscountId, req.InstallmentPlan);
            if (breakdown == null)
                return UseCaseResult<AdmissionPaymentRecord>.Warn("No matching Fee Structure found in Payment Master for this Class & Session.", 422, "FEE_MASTER_MISSING");

            var (ok, msg, payId, receiptNo, _, _, replay) = await _repo.RecordPaymentAtomicAsync(
                tenantId, app, breakdown, req, user.UserId, user.UserName);

            if (!ok) return UseCaseResult<AdmissionPaymentRecord>.Fail(msg, 400);

            var rec = new AdmissionPaymentRecord
            {
                Id = payId,
                ReceiptNo = receiptNo,
                Amount = req.Amount,
                Mode = req.PaymentMode,
                Reference = req.ReferenceNo ?? req.ChequeNumber,
                Status = "Completed",
                PaidAt = DateTime.UtcNow
            };

            return UseCaseResult<AdmissionPaymentRecord>.Ok(
                replay ? msg : $"Payment received. Receipt No. {receiptNo}.", rec, payId);
        }
    }

    /// <summary>
    /// Step 5 Use Case: Converts an APPROVED application into a permanent Students_S record after payment verification,
    /// transfers Finance invoices/payments cleanly, and unlocks Step 6 Student Management.
    /// </summary>
    public class EnrollStudentUseCase
    {
        private readonly IAdmissionRepository _repo;
        private readonly IAdmissionWindowService _windowService;
        private readonly IAdmissionEventDispatcher _events;

        public EnrollStudentUseCase(
            IAdmissionRepository repo,
            IAdmissionWindowService windowService,
            IAdmissionEventDispatcher events)
        {
            _repo = repo;
            _windowService = windowService;
            _events = events;
        }

        public async Task<UseCaseResult<EnrollStudentResult>> ExecuteAsync(Guid tenantId, EnrollStudentRequest req, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanEnroll)
                return UseCaseResult<EnrollStudentResult>.Fail("You do not have permission to convert applications to students.", 403, "FORBIDDEN");

            var app = await _repo.GetByIdAsync(tenantId, req.ApplicationId, includeChildren: true);
            if (app == null) return UseCaseResult<EnrollStudentResult>.Fail("Application not found.", 404);

            if (app.Status == ApplicationStatus.ENROLLED && app.EnrolledStudentId.HasValue)
            {
                return UseCaseResult<EnrollStudentResult>.Warn(
                    $"Student already converted (Admission No. {app.EnrolledStudentAdmissionNo ?? app.EnrolledStudentId.ToString()}). Duplicate conversion blocked.",
                    409, "ALREADY_ENROLLED",
                    new EnrollStudentResult
                    {
                        StudentId = app.EnrolledStudentId.Value,
                        EnrollmentId = app.EnrolledStudentId.Value,
                        AdmissionNumber = app.EnrolledStudentAdmissionNo ?? string.Empty
                    });
            }

            try
            {
                AdmissionStatusStateMachine.EnsureCanTransition(app.Status, ApplicationStatus.ENROLLED, user.IsAdminOrPrincipal);
            }
            catch (AdmissionDomainException ex)
            {
                return UseCaseResult<EnrollStudentResult>.Warn(ex.Message, ex.StatusCode, ex.Code);
            }

            var winOutcome = await _windowService.EnforceAsync(
                tenantId, app.AcademicSessionId,
                app.AdmissionType == AdmissionType.READMISSION ? "READMISSION" : "NEW",
                user.ToWindowUserContext(), req.WindowOverrideRequested, req.WindowOverrideReason,
                "EnrollStudent", app.Id, null, app.ExistingStudentId, app.FullName,
                isDraftSave: false, isPaymentCallback: app.PaidAmount > 0m);

            if (!winOutcome.Allowed)
                return UseCaseResult<EnrollStudentResult>.Warn(winOutcome.Message, winOutcome.HttpStatusCode, "ADMISSION_WINDOW_CLOSED");

            if (app.NetPayableAmount > 0m && app.PaidAmount <= 0m)
            {
                if (!req.AllowFeeMinimumOverride)
                {
                    return UseCaseResult<EnrollStudentResult>.Warn(
                        $"Payment verification required before Student Conversion (Paid: INR {app.PaidAmount:N2} of INR {app.NetPayableAmount:N2}). Collect fee in Step 4 or authorize override.",
                        422, "MINIMUM_PAYMENT_REQUIRED");
                }
                if (!user.IsAdminOrPrincipal && !user.CanOverride)
                    return UseCaseResult<EnrollStudentResult>.Fail("You do not have override authority to convert without fee verification.", 403, "FORBIDDEN");
                if (string.IsNullOrWhiteSpace(req.FeeOverrideReason))
                    return UseCaseResult<EnrollStudentResult>.Warn("An override reason is mandatory when converting without payment verification.", 422);
            }

            var targetSection = req.SectionId ?? app.PreferredSectionId;
            if (!targetSection.HasValue || targetSection.Value == Guid.Empty)
                return UseCaseResult<EnrollStudentResult>.Warn("Please select a Class Section / Batch before Student Conversion.", 422);

            if (!req.AllowCapacityOverride)
            {
                var seats = await _repo.GetSectionCapacityAsync(tenantId, targetSection.Value);
                if (seats != null && seats.IsFull)
                    return UseCaseResult<EnrollStudentResult>.Warn($"Section {seats.SectionName} is full ({seats.Occupied}/{seats.Capacity}).", 422, "SECTION_FULL");
            }

            try
            {
                var result = await _repo.EnrollStudentAtomicAsync(tenantId, app, req, user.UserId, user.UserName);
                result.AdmissionLetterDownloadUrl = $"/Admissions/DownloadAdmissionLetter/{app.Id}";

                var enrolledApp = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: false) ?? app;
                await _events.DispatchEnrolledAsync(enrolledApp, result);

                var credNote = !string.IsNullOrWhiteSpace(result.GeneratedPortalPassword)
                    ? $" Portal Login: {result.PortalUsername} | Temporary Password: {result.GeneratedPortalPassword}"
                    : $" Portal Login: {result.PortalUsername}";

                return UseCaseResult<EnrollStudentResult>.Ok(
                    $"Student converted cleanly! Admission No: {result.AdmissionNumber}, Roll #{result.RollNumber}.{credNote}", result, result.StudentId);
            }
            catch (Exception ex)
            {
                return UseCaseResult<EnrollStudentResult>.Fail($"Student conversion failed. No changes were saved. ({ex.Message})", 500, "ENROLL_ROLLBACK");
            }
        }
    }
}
