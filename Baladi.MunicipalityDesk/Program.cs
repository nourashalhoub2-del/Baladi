using Baladi.MunicipalityDesk.Configuration;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Hubs;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Repositories;
using Baladi.MunicipalityDesk.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddLocalization();
builder.Services.AddControllersWithViews()
    .AddDataAnnotationsLocalization(options =>
    {
        options.DataAnnotationLocalizerProvider = (_, factory) =>
            factory.Create(typeof(Baladi.SharedContracts.Localization.SharedResource));
    });
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    var cultures = new[] { "en", "ar", "fr" };
    options.SetDefaultCulture("en")
        .AddSupportedCultures(cultures)
        .AddSupportedUICultures(cultures);
    options.RequestCultureProviders.Clear();
    options.RequestCultureProviders.Add(new Microsoft.AspNetCore.Localization.QueryStringRequestCultureProvider());
    options.RequestCultureProviders.Add(new Microsoft.AspNetCore.Localization.CookieRequestCultureProvider());
});
builder.Services.AddSignalR();
builder.Services.AddScoped<Baladi.MunicipalityDesk.Notifications.UpdateNotifier>();

builder.Services.Configure<SeedAdminOptions>(builder.Configuration.GetSection(SeedAdminOptions.SectionName));
builder.Services.Configure<AiClassificationOptions>(builder.Configuration.GetSection(AiClassificationOptions.SectionName));
builder.Services.AddHttpClient("baladi-ai");
builder.Services.AddScoped<IStaffAssistant, StaffAssistantService>();

builder.Services.AddIdentity<StaffUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<MunicipalityDbContext>()
    .AddErrorDescriber<Baladi.SharedContracts.Localization.LocalizedIdentityErrors>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    // Different ports share a browser cookie jar; keep the two sign-ins independent.
    options.Cookie.Name = "Baladi.MunicipalityDesk.Identity";
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
});

builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build());

builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton<RabbitMqConnection>();
builder.Services.AddSingleton<RabbitMqTopology>();
builder.Services.AddSingleton<IMessagePublisher, RabbitMqPublisher>();
builder.Services.AddHostedService<OutboxPublisherService>();
builder.Services.AddHostedService<CivicOperationConsumer>();
builder.Services.AddHostedService<PaymentEventConsumer>();
builder.Services.AddHostedService<FinanceConsumer>();
builder.Services.AddHostedService<PermitConsumer>();
builder.Services.AddScoped<MunicipalPermitService>();
builder.Services.AddScoped<MunicipalBillingService>();
builder.Services.AddDataProtection();
builder.Services.AddHostedService<MunicipalityEventsConsumer>();

var connectionString = builder.Configuration.GetConnectionString("MunicipalityConnection")
    ?? throw new InvalidOperationException("Connection string 'MunicipalityConnection' was not found.");

builder.Services.AddDbContext<MunicipalityDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddScoped<ICaseRepository, CaseRepository>();
builder.Services.AddScoped<ICaseService, CaseService>();
builder.Services.AddScoped<ICaseManagementService, CaseManagementService>();
builder.Services.AddScoped<OperationsCatalogService>();
builder.Services.AddScoped<ICaseNoteRepository, CaseNoteRepository>();
builder.Services.AddScoped<ICaseHistoryRepository, CaseHistoryRepository>();
builder.Services.AddScoped<ICaseNoteService, CaseNoteService>();
builder.Services.AddScoped<ICaseHistoryService, CaseHistoryService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<CaseExportService>();
builder.Services.AddSingleton<IStaffRealtimeNotifier, StaffRealtimeNotifier>();
builder.Services.AddScoped<StaffIdentitySeeder>();
builder.Services.AddScoped<MunicipalContentSeeder>();
builder.Services.AddScoped<DeskOperationsService>();
builder.Services.AddHealthChecks()
    .AddCheck<SqlServerHealthCheck>("sql");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<StaffIdentitySeeder>();
    await seeder.SeedAsync();
    var content = scope.ServiceProvider.GetRequiredService<MunicipalContentSeeder>();
    await content.SeedAsync();
    var operations = scope.ServiceProvider.GetRequiredService<DeskOperationsService>();
    await operations.EnsureDefaultsAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRequestLocalization();
app.Use(async (context, next) =>
{
    var feature = context.Features.Get<Microsoft.AspNetCore.Localization.IRequestCultureFeature>();
    var uiCulture = feature?.RequestCulture.UICulture.TwoLetterISOLanguageName;
    if (uiCulture is "ar" or "fr")
    {
        var culture = new Microsoft.AspNetCore.Localization.RequestCulture("en", uiCulture);
        context.Features.Set<Microsoft.AspNetCore.Localization.IRequestCultureFeature>(
            new Microsoft.AspNetCore.Localization.RequestCultureFeature(culture, feature!.Provider));
        System.Globalization.CultureInfo.CurrentCulture = culture.Culture;
        System.Globalization.CultureInfo.CurrentUICulture = culture.UICulture;
    }

    await next();
});

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

app.MapHub<StaffCasesHub>("/hubs/staff-cases");
app.MapHealthChecks("/health").AllowAnonymous();

app.MapHub<Baladi.MunicipalityDesk.Notifications.UpdatesHub>("/updates");

app.Run();