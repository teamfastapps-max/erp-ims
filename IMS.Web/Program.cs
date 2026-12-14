using Microsoft.AspNetCore.HttpOverrides;
using StackExchange.Redis;
using IMS.Helpers.Options;
using IMS.Web.Extensions;
using IMS.Web.HostedServices;
using IMS.Web.Modules.Admission;
using IMS.Web.Modules.Hostel;

var builder = WebApplication.CreateBuilder(args);

// Initialize hosted school TenantId from appsettings.json (AppSettings:TenantId)
IMS.Helpers.Constants.HardcodedMasterData.ConfigureTenant(builder.Configuration["AppSettings:TenantId"]);

// Redis connection
var redisConnection = builder.Configuration["Redis:Connection"]?? throw new InvalidOperationException("Redis connection string is not configured.");
var redisOptions = ConfigurationOptions.Parse(redisConnection);
redisOptions.AbortOnConnectFail = false;
redisOptions.ConnectTimeout = 3000;
redisOptions.SyncTimeout = 2000;
redisOptions.AsyncTimeout = 2000;
builder.Services.AddSingleton<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(redisOptions));

builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient();

// Options binding
builder.Services.Configure<ApiOptions>(builder.Configuration.GetSection(ApiOptions.SectionName));

// Data access layer
builder.Services.AddIMSDataAccess();

// Business/service layer
builder.Services.AddIMSBusinessServices();

// Isolated Hostel Module
builder.Services.AddHostelModule();

// Clean Architecture Student Admission Module
builder.Services.AddCleanAdmissionModule();

// Keycloak auth
builder.Services.AddKeycloakAuth(builder.Configuration);
builder.Services.AddPermissionAuthorization();

// Startup sync hosted service
builder.Services.AddHostedService<PermissionSyncStartupService>();
builder.Services.AddHostedService<IMS.Services.IdCard.IdCardBackgroundWorker>();

builder.Services.AddControllersWithViews();

var app = builder.Build();

var forwardedHeadersOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost
};
forwardedHeadersOptions.KnownNetworks.Clear();
forwardedHeadersOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeadersOptions);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseGlobalApiAlerts();
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "student_login_alias",
    pattern: "Student/Login",
    defaults: new { area = "StudentPortal", controller = "Auth", action = "Login" });

app.MapControllerRoute(
    name: "student_portal_area",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();