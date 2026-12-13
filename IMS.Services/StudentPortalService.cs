using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Portal;
using IMS.Services.Interfaces;

namespace IMS.Services
{
    public class StudentPortalService : IStudentPortalService
    {
        private readonly IStudentPortalDAL _dal;
        private readonly IAcademicDeliveryDAL? _academicDeliveryDal;

        public StudentPortalService(IStudentPortalDAL dal, IAcademicDeliveryDAL? academicDeliveryDal = null)
        {
            _dal = dal;
            _academicDeliveryDal = academicDeliveryDal;
        }

        public async Task<PortalAuthResult> AuthenticateAsync(string email, string password)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                return new PortalAuthResult { IsAuthenticated = false, ErrorMessage = "Email and password are required." };
            }

            var auth = await _dal.AuthenticateByEmailAsync(email);
            if (!auth.IsAuthenticated)
            {
                return auth;
            }

            // Verify password
            bool passwordValid = false;
            if (string.IsNullOrEmpty(auth.StoredPassword))
            {
                // Initial password fallback: Allow "Welcome@123" if no password is set yet
                if (password == "Welcome@123" || (!string.IsNullOrEmpty(auth.StudentCode) && password == auth.StudentCode))
                {
                    passwordValid = true;
                    // Automatically hash and persist the password
                    var newHash = HashPassword(password);
                    await _dal.UpdatePasswordAsync(auth.UserId, auth.UserType, newHash);
                }
            }
            else
            {
                passwordValid = VerifyPassword(password, auth.StoredPassword);
            }

            if (!passwordValid)
            {
                return new PortalAuthResult
                {
                    IsAuthenticated = false,
                    ErrorMessage = "Invalid password. Please verify your credentials."
                };
            }

