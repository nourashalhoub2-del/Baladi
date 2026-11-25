using Baladi.MunicipalityDesk.Configuration;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Repositories;
using Baladi.MunicipalityDesk.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddSignalR();
builder.Services.AddScoped<Baladi.MunicipalityDesk.Notifications.UpdateNotifier>();

builder.Services.Configure<SeedAdminOptions>(builder.Configuration.GetSection(SeedAdminOptions.SectionName));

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
builder.Services.AddHostedService<FinanceConsumer>();
builder.Services.AddHostedService<AppointmentConsumer>();
builder.Services.AddHostedService<PermitConsumer>();
builder.Services.AddScoped<MunicipalPermitService>();
builder.Services.AddScoped<MunicipalAppointmentService>();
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
builder.Services.AddScoped<StaffIdentitySeeder>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<StaffIdentitySeeder>();
    await seeder.SeedAsync();
}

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

app.MapHub<Baladi.MunicipalityDesk.Notifications.UpdatesHub>("/updates");

app.Run();