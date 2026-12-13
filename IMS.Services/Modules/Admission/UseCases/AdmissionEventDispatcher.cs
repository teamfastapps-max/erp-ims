using System;
using System.Threading.Tasks;
using IMS.Models.Modules.Admission;
using IMS.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace IMS.Services.Modules.Admission.UseCases
{
    public interface IAdmissionEventDispatcher
    {
        Task DispatchSubmittedAsync(StudentApplication app);
        Task DispatchDocumentsRequestedAsync(StudentApplication app, string requestMessage);
        Task DispatchApprovedAsync(StudentApplication app);
        Task DispatchRejectedAsync(StudentApplication app, string reason);
        Task DispatchEnrolledAsync(StudentApplication app, EnrollStudentResult result);
    }

    /// <summary>
    /// Publishes admission lifecycle events to notifications and email without blocking core DB commits.
    /// </summary>
    public class AdmissionEventDispatcher : IAdmissionEventDispatcher
    {
        private readonly INotificationService? _notifications;
        private readonly IEmailService? _email;
        private readonly ILogger<AdmissionEventDispatcher> _logger;

        public AdmissionEventDispatcher(
            ILogger<AdmissionEventDispatcher> logger,
            INotificationService? notifications = null,
            IEmailService? email = null)
        {
            _logger = logger;
            _notifications = notifications;
            _email = email;
        }

        public async Task DispatchSubmittedAsync(StudentApplication app)
        {
            await SafeNotifyAsync(
                app.TenantId,
                "ADMISSION_SUBMITTED",
                $"Application Submitted: {app.ApplicationNo}",
                $"{app.FullName} submitted an application for {app.ClassName ?? "Admission"}.",
                $"/Admissions/Details/{app.Id}",
                "ADMISSION_OFFICER",
                app.Email);

            await SafeEmailAsync(
                app.Email,
                $"Application Received — {app.ApplicationNo}",
                $"<p>Dear {app.FullName},</p><p>Your application <strong>{app.ApplicationNo}</strong> has been received and queued for review.</p>");
        }

        public async Task DispatchDocumentsRequestedAsync(StudentApplication app, string requestMessage)
        {
            await SafeNotifyAsync(
                app.TenantId,
                "ADMISSION_DOCS_REQUESTED",
                $"Documents Required: {app.ApplicationNo}",
                $"Action needed for {app.FullName}: {requestMessage}",
                $"/Admissions/Track?appNo={Uri.EscapeDataString(app.ApplicationNo)}",
                "GUARDIAN",
                app.Email);

            await SafeEmailAsync(
                app.Email,
                $"Action Required: Missing Documents ({app.ApplicationNo})",
                $"<p>Dear {app.FullName},</p><p>Please upload the requested documents for application <strong>{app.ApplicationNo}</strong>:</p><blockquote>{System.Net.WebUtility.HtmlEncode(requestMessage)}</blockquote>");
        }

        public async Task DispatchApprovedAsync(StudentApplication app)
        {
            await SafeNotifyAsync(
                app.TenantId,
                "ADMISSION_APPROVED",
                $"Application Approved: {app.ApplicationNo}",
                $"{app.FullName} approved for {app.ClassName} ({app.SectionName}). Fee Net Payable: INR {app.NetPayableAmount:N2}.",
                $"/Admissions/Details/{app.Id}",
                "ACCOUNTANT",
                app.Email);

            await SafeEmailAsync(
                app.Email,
                $"Congratulations! Application Approved — {app.ApplicationNo}",
                $"<p>Dear {app.FullName},</p><p>Your application <strong>{app.ApplicationNo}</strong> is approved. Please complete your admission fee payment of <strong>INR {app.AdmissionPayableAmount:N2}</strong> to finalize enrollment.</p>");
        }

        public async Task DispatchRejectedAsync(StudentApplication app, string reason)
        {
            await SafeNotifyAsync(
                app.TenantId,
                "ADMISSION_REJECTED",
                $"Application Decision: {app.ApplicationNo}",
                $"Application {app.ApplicationNo} was marked Rejected. Reason: {reason}",
                $"/Admissions/Track?appNo={Uri.EscapeDataString(app.ApplicationNo)}",
                "GUARDIAN",
                app.Email);

            await SafeEmailAsync(
                app.Email,
                $"Admission Update — {app.ApplicationNo}",
                $"<p>Dear {app.FullName},</p><p>We regret to inform you that application <strong>{app.ApplicationNo}</strong> was not approved.</p><p>Reason: {System.Net.WebUtility.HtmlEncode(reason)}</p>");
        }

        public async Task DispatchEnrolledAsync(StudentApplication app, EnrollStudentResult result)
        {
            await SafeNotifyAsync(
                app.TenantId,
                "STUDENT_ENROLLED",
                $"Student Enrolled: {result.AdmissionNumber}",
                $"{app.FullName} enrolled in {app.ClassName} ({app.SectionName}). Admission No: {result.AdmissionNumber}.",
                $"/Admissions/Details/{app.Id}",
                "TENANT_ADMIN",
                app.Email);

            var portalHtml = !string.IsNullOrWhiteSpace(result.GeneratedPortalPassword)
                ? $"<p><strong>Student Portal Login:</strong> {System.Net.WebUtility.HtmlEncode(result.PortalUsername)}<br/><strong>Temporary Password:</strong> <code>{System.Net.WebUtility.HtmlEncode(result.GeneratedPortalPassword)}</code><br/>Sign in at <a href='/Student/Login'>/Student/Login</a> and change your password after signing in.</p>"
                : $"<p>Sign in to the Student Portal at <a href='/Student/Login'>/Student/Login</a> using your existing credentials.</p>";

            await SafeEmailAsync(
                app.Email,
                $"Welcome! Enrollment Confirmed — {result.AdmissionNumber}",
                $"<p>Dear {System.Net.WebUtility.HtmlEncode(app.FullName)},</p><p>Your enrollment is confirmed. <strong>Admission No: {System.Net.WebUtility.HtmlEncode(result.AdmissionNumber)}</strong>, Roll No: {result.RollNumber}.</p>{portalHtml}");
        }

        private async Task SafeNotifyAsync(Guid tenantId, string code, string title, string message, string url, string role, string? email)
        {
            if (_notifications == null) return;
            try
            {
                await _notifications.RaiseNotificationAsync(tenantId, code, title, message, url, role, null, email);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Non-fatal notification dispatch failure for event {Code}", code);
            }
        }

        private async Task SafeEmailAsync(string? to, string subject, string html)
        {
            if (_email == null || string.IsNullOrWhiteSpace(to)) return;
            try
            {
                await _email.SendEmailAsync(to, subject, html);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Non-fatal email dispatch failure to {Email}", to);
            }
        }
    }
}
