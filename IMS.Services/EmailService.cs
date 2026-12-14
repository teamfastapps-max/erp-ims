using System;
using System.Threading.Tasks;
using IMS.Models.Notification;
using IMS.Services.Interfaces;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace IMS.Services
{
    public class EmailService : IEmailService
    {
        private readonly ILogger<EmailService> _logger;

        public EmailService(ILogger<EmailService> logger)
        {
            _logger = logger;
        }

        public async Task<(bool Success, string Message)> SendEmailAsync(
            string toEmail, string subject, string bodyHtml, NotificationConfigModel? smtpConfig = null)
        {
            if (string.IsNullOrWhiteSpace(toEmail))
                return (false, "Recipient email address is missing.");

            if (smtpConfig == null || string.IsNullOrWhiteSpace(smtpConfig.SmtpHost))
                return (false, "SMTP host is not configured.");

            try
            {
                await SendMimeMessageAsync(
                    host: smtpConfig.SmtpHost,
                    port: smtpConfig.SmtpPort,
                    enableSsl: smtpConfig.EnableSsl,
                    smtpUsername: smtpConfig.SmtpUsername,
                    smtpPassword: smtpConfig.SmtpPassword,
                    fromEmail: smtpConfig.FromEmail,
                    fromName: smtpConfig.FromName,
                    toEmail: toEmail,
                    subject: subject,
                    bodyHtml: bodyHtml,
                    defaultFromEmail: "team.fastapps@gmail.com",
                    defaultFromName: "IMS ERP System",
                    timeoutMs: 15000);

                _logger.LogInformation("Transactional email sent successfully to {ToEmail} with Subject: {Subject}", toEmail, subject);
                return (true, "Email sent successfully.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send email to {ToEmail} using SMTP host {Host}:{Port}", toEmail, smtpConfig.SmtpHost, smtpConfig.SmtpPort);
                return (false, $"SMTP error: {ex.Message}");
            }
        }

        public async Task<(bool Success, string Message)> SendTestEmailAsync(SendTestEmailRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.ToEmail))
                return (false, "Please provide a valid test recipient email address.");

            if (string.IsNullOrWhiteSpace(request.SmtpHost))
                return (false, "SMTP Host is required.");

            var bodyHtml = $@"
<!DOCTYPE html>
<html>
<head>
<meta charset='utf-8' />
<style>
    body {{ font-family: 'Segoe UI', Tahoma, Geneva, Verdana, sans-serif; background: #f8fafc; margin: 0; padding: 20px; }}
    .card {{ max-width: 540px; margin: 0 auto; background: #ffffff; border-radius: 12px; border: 1px solid #e2e8f0; overflow: hidden; box-shadow: 0 4px 12px rgba(0,0,0,0.05); }}
    .header {{ background: #0f766e; color: #ffffff; padding: 20px 24px; text-align: center; }}
    .content {{ padding: 24px; color: #334155; line-height: 1.6; }}
    .badge {{ display: inline-block; background: #e3f6ec; color: #067647; font-weight: 600; padding: 4px 12px; border-radius: 999px; font-size: 13px; margin-bottom: 12px; }}
    .footer {{ background: #f1f5f9; padding: 14px 24px; text-align: center; font-size: 12px; color: #64748b; }}
</style>
</head>
<body>
    <div class='card'>
        <div class='header'>
            <h2 style='margin:0; font-size: 20px;'>SMTP Configuration Verified</h2>
        </div>
        <div class='content'>
            <span class='badge'>&#10004; Connection Successful</span>
            <h3 style='margin: 0 0 10px 0; color: #1b2230;'>SMTP Test Successful!</h3>
            <p>Your SMTP server settings have been tested and verified. Automated transactional notifications and administrative alerts can now be dispatched.</p>
            <p style='font-size: 13px; color: #64748b;'><strong>Timestamp:</strong> {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC</p>
        </div>
        <div class='footer'>
            &copy; {DateTime.UtcNow.Year} School Management System. All rights reserved.
        </div>
    </div>
</body>
</html>";

            try
            {
                await SendMimeMessageAsync(
                    host: request.SmtpHost,
                    port: request.SmtpPort,
                    enableSsl: request.EnableSsl,
                    smtpUsername: request.SmtpUsername,
                    smtpPassword: request.SmtpPassword,
                    fromEmail: request.FromEmail,
                    fromName: request.FromName,
                    toEmail: request.ToEmail,
                    subject: "Test Notification Email Configuration",
                    bodyHtml: bodyHtml,
                    defaultFromEmail: "noreply@ims-erp.com",
                    defaultFromName: "School Notifications",
                    timeoutMs: 15000);

                return (true, $"Test email successfully delivered to {request.ToEmail.Trim()}!");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Test email dispatch failed to {ToEmail} via {Host}:{Port}", request.ToEmail, request.SmtpHost, request.SmtpPort);
                return (false, $"Connection/Authentication failed: {ex.Message}");
            }
        }

        private static async Task SendMimeMessageAsync(
            string host,
            int port,
            bool enableSsl,
            string? smtpUsername,
            string? smtpPassword,
            string? fromEmail,
            string? fromName,
            string toEmail,
            string subject,
            string bodyHtml,
            string defaultFromEmail,
            string defaultFromName,
            int timeoutMs)
        {
            var cleanHost = host.Trim();
            var effectivePort = port > 0 ? port : (enableSsl ? 587 : 25);

            var resolvedFromEmail = !string.IsNullOrWhiteSpace(fromEmail)
                ? fromEmail.Trim()
                : (!string.IsNullOrWhiteSpace(smtpUsername) && smtpUsername.Contains("@") ? smtpUsername.Trim() : defaultFromEmail);
            var resolvedFromName = !string.IsNullOrWhiteSpace(fromName) ? fromName.Trim() : defaultFromName;

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(resolvedFromName, resolvedFromEmail));
            message.To.Add(MailboxAddress.Parse(toEmail.Trim()));
            message.Subject = subject;
            message.Body = new BodyBuilder { HtmlBody = bodyHtml }.ToMessageBody();

            var security = effectivePort == 465
                ? SecureSocketOptions.SslOnConnect
                : (enableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.None);

            using var client = new SmtpClient
            {
                Timeout = timeoutMs
            };

            await client.ConnectAsync(cleanHost, effectivePort, security);

            var authUser = ResolveAuthUsername(smtpUsername, resolvedFromEmail);
            if (!string.IsNullOrWhiteSpace(authUser))
            {
                await client.AuthenticateAsync(authUser, (smtpPassword ?? string.Empty).Trim());
            }

            await client.SendAsync(message);
            await client.DisconnectAsync(true);
        }

        private static string? ResolveAuthUsername(string? smtpUsername, string fallbackFromEmail)
        {
            var trimmed = smtpUsername?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) ||
                string.Equals(trimmed, "IMS_APP", StringComparison.OrdinalIgnoreCase))
            {
                return fallbackFromEmail;
            }

            return trimmed;
        }
    }
}
