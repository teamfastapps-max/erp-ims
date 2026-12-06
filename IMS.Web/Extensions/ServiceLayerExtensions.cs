using IMS.Services;
using IMS.Services.Interfaces;

namespace IMS.Web.Extensions
{
    public static class ServiceLayerCollectionExtensions
    {
        public static IServiceCollection AddIMSBusinessServices(this IServiceCollection services)
        {
            services.AddScoped<IRedisService, RedisService>();
            services.AddScoped<IUserApiService, UserApiService>();
            services.AddScoped<IUserSessionService, UserSessionService>();
            services.AddScoped<IRoleApiService, RoleApiService>();
            services.AddScoped<IPermissionSyncService, PermissionSyncService>();

            services.AddScoped<IMasterService, MasterService>();
            services.AddScoped<IDropdownService, DropdownService>();
            services.AddScoped<IStudentService, StudentService>();
            services.AddScoped<IGuardianService, GuardianService>();
            services.AddScoped<IBatchService, BatchService>();
            services.AddScoped<ICourseSubjectService, CourseSubjectService>();
            services.AddScoped<IEnrollmentService, EnrollmentService>();
            services.AddScoped<ITimetableService, TimetableService>();
            services.AddScoped<IAcademicDeliveryService, AcademicDeliveryService>();
            services.AddScoped<IAdmissionApplicationService, AdmissionApplicationService>();
            services.AddScoped<ITeacherService, TeacherService>();
            services.AddScoped<IExpenseService, ExpenseService>();
            services.AddScoped<IStaffService, StaffService>();
            services.AddScoped<IAttendanceService, AttendanceService>();
            services.AddScoped<IExamService, ExamService>();
            services.AddScoped<IFeeService, FeeService>();
            services.AddScoped<ITeacherAttendanceService, TeacherAttendanceService>();
            services.AddScoped<ITeacherLeaveService, TeacherLeaveService>();
            services.AddScoped<ITeacherDirectoryLookup, TeacherApiDirectoryLookup>();
            services.AddScoped<IStudentLeaveService, StudentLeaveService>();
            services.AddScoped<ITransferCertificateService, TransferCertificateService>();
            services.AddScoped<IStudentPortalService, StudentPortalService>();
            services.AddScoped<IAnnouncementService, AnnouncementService>();
            services.AddScoped<ISubjectSyllabusService, SubjectSyllabusService>();
            services.AddScoped<IHomeTaskService, HomeTaskService>();
            services.AddScoped<IMockTestService, MockTestService>();
            services.AddScoped<IEmailService, EmailService>();
            services.AddScoped<INotificationService, NotificationService>();
            services.AddScoped<IDataBackupService, IMS.Services.Backup.DataBackupService>();
            services.AddScoped<ISidebarMenuService, SidebarMenuService>();
            services.AddMemoryCache();

            return services;
        }
    }
}
