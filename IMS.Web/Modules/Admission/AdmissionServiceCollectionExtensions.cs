using IMS.DAL.Modules.Admission;
using IMS.Services.Modules.Admission.Infrastructure;
using IMS.Services.Modules.Admission.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Web.Modules.Admission
{
    public static class AdmissionServiceCollectionExtensions
    {
        public static IServiceCollection AddCleanAdmissionModule(this IServiceCollection services)
        {
            services.AddScoped<IAdmissionRepository, AdmissionRepository>();
            services.AddScoped<IPrivateAdmissionDocumentStorage, PrivateAdmissionDocumentStorage>();
            services.AddScoped<IAdmissionFeeAdapter, AdmissionFeeAdapter>();
            services.AddScoped<IAdmissionEventDispatcher, AdmissionEventDispatcher>();
            services.AddScoped<IAdmissionQueryService, AdmissionQueryService>();

            services.AddScoped<SaveDraftUseCase>();
            services.AddScoped<SubmitApplicationUseCase>();
            services.AddScoped<UploadApplicationDocumentUseCase>();
            services.AddScoped<MoveToReviewUseCase>();
            services.AddScoped<RequestDocumentsUseCase>();
            services.AddScoped<VerifyDocumentUseCase>();
            services.AddScoped<BulkQueueActionUseCase>();
            services.AddScoped<ApproveApplicationUseCase>();
            services.AddScoped<RejectApplicationUseCase>();
            services.AddScoped<WaitlistApplicationUseCase>();
            services.AddScoped<ReopenApplicationUseCase>();
            services.AddScoped<CancelApplicationUseCase>();
            services.AddScoped<GenerateAdmissionInvoiceUseCase>();
            services.AddScoped<RecordAdmissionPaymentUseCase>();
            services.AddScoped<EnrollStudentUseCase>();

            return services;
        }
    }
}