            // Do not leak stored password outside service layer
            auth.StoredPassword = null;
            return auth;
        }

        public Task<PortalDashboardViewModel> GetDashboardAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetDashboardAsync(studentId, tenantId);
        }

        public Task<StudentProfileViewModel> GetStudentProfileAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetStudentProfileAsync(studentId, tenantId);
        }

        public Task<StudentIdCardViewModel> GetStudentIdCardAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetStudentIdCardDataAsync(studentId, tenantId);
        }

        public Task<bool> UpdateStudentPhotoAsync(Guid studentId, Guid tenantId, string photoUrl)
        {
            return _dal.UpdateStudentPhotoAsync(studentId, tenantId, photoUrl);
        }

        public Task<GuardianIdCardViewModel> GetGuardianIdCardAsync(Guid? guardianId, Guid? studentId, Guid tenantId)
        {
            return _dal.GetGuardianIdCardDataAsync(guardianId, studentId, tenantId);
        }

        public Task<PortalAttendanceViewModel> GetAttendanceCalendarAsync(Guid studentId, Guid tenantId, int? month, int? year)
        {
            var now = DateTime.UtcNow;
            int m = month.HasValue && month.Value >= 1 && month.Value <= 12 ? month.Value : now.Month;
            int y = year.HasValue && year.Value >= 2000 && year.Value <= 2100 ? year.Value : now.Year;
            return _dal.GetAttendanceCalendarAsync(studentId, tenantId, m, y);
        }

        public async Task<PortalTimetableViewModel> GetTimetableAsync(Guid studentId, Guid tenantId)
        {
            var vm = await _dal.GetTimetableAsync(studentId, tenantId);
            if (_academicDeliveryDal != null)
            {
                vm.UpcomingHolidays = await _academicDeliveryDal.GetUpcomingHolidaysAsync(tenantId, 10);
            }
            return vm;
        }

        public Task<PortalClassDetailsViewModel> GetClassDetailsAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetClassDetailsAsync(studentId, tenantId);
        }

        public Task<PortalHomeTaskViewModel> GetHomeTasksAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetHomeTasksAsync(studentId, tenantId);
        }

        public Task<bool> SubmitHomeTaskAsync(Guid taskId, Guid studentId, string? content, string? attachmentUrl)
        {
            return _dal.SubmitHomeTaskAsync(taskId, studentId, content, attachmentUrl);
        }

        public async Task<PortalSyllabusViewModel> GetSyllabusAsync(Guid studentId, Guid tenantId)
        {
            var vm = await _dal.GetSyllabusAsync(studentId, tenantId);
            if (_academicDeliveryDal != null)
            {
                var (lessons, materials, classes, diary) = await _academicDeliveryDal.GetStudentLearningFeedAsync(tenantId, studentId);
                vm.LessonPlans = lessons;
                vm.StudyMaterials = materials;
                vm.OnlineClasses = classes;
                vm.DiaryEntries = diary;
            }
            return vm;
        }

        public Task<PortalMockTestViewModel> GetMockTestsAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetMockTestsAsync(studentId, tenantId);
        }

        public Task<PortalAdmitCardViewModel> GetAdmitCardAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetAdmitCardAsync(studentId, tenantId);
        }

        public Task<PortalMarkSheetViewModel> GetMarkSheetAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetMarkSheetAsync(studentId, tenantId);
        }

        public Task<PortalFeeTransactionViewModel> GetFeeTransactionsAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetFeeTransactionsAsync(studentId, tenantId);
        }

        public async Task<PortalReceiptViewModel?> GetReceiptDetailsAsync(Guid paymentId, Guid studentId, Guid tenantId)
        {
            // Enforce ownership: the receipt must belong to the active student.
            var transactions = await _dal.GetFeeTransactionsAsync(studentId, tenantId);
            if (transactions.Payments == null || !transactions.Payments.Any(p => p.PaymentId == paymentId))
            {
                return null;
            }

            return await _dal.GetReceiptDetailsAsync(paymentId, tenantId);
        }

        public async Task<(bool Success, string Message)> ApplyLeaveAsync(Guid tenantId, Guid studentId, DateTime fromDate, DateTime toDate, string leaveType, string reason, string appliedBy)
        {
            if (string.IsNullOrWhiteSpace(leaveType))
            {
                return (false, "Please select a leave type.");
            }

            if (toDate.Date < fromDate.Date)
            {
                return (false, "End date cannot be earlier than start date.");
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                return (false, "Please provide a reason for the leave application.");
            }

            // Prevent applying for the same date or overlapping dates while a Pending/Approved leave exists
            var existingLeaves = await _dal.GetLeavesAsync(studentId, tenantId);
            var overlappingLeave = existingLeaves.FirstOrDefault(l =>
                !string.Equals(l.Status, "Rejected", StringComparison.OrdinalIgnoreCase) &&
                l.FromDate.Date <= toDate.Date &&
                l.ToDate.Date >= fromDate.Date);

            if (overlappingLeave != null)
            {
                var statusLabel = string.IsNullOrWhiteSpace(overlappingLeave.Status) ? "pending" : overlappingLeave.Status.ToLowerInvariant();
                var rangeLabel = overlappingLeave.FromDate.Date == overlappingLeave.ToDate.Date
                    ? overlappingLeave.FromDate.ToString("dd MMM yyyy")
                    : $"{overlappingLeave.FromDate:dd MMM} - {overlappingLeave.ToDate:dd MMM yyyy}";
                return (false, $"You already have a {statusLabel} leave application for {rangeLabel}.");
            }

            var leaveId = Guid.NewGuid();
            var ok = await _dal.ApplyLeaveAsync(leaveId, tenantId, studentId, fromDate.Date, toDate.Date, leaveType.Trim(), reason.Trim(), appliedBy);
            return ok ? (true, "Leave application submitted successfully.") : (false, "Failed to submit leave request.");
        }

        public Task<List<StudentLeaveDto>> GetLeavesAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetLeavesAsync(studentId, tenantId);
        }

        public Task<PortalTransportViewModel> GetTransportDetailsAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetTransportDetailsAsync(studentId, tenantId);
        }

        public async Task<(bool Success, string Message)> ApplyTCAsync(Guid tenantId, Guid studentId, string reason, DateTime expectedLeavingDate)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                return (false, "Reason for Transfer Certificate is required.");
            }

            if (expectedLeavingDate.Date < DateTime.Today)
            {
                return (false, "Expected school leaving date cannot be in the past.");
            }

            var existing = await _dal.GetTCStatusAsync(studentId, tenantId);
            if (existing.Any(t =>
                string.Equals(t.Status, "Submitted", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Status, "UnderReview", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Status, "Approved", StringComparison.OrdinalIgnoreCase)))
            {
                return (false, "You already have an active Transfer Certificate application in progress.");
            }

            var tcId = Guid.NewGuid();
            var ok = await _dal.ApplyTCAsync(tcId, tenantId, studentId, reason.Trim(), expectedLeavingDate.Date);
            return ok ? (true, "Transfer Certificate application submitted successfully.") : (false, "Failed to submit TC application.");
        }

        public Task<List<TransferCertificateDto>> GetTCStatusAsync(Guid studentId, Guid tenantId)
        {
            return _dal.GetTCStatusAsync(studentId, tenantId);
        }

        public async Task<(bool Success, string Message)> DeleteLeaveAsync(Guid leaveId, Guid studentId, Guid tenantId)
        {
            // Enforce ownership: only the active student's own pending leave requests may be deleted.
            var leaves = await _dal.GetLeavesAsync(studentId, tenantId);
            var target = leaves?.FirstOrDefault(l => l.LeaveId == leaveId);
            if (target == null)
            {
                return (false, "Leave application not found or does not belong to the active student.");
            }

            if (!string.Equals(target.Status, "Pending", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Only pending leave applications can be cancelled.");
            }

            var ok = await _dal.DeleteLeaveAsync(leaveId, studentId, tenantId);
            return ok ? (true, "Leave application deleted successfully.") : (false, "Could not delete leave application.");
        }

        public async Task<(bool Success, string Message)> DeleteTCAsync(Guid tcId, Guid studentId, Guid tenantId)
        {
            // Enforce ownership: only the active student's own pending TC requests may be deleted.
            var certificates = await _dal.GetTCStatusAsync(studentId, tenantId);
            var target = certificates?.FirstOrDefault(t => t.TCId == tcId);
            if (target == null)
            {
                return (false, "Transfer Certificate application not found or does not belong to the active student.");
            }

            if (!string.Equals(target.Status, "Submitted", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(target.Status, "UnderReview", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Approved or issued Transfer Certificate requests cannot be cancelled.");
            }

            var ok = await _dal.DeleteTCAsync(tcId, studentId, tenantId);
            return ok ? (true, "Transfer Certificate application deleted successfully.") : (false, "Could not delete TC application.");
        }

        public Task<TransferCertificatePrintViewModel?> GetTCForPrintAsync(Guid tcId, Guid studentId, Guid tenantId)
        {
            return _dal.GetTCForPrintAsync(tcId, studentId, tenantId);
        }

        public Task<List<PortalNoticeDto>> GetNoticesAsync(Guid tenantId)
        {
            return _dal.GetNoticesAsync(tenantId);
        }

        public async Task<(bool Success, string Message)> ChangePasswordAsync(Guid userId, string userType, string email, string currentPassword, string newPassword)
        {
            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                return (false, "New password must be at least 6 characters long.");
            }

            if (string.IsNullOrWhiteSpace(currentPassword))
            {
                return (false, "Current password is required.");
            }

            if (string.IsNullOrWhiteSpace(email))
            {
                return (false, "Your account email could not be determined. Please sign in again.");
            }

            // Verify the current password before allowing a change.
            var auth = await _dal.AuthenticateByEmailAsync(email.Trim());
            if (!auth.IsAuthenticated || auth.UserId != userId)
            {
                return (false, "Your account could not be verified. Please sign in again.");
            }

            bool currentValid;
            if (string.IsNullOrEmpty(auth.StoredPassword))
            {
                currentValid = currentPassword == "Welcome@123"
                    || (!string.IsNullOrEmpty(auth.StudentCode) && currentPassword == auth.StudentCode);
            }
            else
            {
                currentValid = VerifyPassword(currentPassword, auth.StoredPassword);
            }

            if (!currentValid)
            {
                return (false, "The current password you entered is incorrect.");
            }

            var hashed = HashPassword(newPassword);
            var ok = await _dal.UpdatePasswordAsync(userId, userType, hashed);
            return ok ? (true, "Password changed successfully.") : (false, "Failed to update password.");
        }

        public async Task<bool> SetPasswordDirectAsync(Guid userId, string userType, string plainPassword)
        {
            var hashed = HashPassword(plainPassword);
            return await _dal.SetUserPasswordAsync(userId, userType, hashed);
        }

        public async Task<(bool Success, string Message, string? DemoResetUrl)> ForgotPasswordAsync(string email, string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return (false, "Please provide a valid registered email address.", null);
            }

            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            var otp = RandomNumberGenerator.GetInt32(100000, 999999).ToString();

            var res = await _dal.GeneratePasswordResetTokenAsync(email.Trim(), token, otp, 30);
            if (!res.Success)
            {
                return (false, res.Message, null);
            }

            var cleanBase = string.IsNullOrEmpty(baseUrl) ? string.Empty : baseUrl.TrimEnd('/');
            var resetUrl = $"{cleanBase}/StudentPortal/Auth/ResetPassword?token={token}";

            return (true, res.Message, resetUrl);
        }

        public async Task<(bool Success, string Message)> ResetPasswordWithTokenAsync(string token, string newPassword)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return (false, "Reset token is missing or invalid.");
            }
            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                return (false, "Password must be at least 6 characters long.");
            }

            var hashed = HashPassword(newPassword);
            return await _dal.ResetPasswordWithTokenAsync(token.Trim(), hashed);
        }

        #region Password Hashing Helper
        private static string HashPassword(string password)
        {
            byte[] salt = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(salt);
            }

            using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, 10000, HashAlgorithmName.SHA256);
            byte[] hash = pbkdf2.GetBytes(32);

            return $"{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
        }

        private static bool VerifyPassword(string enteredPassword, string storedHash)
        {
            if (string.IsNullOrEmpty(storedHash)) return false;

            // Plaintext fallback check (if legacy or admin-seeded plain text)
            if (!storedHash.Contains(":"))
            {
                return enteredPassword == storedHash;
            }

            var parts = storedHash.Split(':');
            if (parts.Length != 2) return false;

            byte[] salt = Convert.FromBase64String(parts[0]);
            byte[] storedSubkey = Convert.FromBase64String(parts[1]);

            using var pbkdf2 = new Rfc2898DeriveBytes(enteredPassword, salt, 10000, HashAlgorithmName.SHA256);
            byte[] generatedSubkey = pbkdf2.GetBytes(32);

            return CryptographicOperations.FixedTimeEquals(storedSubkey, generatedSubkey);
        }
        #endregion
    }
}
