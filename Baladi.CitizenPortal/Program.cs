using Baladi.CitizenPortal.Configuration;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Hubs;
using Baladi.CitizenPortal.Messaging;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Repositories;
using Baladi.CitizenPortal.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews()
    .AddDataAnnotationsLocalization(options =>
    {
        options.DataAnnotationLocalizerProvider = (_, factory) =>
            factory.Create(typeof(Baladi.SharedContracts.Localization.SharedResource));
    });
builder.Services.AddScoped<Baladi.CitizenPortal.Notifications.UpdateNotifier>();
builder.Services.AddDataProtection();
builder.Services.AddSignalR();
builder.Services.AddHttpClient();
builder.Services.AddHttpClient("nominatim", client =>
{
    client.BaseAddress = new Uri("https://nominatim.openstreetmap.org/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("BaladiMunicipalPlatform/1.0 (citizen complaint location)");
    client.Timeout = TimeSpan.FromSeconds(8);
});
builder.Services.AddLocalization();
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
builder.Services.Configure<AiClassificationOptions>(builder.Configuration.GetSection(AiClassificationOptions.SectionName));
builder.Services.AddHttpClient("baladi-ai");
builder.Services.AddScoped<IComplaintClassificationService, ComplaintClassificationService>();
builder.Services.AddScoped<ICitizenAssistant, ConversationalAssistantService>();
builder.Services.AddSingleton<ICitizenRealtimeNotifier, CitizenRealtimeNotifier>();

builder.Services.AddIdentity<CitizenUser, IdentityRole>(options =>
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
    .AddEntityFrameworkStores<CitizenDbContext>()
    .AddErrorDescriber<Baladi.SharedContracts.Localization.LocalizedIdentityErrors>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    // Different ports share a browser cookie jar; keep the two sign-ins independent.
    options.Cookie.Name = "Baladi.CitizenPortal.Identity";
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
builder.Services.AddHostedService<FinanceConsumer>();
builder.Services.AddHostedService<PermitConsumer>();
builder.Services.AddScoped<CitizenPermitService>();
builder.Services.AddScoped<CitizenBillingService>();
builder.Services.AddSingleton<IDemoPaymentGateway, DemoPaymentGateway>();
builder.Services.AddHostedService<CaseStatusChangedConsumer>();
builder.Services.AddHostedService<PublicContentConsumer>();
builder.Services.AddHostedService<CivicOperationConsumer>();

var connectionString = builder.Configuration.GetConnectionString("CitizenConnection")
    ?? throw new InvalidOperationException("Connection string 'CitizenConnection' was not found.");

builder.Services.AddDbContext<CitizenDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddScoped<IReportRepository, ReportRepository>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IReportStatusService, ReportStatusService>();
builder.Services.AddScoped<IHomeLandingService, HomeLandingService>();
builder.Services.AddScoped<ISandboxPaymentService, SandboxPaymentService>();
builder.Services.AddSingleton<Baladi.CitizenPortal.Services.Payments.IMunicipalPaymentProvider, Baladi.CitizenPortal.Services.Payments.SandboxMunicipalPaymentProvider>();
builder.Services.AddSingleton<Baladi.CitizenPortal.Services.Payments.ITaxPaymentProvider>(sp =>
    new Baladi.CitizenPortal.Services.Payments.CatalogSandboxProvider(Baladi.SharedContracts.Messages.PaymentCategories.Tax, "Tax payments (sandbox or unavailable)",
        sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<Baladi.CitizenPortal.Services.Payments.SandboxBillCatalog>>().Value.Bills));
builder.Services.AddSingleton<Baladi.CitizenPortal.Services.Payments.IElectricityPaymentProvider>(sp =>
    new Baladi.CitizenPortal.Services.Payments.CatalogSandboxProvider(Baladi.SharedContracts.Messages.PaymentCategories.Electricity, "Electricity bills (sandbox or unavailable)",
        sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<Baladi.CitizenPortal.Services.Payments.SandboxBillCatalog>>().Value.Bills));
builder.Services.AddSingleton<Baladi.CitizenPortal.Services.Payments.IWaterPaymentProvider>(sp =>
    new Baladi.CitizenPortal.Services.Payments.CatalogSandboxProvider(Baladi.SharedContracts.Messages.PaymentCategories.Water, "Water bills (sandbox or unavailable)",
        sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<Baladi.CitizenPortal.Services.Payments.SandboxBillCatalog>>().Value.Bills));
builder.Services.Configure<Baladi.CitizenPortal.Services.Payments.SandboxBillCatalog>(builder.Configuration.GetSection("SandboxBills"));
builder.Services.AddScoped<PublicContentApplyService>();
builder.Services.AddScoped<CitizenRequestService>();
builder.Services.AddHealthChecks()
    .AddCheck<Baladi.CitizenPortal.Services.SqlServerHealthCheck>("sql");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var citizenDb = scope.ServiceProvider.GetRequiredService<CitizenDbContext>();
    await PublicContentStore.EnsureAsync(citizenDb);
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
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapHub<ReportUpdatesHub>("/hubs/reports");
app.MapHealthChecks("/health").AllowAnonymous();
app.MapHub<Baladi.CitizenPortal.Notifications.UpdatesHub>("/updates");

app.Run();