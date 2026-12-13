using System;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Modules.Admission;
using IMS.Models.Modules.Admission;

namespace IMS.Services.Modules.Admission.UseCases
{
    public class MoveToReviewUseCase
    {
        private readonly IAdmissionRepository _repo;

        public MoveToReviewUseCase(IAdmissionRepository repo) => _repo = repo;

        public async Task<UseCaseResult<StudentApplication>> ExecuteAsync(Guid tenantId, Guid applicationId, string? remarks, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanReview)
                return UseCaseResult<StudentApplication>.Fail("You do not have permission to review admission applications.", 403, "FORBIDDEN");

            var app = await _repo.GetByIdAsync(tenantId, applicationId, includeChildren: false);
            if (app == null)
                return UseCaseResult<StudentApplication>.Fail("Application not found.", 404);

            try
            {
                AdmissionStatusStateMachine.EnsureCanTransition(app.Status, ApplicationStatus.UNDER_REVIEW, user.IsAdminOrPrincipal, remarks);
                string? recBy = app.Status == ApplicationStatus.SUBMITTED ? user.UserId.ToString("N") + "|" + user.UserName : null;
                await _repo.TransitionStatusAsync(
                    tenantId, app.Id, app.Status, ApplicationStatus.UNDER_REVIEW,
                    user.UserId, user.UserName,
                    string.IsNullOrWhiteSpace(remarks) ? "Moved to Under Review." : remarks,
                    recommendedByName: recBy);

                var updated = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: true);
                return UseCaseResult<StudentApplication>.Ok($"Application {app.ApplicationNo} moved to Under Review.", updated, app.Id);
            }
            catch (AdmissionDomainException ex)
            {
                return UseCaseResult<StudentApplication>.Warn(ex.Message, ex.StatusCode, ex.Code);
            }
        }
    }

    public class RequestDocumentsUseCase
    {
        private readonly IAdmissionRepository _repo;
        private readonly IAdmissionEventDispatcher _events;

        public RequestDocumentsUseCase(IAdmissionRepository repo, IAdmissionEventDispatcher events)
        {
            _repo = repo;
            _events = events;
        }

        public async Task<UseCaseResult<StudentApplication>> ExecuteAsync(Guid tenantId, RequestDocumentsRequest req, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanReview)
                return UseCaseResult<StudentApplication>.Fail("You do not have permission to request documents.", 403, "FORBIDDEN");

            var app = await _repo.GetByIdAsync(tenantId, req.ApplicationId, includeChildren: false);
            if (app == null) return UseCaseResult<StudentApplication>.Fail("Application not found.", 404);

            var msg = string.IsNullOrWhiteSpace(req.Message) && req.RequestedDocKeys.Count > 0
                ? $"Please upload/re-upload: {string.Join(", ", req.RequestedDocKeys)}"
                : req.Message?.Trim();

            try
            {
                AdmissionStatusStateMachine.EnsureCanTransition(app.Status, ApplicationStatus.DOCUMENTS_PENDING, user.IsAdminOrPrincipal, msg);
                await _repo.TransitionStatusAsync(
                    tenantId, app.Id, app.Status, ApplicationStatus.DOCUMENTS_PENDING,
                    user.UserId, user.UserName,
                    $"Documents requested: {msg}",
                    requestedDocsMsg: msg);

                var updated = await _repo.GetByIdAsync(tenantId, app.Id, includeChildren: true);
                if (updated != null)
                    await _events.DispatchDocumentsRequestedAsync(updated, msg!);

                return UseCaseResult<StudentApplication>.Warn($"Missing documents requested ({app.ApplicationNo}).", 200, "DOCS_REQUESTED", updated);
            }
            catch (AdmissionDomainException ex)
            {
                return UseCaseResult<StudentApplication>.Warn(ex.Message, ex.StatusCode, ex.Code);
            }
        }
    }

    public class VerifyDocumentUseCase
    {
        private readonly IAdmissionRepository _repo;

        public VerifyDocumentUseCase(IAdmissionRepository repo) => _repo = repo;

        public async Task<UseCaseResult<bool>> ExecuteAsync(Guid tenantId, VerifyDocumentRequest req, AdmissionUserContext user)
        {
            if (!user.IsAdminOrPrincipal && !user.CanReview)
                return UseCaseResult<bool>.Fail("You do not have permission to verify documents.", 403, "FORBIDDEN");

            var app = await _repo.GetByIdAsync(tenantId, req.ApplicationId, includeChildren: true);
            if (app == null) return UseCaseResult<bool>.Fail("Application not found.", 404);

            var doc = app.Documents.FirstOrDefault(d => string.Equals(d.DocTypeCode, req.DocTypeCode, StringComparison.OrdinalIgnoreCase));
            if (doc == null || doc.Status == DocumentReviewStatus.NOT_UPLOADED)
                return UseCaseResult<bool>.Warn($"Document '{req.DocTypeCode}' has not been uploaded yet.", 422);

            if (!req.Verified && string.IsNullOrWhiteSpace(req.Remarks))
                return UseCaseResult<bool>.Warn("Please enter a remark explaining why the document is rejected.", 422);

            var status = req.Verified ? DocumentReviewStatus.VERIFIED : DocumentReviewStatus.REJECTED;
            await _repo.VerifyDocumentAsync(tenantId, app.Id, req.DocTypeCode, status, req.Remarks, user.UserId, user.UserName);
            await _repo.AddNoteAsync(tenantId, app.Id, user.UserId, user.UserName,
                $"Document '{doc.Label}' marked as {status}." + (string.IsNullOrWhiteSpace(req.Remarks) ? "" : $" Note: {req.Remarks}"), isInternal: true);

            return UseCaseResult<bool>.Ok($"Document '{doc.Label}' marked {status}.", true, doc.Id);
        }
    }

    public class BulkQueueActionUseCase
    {
        private readonly MoveToReviewUseCase _moveToReview;
        private readonly RejectApplicationUseCase _reject;

        public BulkQueueActionUseCase(MoveToReviewUseCase moveToReview, RejectApplicationUseCase reject)
        {
            _moveToReview = moveToReview;
            _reject = reject;
        }

        public async Task<UseCaseResult<int>> ExecuteAsync(Guid tenantId, BulkActionRequest req, AdmissionUserContext user)
        {
            if (req.ApplicationIds == null || req.ApplicationIds.Count == 0)
                return UseCaseResult<int>.Warn("Select at least one application to perform a bulk action.", 400);

            int succeeded = 0;
            int skipped = 0;
            var normalizedAction = req.Action.Trim().ToUpperInvariant();

            if (normalizedAction == "REJECTED" && string.IsNullOrWhiteSpace(req.Reason))
                return UseCaseResult<int>.Warn("A shared rejection reason is required for bulk reject.", 422);

            foreach (var id in req.ApplicationIds.Distinct())
            {
                if (normalizedAction == "UNDER_REVIEW")
                {
                    var res = await _moveToReview.ExecuteAsync(tenantId, id, req.Reason ?? "Bulk moved to review.", user);
                    if (res.Success) succeeded++; else skipped++;
                }
                else if (normalizedAction == "REJECTED")
                {
                    var res = await _reject.ExecuteAsync(tenantId, new StatusReasonRequest { ApplicationId = id, Reason = req.Reason! }, user);
                    if (res.Success) succeeded++; else skipped++;
                }
                else
                {
                    return UseCaseResult<int>.Fail($"Unsupported bulk action '{req.Action}'.", 400);
                }
            }

            if (succeeded == 0)
                return UseCaseResult<int>.Warn($"No selected applications were eligible for '{normalizedAction}'. ({skipped} skipped)", 422);

            return UseCaseResult<int>.Ok($"{succeeded} application(s) updated ({skipped} skipped due to state rules).", succeeded);
        }
    }
}
