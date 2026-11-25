using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Messaging;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Repositories;
using Baladi.CitizenPortal.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddSignalR();
builder.Services.AddScoped<Baladi.CitizenPortal.Notifications.UpdateNotifier>();
builder.Services.AddDataProtection();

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
builder.Services.AddHostedService<AppointmentConsumer>();
builder.Services.AddHostedService<PermitConsumer>();
builder.Services.AddScoped<CitizenPermitService>();
builder.Services.AddScoped<CitizenAppointmentService>();
builder.Services.AddScoped<CitizenBillingService>();
builder.Services.AddSingleton<IDemoPaymentGateway, DemoPaymentGateway>();
builder.Services.AddHostedService<CaseStatusChangedConsumer>();

var connectionString = builder.Configuration.GetConnectionString("CitizenConnection")
    ?? throw new InvalidOperationException("Connection string 'CitizenConnection' was not found.");

builder.Services.AddDbContext<CitizenDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddScoped<IReportRepository, ReportRepository>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IReportStatusService, ReportStatusService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapHub<Baladi.CitizenPortal.Notifications.UpdatesHub>("/updates");

app.Run();