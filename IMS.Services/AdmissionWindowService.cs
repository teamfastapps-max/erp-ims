using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Academic;
using IMS.Models.Common;
using IMS.Services.Common;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace IMS.Services
{
    public class AdmissionWindowService : IAdmissionWindowService
    {
        private readonly IAdmissionWindowDAL _dal;
        private readonly IAdmissionApplicationDAL _appDal;
        private readonly IMasterService _masterService;
        private readonly IAppTimeProvider _timeProvider;
        private readonly INotificationService? _notificationService;
        private readonly ILogger<AdmissionWindowService> _logger;
        private readonly string _defaultTimeZoneId;

        public AdmissionWindowService(
            IAdmissionWindowDAL dal,
            IAdmissionApplicationDAL appDal,
            IMasterService masterService,
            IAppTimeProvider timeProvider,
            ILogger<AdmissionWindowService> logger,
            INotificationService? notificationService = null,
            IConfiguration? configuration = null)
        {
            _dal = dal;
            _appDal = appDal;
            _masterService = masterService;
            _timeProvider = timeProvider;
            _logger = logger;
            _notificationService = notificationService;
            _defaultTimeZoneId = configuration?["AdmissionWindow:TimeZoneId"] ?? SystemAppTimeProvider.DefaultTimeZoneId;
        }

        public async Task<Guid?> ResolveDefaultAcademicYearIdAsync(Guid tenantId)
            => await _dal.GetCurrentAcademicSessionIdAsync(tenantId);

        public async Task<AdmissionWindowCheckResult> CheckAsync(
            Guid tenantId,
            Guid? academicYearId,
            string admissionType,
            AdmissionWindowUserContext? user,
            DateTime? asOfUtc = null,
            Guid? applicationId = null,
            bool isDraftSave = false,
            bool isPaymentCallback = false)
        {
            var normalizedType = AdmissionWindowType.Normalize(admissionType);
            var typeLabel = AdmissionWindowType.ToDisplayLabel(normalizedType);
            var targetSessionId = academicYearId.HasValue && academicYearId.Value != Guid.Empty
                ? academicYearId.Value
                : (await _dal.GetCurrentAcademicSessionIdAsync(tenantId)) ?? Guid.Empty;

            var settings = await _dal.GetPolicySettingsAsync(tenantId);
            var tzId = string.IsNullOrWhiteSpace(settings.TimeZoneId) ? _defaultTimeZoneId : settings.TimeZoneId;

            var utcNow = asOfUtc ?? _timeProvider.UtcNow;
            var localNow = _timeProvider.ConvertUtcToTimeZone(utcNow, tzId);
            var localDate = localNow.Date;

            var sessionBounds = targetSessionId != Guid.Empty
                ? await _dal.GetAcademicSessionBoundsAsync(targetSessionId, tenantId)
                : null;
            var sessionName = sessionBounds?.Name ?? "Selected Session";
            var shortSession = ExtractShortYearLabel(sessionName);

            bool overrideAvailable = CanUserOverride(user, settings);

            if (targetSessionId == Guid.Empty)
            {
                return new AdmissionWindowCheckResult
                {
                    Allowed = false,
                    Status = AdmissionWindowLiveStatus.None,
                    StatusBadgeText = "No Session",
                    Reason = "No active academic session found.",
                    Message = "No active Academic Session is configured. Contact Administration.",
                    OverrideAvailable = overrideAvailable,
                    AdmissionType = normalizedType,
                    TimeZoneId = tzId,
                    CheckedLocalTime = localNow
                };
            }

            var windows = await _dal.GetAllAsync(tenantId, targetSessionId, normalizedType);
            var activeWindows = windows.Where(w => w.AW_IsActive).OrderBy(w => w.AW_StartDate).ToList();

            // Evaluate current date against active windows
            var matchingToday = activeWindows.FirstOrDefault(w =>
                w.AW_StartDate.Date <= localDate && w.AW_EndDate.Date >= localDate);

            // Next upcoming open (unpaused) window
            var nextUpcoming = activeWindows
                .Where(w => !w.AW_IsPaused && w.AW_StartDate.Date > localDate)
                .OrderBy(w => w.AW_StartDate)
                .FirstOrDefault();

            // Recently closed or inactive fallback for date/custom message display
            var mostRelevantClosed = activeWindows
                .Where(w => w.AW_EndDate.Date < localDate)
                .OrderByDescending(w => w.AW_EndDate)
                .FirstOrDefault() ?? windows.OrderByDescending(w => w.AW_EndDate).FirstOrDefault();

            if (matchingToday != null && !matchingToday.AW_IsPaused)
            {
                int daysLeft = Math.Max(0, (matchingToday.AW_EndDate.Date - localDate).Days);
                string badge = daysLeft == 0 ? "Open (Ends today)" : $"Open ({daysLeft} day{(daysLeft == 1 ? "" : "s")} left)";
                string range = $"{typeLabel}s open {matchingToday.AW_StartDate:dd MMM yyyy} - {matchingToday.AW_EndDate:dd MMM yyyy}";

                return new AdmissionWindowCheckResult
                {
                    Allowed = true,
                    Status = AdmissionWindowLiveStatus.Open,
                    StatusBadgeText = badge,
                    Reason = $"{typeLabel} window is open ({badge}).",
                    Message = range,
                    DateRangeDisplay = range,
                    DaysRemaining = daysLeft,
                    Window = matchingToday,
                    NextWindow = nextUpcoming,
                    OverrideAvailable = overrideAvailable,
                    AcademicYearName = sessionName,
                    AdmissionType = normalizedType,
                    TimeZoneId = tzId,
                    CheckedLocalTime = localNow
                };
            }

            // Edge Case 2: Payment gateway callback completion when application was already submitted inside window (or via valid override)
            if (isPaymentCallback && applicationId.HasValue && applicationId.Value != Guid.Empty)
            {
                var app = await _appDal.GetByIdAsync(applicationId.Value, tenantId);
                if (app != null && (!app.AA_IsDraft && app.AA_SubmittedAt.HasValue))
                {
                    return new AdmissionWindowCheckResult
                    {
                        Allowed = true,
                        Status = matchingToday?.AW_IsPaused == true ? AdmissionWindowLiveStatus.Paused : AdmissionWindowLiveStatus.Closed,
                        StatusBadgeText = "Payment Completion Allowed",
                        Reason = "In-progress payment allowed because application was submitted while the window was open.",
                        Message = "Payment completion allowed for submitted application.",
                        Window = matchingToday ?? mostRelevantClosed,
                        NextWindow = nextUpcoming,
                        OverrideAvailable = overrideAvailable,
                        AcademicYearName = sessionName,
                        AdmissionType = normalizedType,
                        TimeZoneId = tzId,
                        CheckedLocalTime = localNow
                    };
                }
            }

            // Edge Case 1: Draft started inside the window — allow only when DraftGraceDays > 0 and still within grace
            if (!isDraftSave && applicationId.HasValue && applicationId.Value != Guid.Empty && settings.DraftGraceDays > 0)
            {
                var existingApp = await _appDal.GetByIdAsync(applicationId.Value, tenantId);
                if (existingApp != null && existingApp.AA_IsDraft)
                {
                    var createdLocal = _timeProvider.ConvertUtcToTimeZone(existingApp.AA_CreatedAt, tzId).Date;
                    var draftOriginWindow = activeWindows.FirstOrDefault(w =>
                        !w.AW_IsPaused && w.AW_StartDate.Date <= createdLocal && w.AW_EndDate.Date >= createdLocal);
                    if (draftOriginWindow != null && localDate <= draftOriginWindow.AW_EndDate.Date.AddDays(settings.DraftGraceDays))
                    {
                        return new AdmissionWindowCheckResult
                        {
                            Allowed = true,
                            Status = AdmissionWindowLiveStatus.Closed,
                            StatusBadgeText = "Draft Grace Period",
                            Reason = $"Draft completion allowed within {settings.DraftGraceDays}-day grace period.",
                            Message = $"Completing draft under {settings.DraftGraceDays}-day grace extension.",
                            Window = draftOriginWindow,
                            NextWindow = nextUpcoming,
                            OverrideAvailable = overrideAvailable,
                            AcademicYearName = sessionName,
                            AdmissionType = normalizedType,
                            TimeZoneId = tzId,
                            CheckedLocalTime = localNow
                        };
                    }
                }
            }

            // Outside open window -> determine exact blocked status and message
            if (matchingToday != null && matchingToday.AW_IsPaused)
            {
                string custom = !string.IsNullOrWhiteSpace(matchingToday.AW_ClosedMessage)
                    ? matchingToday.AW_ClosedMessage
                    : $"{typeLabel} window for {sessionName} ({matchingToday.AW_StartDate:dd MMM yyyy} - {matchingToday.AW_EndDate:dd MMM yyyy}) is temporarily paused.";
                return new AdmissionWindowCheckResult
                {
                    Allowed = false,
                    Status = AdmissionWindowLiveStatus.Paused,
                    StatusBadgeText = "Paused",
                    Reason = custom,
                    Message = custom,
                    DateRangeDisplay = $"{typeLabel}s ({matchingToday.AW_StartDate:dd MMM yyyy} - {matchingToday.AW_EndDate:dd MMM yyyy}) — Paused",
                    Window = matchingToday,
                    NextWindow = nextUpcoming,
                    OverrideAvailable = overrideAvailable,
                    AcademicYearName = sessionName,
                    AdmissionType = normalizedType,
                    TimeZoneId = tzId,
                    CheckedLocalTime = localNow
                };
            }

            if (nextUpcoming != null)
            {
                int daysUntil = Math.Max(1, (nextUpcoming.AW_StartDate.Date - localDate).Days);
                string upcomingMsg = !string.IsNullOrWhiteSpace(nextUpcoming.AW_ClosedMessage)
                    ? nextUpcoming.AW_ClosedMessage
                    : $"{typeLabel}s for {shortSession} will open on {nextUpcoming.AW_StartDate:dd MMM yyyy}.";
                return new AdmissionWindowCheckResult
                {
                    Allowed = false,
                    Status = AdmissionWindowLiveStatus.Upcoming,
                    StatusBadgeText = $"Opens in {daysUntil} day{(daysUntil == 1 ? "" : "s")}",
                    Reason = upcomingMsg,
                    Message = upcomingMsg,
                    DateRangeDisplay = $"{typeLabel}s open {nextUpcoming.AW_StartDate:dd MMM yyyy} - {nextUpcoming.AW_EndDate:dd MMM yyyy}",
                    DaysUntilOpen = daysUntil,
                    Window = mostRelevantClosed,
                    NextWindow = nextUpcoming,
                    OverrideAvailable = overrideAvailable,
                    AcademicYearName = sessionName,
                    AdmissionType = normalizedType,
                    TimeZoneId = tzId,
                    CheckedLocalTime = localNow
                };
            }

            if (mostRelevantClosed != null)
            {
                var status = !mostRelevantClosed.AW_IsActive ? AdmissionWindowLiveStatus.Inactive : AdmissionWindowLiveStatus.Closed;
                string closedMsg = !string.IsNullOrWhiteSpace(mostRelevantClosed.AW_ClosedMessage)
                    ? mostRelevantClosed.AW_ClosedMessage
                    : $"{typeLabel} window for {sessionName} is closed (was open {mostRelevantClosed.AW_StartDate:dd MMM yyyy} - {mostRelevantClosed.AW_EndDate:dd MMM yyyy}).";

                return new AdmissionWindowCheckResult
                {
                    Allowed = false,
                    Status = status,
                    StatusBadgeText = "Closed",
                    Reason = closedMsg,
                    Message = closedMsg,
                    DateRangeDisplay = $"{typeLabel}s ({mostRelevantClosed.AW_StartDate:dd MMM yyyy} - {mostRelevantClosed.AW_EndDate:dd MMM yyyy}) — Closed",
                    Window = mostRelevantClosed,
                    OverrideAvailable = overrideAvailable,
                    AcademicYearName = sessionName,
                    AdmissionType = normalizedType,
                    TimeZoneId = tzId,
                    CheckedLocalTime = localNow
                };
            }

            string noWindowMsg = $"No {typeLabel} window is configured for {sessionName}. Admissions are closed.";
            return new AdmissionWindowCheckResult
            {
                Allowed = false,
                Status = AdmissionWindowLiveStatus.None,
                StatusBadgeText = "Closed",
                Reason = noWindowMsg,
                Message = noWindowMsg,
                DateRangeDisplay = $"{typeLabel}s — Closed",
                OverrideAvailable = overrideAvailable,
                AcademicYearName = sessionName,
                AdmissionType = normalizedType,
                TimeZoneId = tzId,
                CheckedLocalTime = localNow
            };
        }

        public async Task<AdmissionWindowEnforcementOutcome> EnforceAsync(
            Guid tenantId,
            Guid? academicYearId,
            string admissionType,
            AdmissionWindowUserContext? user,
            bool overrideRequested,
            string? overrideReason,
            string actionSource,
            Guid? applicationId = null,
            Guid? enrollmentId = null,
            Guid? studentId = null,
            string? applicantName = null,
            bool isDraftSave = false,
            bool isPaymentCallback = false)
        {
            var check = await CheckAsync(tenantId, academicYearId, admissionType, user, null, applicationId, isDraftSave, isPaymentCallback);
            if (check.Allowed)
            {
                return new AdmissionWindowEnforcementOutcome
                {
                    Allowed = true,
                    HttpStatusCode = 200,
                    Message = check.Message,
                    OverrideUsed = false,
                    EffectiveWindowId = check.Window?.AW_Id,
                    CheckResult = check
                };
            }

            // Outside the window -> Check Admin / Permission Override
            if (!overrideRequested)
            {
                return new AdmissionWindowEnforcementOutcome
                {
                    Allowed = false,
                    HttpStatusCode = check.OverrideAvailable ? 422 : 403,
                    Message = check.OverrideAvailable
                        ? $"{check.Message} Check 'Admit as Admin Override' and enter a reason to proceed."
                        : check.Message,
                    CheckResult = check
                };
            }

            if (!check.OverrideAvailable)
            {
                return new AdmissionWindowEnforcementOutcome
                {
                    Allowed = false,
                    HttpStatusCode = 403,
                    Message = "Forbidden: You do not have permission to override a closed admission window.",
                    CheckResult = check
                };
            }

            if (string.IsNullOrWhiteSpace(overrideReason) || overrideReason.Trim().Length < 3)
            {
                return new AdmissionWindowEnforcementOutcome
                {
                    Allowed = false,
                    HttpStatusCode = 422,
                    Message = "A mandatory override reason (minimum 3 characters) is required when admitting outside the admission window.",
                    CheckResult = check
                };
            }

            var targetSessionId = academicYearId.HasValue && academicYearId.Value != Guid.Empty
                ? academicYearId.Value
                : (await _dal.GetCurrentAcademicSessionIdAsync(tenantId)) ?? Guid.Empty;

            var trimmedReason = overrideReason.Trim();
            try
            {
                await _dal.InsertOverrideLogAsync(new AdmissionWindowOverrideLog
                {
                    AWO_Id = Guid.NewGuid(),
                    AWO_TenantId = tenantId,
                    AWO_AcademicYearId = targetSessionId,
                    AWO_WindowId = check.Window?.AW_Id,
                    AWO_AdmissionType = check.AdmissionType,
                    AWO_ApplicationId = applicationId,
                    AWO_EnrollmentId = enrollmentId,
                    AWO_StudentId = studentId,
                    AWO_ApplicantName = applicantName,
                    AWO_ActionSource = actionSource,
                    AWO_OverrideReason = trimmedReason,
                    AWO_OverriddenBy = user?.UserId == Guid.Empty ? null : user?.UserId,
                    AWO_OverriddenByName = user?.UserName,
                    AWO_OverriddenAtUtc = _timeProvider.UtcNow,
                    AWO_TimeZoneId = check.TimeZoneId
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed writing AdmissionWindowOverride log for {Source}", actionSource);
                throw;
            }

            check.OverrideUsed = true;
            return new AdmissionWindowEnforcementOutcome
            {
                Allowed = true,
                HttpStatusCode = 200,
                Message = "Proceeded using Admin window override.",
                OverrideUsed = true,
                OverrideReason = trimmedReason,
                EffectiveWindowId = check.Window?.AW_Id,
                CheckResult = check
            };
        }

        public Task<bool> IsExistingStudentTryingNewAdmissionAsync(
            Guid tenantId, string? firstName, string? lastName, DateTime? dob, string? phone, string? aadhaarNumber)
            => _dal.CheckExistingStudentIdentityAsync(tenantId, firstName, lastName, dob, phone, aadhaarNumber);

        public Task LinkApplicationWindowAsync(Guid applicationId, Guid? windowId, bool overrideUsed, string? reason, Guid? overrideBy)
            => _dal.LinkApplicationWindowAsync(
                applicationId, windowId, overrideUsed, reason,
                overrideBy.HasValue && overrideBy.Value != Guid.Empty ? overrideBy : null,
                overrideUsed ? _timeProvider.UtcNow : null);

        public Task LinkEnrollmentWindowAsync(Guid enrollmentId, Guid? windowId, bool overrideUsed, string? reason)
            => _dal.LinkEnrollmentWindowAsync(enrollmentId, windowId, overrideUsed, reason);

        public async Task<AdmissionWindowIndexViewModel> GetIndexViewModelAsync(Guid tenantId, Guid? academicYearId = null, string? admissionType = null)
        {
            var settings = await _dal.GetPolicySettingsAsync(tenantId);
            var localNow = _timeProvider.ConvertUtcToTimeZone(_timeProvider.UtcNow, settings.TimeZoneId);
            var localDate = localNow.Date;
            var windows = await _dal.GetAllAsync(tenantId, academicYearId, admissionType);

            var vm = new AdmissionWindowIndexViewModel
            {
                AcademicYearFilter = academicYearId,
                AdmissionTypeFilter = admissionType,
                Policy = settings,
                AcademicYearOptions = MasterSelectListHelper.BuildSelectList(null, _masterService, "AcademicYear", academicYearId?.ToString(), activeOnly: true),
                CurrentLocalTimeDisplay = $"{localNow:dd MMM yyyy HH:mm} ({settings.TimeZoneId})"
            };

            foreach (var w in windows)
            {
                vm.Windows.Add(ToListItem(w, localDate));
            }
            return vm;
        }

        public async Task<AdmissionWindowFormModel?> GetFormAsync(Guid tenantId, Guid? id = null)
        {
            if (!id.HasValue || id.Value == Guid.Empty)
                return new AdmissionWindowFormModel { AW_StartDate = DateTime.Today, AW_EndDate = DateTime.Today.AddDays(30) };

            var w = await _dal.GetByIdAsync(id.Value, tenantId);
            if (w == null) return null;
            return new AdmissionWindowFormModel
            {
                AW_Id = w.AW_Id,
                AW_AcademicYearId = w.AW_AcademicYearId,
                AW_AdmissionType = w.AW_AdmissionType,
                AW_WindowName = w.AW_WindowName,
                AW_StartDate = w.AW_StartDate,
                AW_EndDate = w.AW_EndDate,
                AW_IsActive = w.AW_IsActive,
                AW_IsPaused = w.AW_IsPaused,
                AW_ClosedMessage = w.AW_ClosedMessage
            };
        }

        public async Task<ServiceResult> SaveWindowAsync(Guid tenantId, AdmissionWindowFormModel model, Guid? userId)
        {
            if (model == null) return ServiceResult.Fail("Invalid window payload.");
            if (model.AW_AcademicYearId == Guid.Empty) return ServiceResult.Fail("Academic Session is required.");
            if (!model.AW_StartDate.HasValue || !model.AW_EndDate.HasValue) return ServiceResult.Fail("Start Date and End Date are required.");

            var start = model.AW_StartDate.Value.Date;
            var end = model.AW_EndDate.Value.Date;
            if (start > end) return ServiceResult.Fail("Start Date must be on or before End Date.");

            var normalizedType = AdmissionWindowType.Normalize(model.AW_AdmissionType);
            var session = await _dal.GetAcademicSessionBoundsAsync(model.AW_AcademicYearId, tenantId);
            if (session == null) return ServiceResult.Fail("Selected Academic Session not found.");
            if (!session.Value.IsActive) return ServiceResult.Fail($"Academic Session '{session.Value.Name}' is inactive. Only active sessions can have admission windows.");

            var overlap = await _dal.FindOverlapAsync(tenantId, model.AW_AcademicYearId, normalizedType, start, end, model.AW_Id);
            if (overlap != null)
            {
                return ServiceResult.Fail($"Windows overlap for this session and type ('{overlap.AW_WindowName}': {overlap.AW_StartDate:dd MMM yyyy} - {overlap.AW_EndDate:dd MMM yyyy}).");
            }

            var entity = new AdmissionWindow
            {
                AW_Id = model.AW_Id ?? Guid.NewGuid(),
                AW_TenantId = tenantId,
                AW_AcademicYearId = model.AW_AcademicYearId,
                AW_AdmissionType = normalizedType,
                AW_WindowName = string.IsNullOrWhiteSpace(model.AW_WindowName) ? "Regular Window" : model.AW_WindowName.Trim(),
                AW_StartDate = start,
                AW_EndDate = end,
                AW_IsActive = model.AW_IsActive,
                AW_IsPaused = model.AW_IsPaused,
                AW_ClosedMessage = string.IsNullOrWhiteSpace(model.AW_ClosedMessage) ? null : model.AW_ClosedMessage.Trim(),
                AW_CreatedBy = userId == Guid.Empty ? null : userId,
                AW_UpdatedBy = userId == Guid.Empty ? null : userId
            };

            string extraNote = string.Empty;
            if (session.Value.StartDate.HasValue && session.Value.EndDate.HasValue &&
                (start < session.Value.StartDate.Value.Date || end > session.Value.EndDate.Value.Date))
            {
                extraNote = $" Note: Dates fall outside {session.Value.Name} bounds ({session.Value.StartDate:dd MMM yyyy} - {session.Value.EndDate:dd MMM yyyy}).";
            }

            var existing = (model.AW_Id.HasValue && model.AW_Id.Value != Guid.Empty)
                ? await _dal.GetByIdAsync(model.AW_Id.Value, tenantId)
                : null;

            if (existing != null)
            {
                var ok = await _dal.UpdateAsync(entity);
                if (!ok) return ServiceResult.Fail("Admission window not found.");

                if (existing.LinkedAdmissionsCount > 0)
                    extraNote += $" {existing.LinkedAdmissionsCount} existing admission(s) under this window remain unaffected (changes apply to future admissions only).";

                return ServiceResult.Ok($"Admission window saved successfully.{extraNote}".Trim(), entity.AW_Id);
            }

            var id = await _dal.CreateAsync(entity);
            return ServiceResult.Ok($"Admission window saved successfully.{extraNote}".Trim(), id);
        }

        public async Task<ServiceResult> ExtendEndDateAsync(Guid tenantId, Guid id, DateTime newEndDate, Guid? userId)
        {
            var existing = await _dal.GetByIdAsync(id, tenantId);
            if (existing == null) return ServiceResult.Fail("Admission window not found.");
            if (newEndDate.Date < existing.AW_StartDate.Date)
                return ServiceResult.Fail("New End Date cannot be earlier than the window Start Date.");

            var overlap = await _dal.FindOverlapAsync(tenantId, existing.AW_AcademicYearId, existing.AW_AdmissionType, existing.AW_StartDate, newEndDate.Date, id);
            if (overlap != null)
                return ServiceResult.Fail($"Windows overlap for this session and type ('{overlap.AW_WindowName}').");

            existing.AW_EndDate = newEndDate.Date;
            existing.AW_UpdatedBy = userId == Guid.Empty ? null : userId;
            await _dal.UpdateAsync(existing);
            return ServiceResult.Ok($"Window end date extended to {newEndDate:dd MMM yyyy} successfully.");
        }

        public async Task<ServiceResult> CloseEarlyAsync(Guid tenantId, Guid id, Guid? userId)
        {
            var existing = await _dal.GetByIdAsync(id, tenantId);
            if (existing == null) return ServiceResult.Fail("Admission window not found.");

            var settings = await _dal.GetPolicySettingsAsync(tenantId);
            var localDate = _timeProvider.ConvertUtcToTimeZone(_timeProvider.UtcNow, settings.TimeZoneId).Date;

            if (localDate > existing.AW_StartDate.Date)
            {
                existing.AW_EndDate = localDate.AddDays(-1);
                existing.AW_UpdatedBy = userId == Guid.Empty ? null : userId;
                await _dal.UpdateAsync(existing);
            }
            else
            {
                await _dal.SetActiveAsync(id, tenantId, false, userId == Guid.Empty ? null : userId);
            }
            return ServiceResult.Ok("Admission window closed early.");
        }

        public async Task<ServiceResult> SetPausedAsync(Guid tenantId, Guid id, bool isPaused, Guid? userId)
        {
            var ok = await _dal.SetPausedAsync(id, tenantId, isPaused, userId == Guid.Empty ? null : userId);
            return ok
                ? ServiceResult.Ok(isPaused ? "Admission window paused." : "Admission window resumed.")
                : ServiceResult.Fail("Admission window not found.");
        }

        public async Task<ServiceResult> SetActiveAsync(Guid tenantId, Guid id, bool isActive, Guid? userId)
        {
            var ok = await _dal.SetActiveAsync(id, tenantId, isActive, userId == Guid.Empty ? null : userId);
            return ok
                ? ServiceResult.Ok(isActive ? "Admission window activated." : "Admission window deactivated.")
                : ServiceResult.Fail("Admission window not found.");
        }

        public async Task<ServiceResult> DeleteWindowAsync(Guid tenantId, Guid id, Guid? userId)
        {
            var existing = await _dal.GetByIdAsync(id, tenantId);
            if (existing == null) return ServiceResult.Fail("Admission window not found.");

            var ok = await _dal.SoftDeleteAsync(id, tenantId, userId == Guid.Empty ? null : userId);
            if (!ok) return ServiceResult.Fail("Unable to delete admission window.");

            var impactMsg = existing.LinkedAdmissionsCount > 0
                ? $"Admission window deleted. {existing.LinkedAdmissionsCount} admission(s) recorded under this window remain preserved."
                : "Admission window deleted successfully.";
            return ServiceResult.Ok(impactMsg);
        }

        public async Task<ServiceResult> CopyFromSessionAsync(Guid tenantId, Guid sourceYearId, Guid targetYearId, Guid? userId)
        {
            if (sourceYearId == Guid.Empty || targetYearId == Guid.Empty)
                return ServiceResult.Fail("Source and target academic sessions are required.");
            if (sourceYearId == targetYearId)
                return ServiceResult.Fail("Source and target academic sessions must be different.");

            var count = await _dal.CopyFromSessionAsync(tenantId, sourceYearId, targetYearId, userId == Guid.Empty ? null : userId);
            return count > 0
                ? ServiceResult.Ok($"Copied {count} non-overlapping admission window(s) successfully.")
                : ServiceResult.Fail("No non-overlapping windows were available to copy.");
        }

        public Task<AdmissionWindowPolicySettings> GetPolicySettingsAsync(Guid tenantId)
            => _dal.GetPolicySettingsAsync(tenantId);

        public async Task<ServiceResult> SavePolicySettingsAsync(Guid tenantId, AdmissionWindowPolicySettings settings)
        {
            if (settings == null) return ServiceResult.Fail("Invalid policy settings.");
            settings.TimeZoneId = string.IsNullOrWhiteSpace(settings.TimeZoneId) ? "Asia/Kolkata" : settings.TimeZoneId.Trim();
            settings.DraftGraceDays = Math.Clamp(settings.DraftGraceDays, 0, 90);
            await _dal.SavePolicySettingsAsync(tenantId, settings);
            return ServiceResult.Ok("Admission window policy settings updated successfully.");
        }

        public async Task<AdmissionWindowOverridesReportViewModel> GetOverridesReportAsync(
            Guid tenantId, Guid? academicYearId = null, string? admissionType = null, DateTime? fromDate = null, DateTime? toDate = null)
        {
            var settings = await _dal.GetPolicySettingsAsync(tenantId);
            var tz = _timeProvider.ResolveTimeZone(settings.TimeZoneId);
            DateTime? fromUtc = fromDate.HasValue ? TimeZoneInfo.ConvertTimeToUtc(fromDate.Value.Date, tz) : null;
            DateTime? toUtc = toDate.HasValue ? TimeZoneInfo.ConvertTimeToUtc(toDate.Value.Date.AddDays(1).AddTicks(-1), tz) : null;

            var logs = await _dal.GetOverrideLogsAsync(tenantId, academicYearId, admissionType, fromUtc, toUtc);
            return new AdmissionWindowOverridesReportViewModel
            {
                AcademicYearFilter = academicYearId,
                AdmissionTypeFilter = admissionType,
                FromDate = fromDate,
                ToDate = toDate,
                Overrides = logs,
                AcademicYearOptions = MasterSelectListHelper.BuildSelectList(null, _masterService, "AcademicYear", academicYearId?.ToString(), activeOnly: true)
            };
        }

        public async Task<string> ExportOverridesCsvAsync(
            Guid tenantId, Guid? academicYearId = null, string? admissionType = null, DateTime? fromDate = null, DateTime? toDate = null)
        {
            var report = await GetOverridesReportAsync(tenantId, academicYearId, admissionType, fromDate, toDate);
            var sb = new StringBuilder();
            sb.AppendLine("Date/Time (Local),TimeZone,Academic Session,Admission Type,Applicant/Student,Application #,Action Source,Overridden By,Reason");
            foreach (var l in report.Overrides)
            {
                var localDt = _timeProvider.ConvertUtcToTimeZone(l.AWO_OverriddenAtUtc, l.AWO_TimeZoneId);
                sb.AppendLine(string.Join(",",
                    CsvCell(localDt.ToString("yyyy-MM-dd HH:mm:ss")),
                    CsvCell(l.AWO_TimeZoneId),
                    CsvCell(l.AcademicYearName),
                    CsvCell(l.AWO_AdmissionType),
                    CsvCell(l.AWO_ApplicantName ?? "-"),
                    CsvCell(l.ApplicationNumber ?? "-"),
                    CsvCell(l.AWO_ActionSource),
                    CsvCell(l.AWO_OverriddenByName ?? l.AWO_OverriddenBy?.ToString() ?? "-"),
                    CsvCell(l.AWO_OverrideReason)));
            }
            return sb.ToString();
        }

        public async Task<AdmissionDashboardSummaryViewModel> GetDashboardSummaryAsync(Guid tenantId, bool notifyClosingSoon = false)
        {
            var settings = await _dal.GetPolicySettingsAsync(tenantId);
            var localNow = _timeProvider.ConvertUtcToTimeZone(_timeProvider.UtcNow, settings.TimeZoneId);
            var localDate = localNow.Date;
            var windows = await _dal.GetAllAsync(tenantId, null, null);
            var overrides = await _dal.GetOverrideLogsAsync(tenantId, null, null, null, null);

            var items = windows.Select(w => ToListItem(w, localDate)).ToList();
            var openItems = items.Where(x => x.LiveStatus == AdmissionWindowLiveStatus.Open).ToList();
            var closingSoon = openItems.Where(x => (x.DaysRemaining ?? 999) <= 7).ToList();

            if (notifyClosingSoon && closingSoon.Count > 0 && _notificationService != null)
            {
                foreach (var cw in closingSoon)
                {
                    try
                    {
                        await _notificationService.RaiseNotificationAsync(
                            tenantId,
                            "ADMISSION_WINDOW_CLOSING_SOON",
                            $"Admission Window Closing Soon: {cw.Window.AW_WindowName}",
                            $"{AdmissionWindowType.ToDisplayLabel(cw.Window.AW_AdmissionType)} for {cw.Window.AcademicYearName} closes on {cw.Window.AW_EndDate:dd MMM yyyy} ({cw.DaysRemaining} day(s) left).",
                            "/AdmissionWindow",
                            "TENANT_ADMIN");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Skipped closing-soon notification for window {WindowId}", cw.Window.AW_Id);
                    }
                }
            }

            return new AdmissionDashboardSummaryViewModel
            {
                TimeZoneId = settings.TimeZoneId,
                LocalNow = localNow,
                OpenWindowsCount = openItems.Count,
                ClosingWithin7DaysCount = closingSoon.Count,
                OverrideAdmissionsCount = overrides.Count,
                ActiveWindows = openItems,
                ClosingSoonWindows = closingSoon
            };
        }

        private static bool CanUserOverride(AdmissionWindowUserContext? user, AdmissionWindowPolicySettings settings)
        {
            if (user == null || user.IsTeacherOrStudent) return false;
            if (user.IsAdmin) return settings.AdminOverrideEnabled;
            return user.HasOverridePermission;
        }

        private static AdmissionWindowListItemViewModel ToListItem(AdmissionWindow w, DateTime localDate)
        {
            var item = new AdmissionWindowListItemViewModel { Window = w };
            if (w.SessionStartDate.HasValue && w.SessionEndDate.HasValue &&
                (w.AW_StartDate.Date < w.SessionStartDate.Value.Date || w.AW_EndDate.Date > w.SessionEndDate.Value.Date))
            {
                item.OutsideSessionWarning = true;
            }

            if (!w.AW_IsActive)
            {
                item.LiveStatus = AdmissionWindowLiveStatus.Inactive;
                item.StatusBadgeText = "Inactive";
            }
            else if (w.AW_IsPaused)
            {
                item.LiveStatus = AdmissionWindowLiveStatus.Paused;
                item.StatusBadgeText = "Paused";
            }
            else if (localDate < w.AW_StartDate.Date)
            {
                int daysUntil = Math.Max(1, (w.AW_StartDate.Date - localDate).Days);
                item.LiveStatus = AdmissionWindowLiveStatus.Upcoming;
                item.DaysUntilOpen = daysUntil;
                item.StatusBadgeText = $"Upcoming ({daysUntil}d)";
            }
            else if (localDate <= w.AW_EndDate.Date)
            {
                int daysLeft = Math.Max(0, (w.AW_EndDate.Date - localDate).Days);
                item.LiveStatus = AdmissionWindowLiveStatus.Open;
                item.DaysRemaining = daysLeft;
                item.StatusBadgeText = daysLeft == 0 ? "Open (Last Day)" : $"Open ({daysLeft}d left)";
            }
            else
            {
                item.LiveStatus = AdmissionWindowLiveStatus.Closed;
                item.StatusBadgeText = "Closed";
            }
            return item;
        }

        private static string ExtractShortYearLabel(string sessionName)
        {
            if (string.IsNullOrWhiteSpace(sessionName)) return sessionName;
            var tokens = sessionName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var yearToken = tokens.LastOrDefault(t => t.Length == 4 && t.All(char.IsDigit));
            return yearToken ?? sessionName;
        }

        private static string CsvCell(string? raw)
        {
            var v = (raw ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            if (v.StartsWith("=") || v.StartsWith("+") || v.StartsWith("-") || v.StartsWith("@"))
                v = "'" + v;
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }
    }
}
