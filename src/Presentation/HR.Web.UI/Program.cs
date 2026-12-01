using HR.DataAccess;
using HR.Facade;
using HR.Facade.Interface;
using HR.Framework;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;

// =====================================================================
// HR.Web.UI – application entry point
// Request flow:  Browser -> Controller (HR.Web.UI) -> Facade (HR.Facade, business rules)
//                -> Repository (HR.DataAccess, EF Core) -> SQL Server
// Sections below: 1. Services  2. Database start-up  3. HTTP pipeline  4. Routes
// =====================================================================

var builder = WebApplication.CreateBuilder(args);

// ---------- 1. Services ----------

// MVC. Non-nullable navigation properties must not be implicitly [Required] when entities are posted from forms.
builder.Services.AddControllersWithViews(options =>
{
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    // Every page needs a logged-in user unless it is marked [AllowAnonymous].
    options.Filters.Add(new AuthorizeFilter());
    // User permission check (Permission / PermissionGroup / UserPermission tables).
    options.Filters.Add<HR.Web.UI.Filters.PermissionFilter>();
});

// The logged-in user is passed to the data layer (audit log, status history).
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<HR.DataAccess.Interface.ICurrentUserService, HR.Web.UI.Helpers.HttpCurrentUserService>();

// Dependency injection: DbContext + every Repository and Facade
builder.Services.AddHrFacade(builder.Configuration);
HR.Integration.DependencyInjection.AddHrIntegration(builder.Services);

// SMTP e-mail: every new notification is also e-mailed to the user (switch on with "Smtp:Enabled" in appsettings.json).
var smtp = builder.Configuration.GetSection("Smtp").Get<HR.Integration.Email.SmtpSettings>() ?? new HR.Integration.Email.SmtpSettings();
HR.Integration.DependencyInjection.AddHrEmail(builder.Services, smtp);
builder.Services.AddSingleton<HR.Web.UI.Services.NotificationEmailQueue>();
builder.Services.AddSingleton<HR.DataAccess.Interface.INotificationEmailQueue>(sp => sp.GetRequiredService<HR.Web.UI.Services.NotificationEmailQueue>());
builder.Services.AddHostedService<HR.Web.UI.Services.NotificationEmailWorker>();
// Settings saved from the admin "Email settings" page (App_Data/smtp-settings.json, password encrypted).
builder.Services.AddSingleton<HR.Web.UI.Services.SmtpSettingsStore>();

// AI Recruitment Assistant (Claude API): CV screening, interview questions, job description writer.
var ai = builder.Configuration.GetSection("Ai").Get<HR.Integration.Ai.AiSettings>() ?? new HR.Integration.Ai.AiSettings();
HR.Integration.DependencyInjection.AddHrAi(builder.Services, ai);
builder.Services.AddSingleton<HR.Web.UI.Services.AiSettingsStore>();

// Authentication (cookie) + Authorization (roles)
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/" + UrlRewrite.Account.Login;
        options.AccessDeniedPath = "/" + UrlRewrite.Account.AccessDenied;
        options.Cookie.Name = "HR.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();

// Health check endpoint (/health) – used to verify that the app and the database are reachable.
builder.Services.AddHealthChecks();

var app = builder.Build();

// Use the e-mail settings saved from the Email settings page (they override appsettings.json).
app.Services.GetRequiredService<HR.Web.UI.Services.SmtpSettingsStore>().LoadInto(smtp);
app.Services.GetRequiredService<HR.Web.UI.Services.AiSettingsStore>().LoadInto(ai);

// ---------- 2. Database start-up ----------
// Apply migrations and make sure the first admin exists.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    // Applies the migrations (creates the database and tables when they do not exist yet).
    await db.Database.MigrateAsync();

    var seed = builder.Configuration.GetSection("SeedAdmin");
    var users = scope.ServiceProvider.GetRequiredService<IUserFacade>();
    var adminName = (seed["FullName"] ?? "HR Raisa").Trim();
    var adminEmail = (seed["Email"] ?? "admin@hr.local").Trim().ToLowerInvariant();
    var adminPassword = seed["Password"] ?? "Admin@12345";

    // One-time move of the old default admin (admin@hr.local) to the login set in SeedAdmin (new e-mail + new password).
    const string oldAdminEmail = "admin@hr.local";
    if (adminEmail != oldAdminEmail && !await db.Users.AnyAsync(u => u.Email == adminEmail))
    {
        var oldAdmin = await db.Users.FirstOrDefaultAsync(u => u.Email == oldAdminEmail);
        if (oldAdmin != null)
        {
            oldAdmin.Email = adminEmail;
            oldAdmin.PasswordHash = new Microsoft.AspNetCore.Identity.PasswordHasher<HR.Entities.User>().HashPassword(oldAdmin, adminPassword);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
    }

    await users.EnsureAdminAsync(adminName, adminEmail, adminPassword);

    // Rename the existing admin directly in the database when SeedAdmin:FullName changes.
    await db.Users.Where(u => u.Email == adminEmail && u.FullName != adminName)
        .ExecuteUpdateAsync(s => s.SetProperty(u => u.FullName, adminName));

    // Every menu screen gets View / Create / Edit / Delete permissions (new screens are added automatically).
    await scope.ServiceProvider.GetRequiredService<IPermissionFacade>().SyncAsync(HR.Web.UI.Helpers.PermissionCatalog.Build());

    // While developing: an empty database gets the demo data automatically (24 employees, attendance, payroll...).
    if (app.Environment.IsDevelopment() && !await db.Employees.AnyAsync())
    {
        try { app.Logger.LogInformation(await scope.ServiceProvider.GetRequiredService<IDemoDataFacade>().LoadAsync()); }
        catch (Exception ex) { app.Logger.LogError(ex, "Demo data could not be loaded."); }
    }
}

// ---------- 3. HTTP pipeline ----------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// 404 / 403 etc. show the friendly error page instead of a blank browser page.
app.UseStatusCodePagesWithReExecute("/Home/Error");

// Basic security headers for every response.
app.Use(async (context, next) =>
{
    var h = context.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "SAMEORIGIN";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// ---------- 4. Routes ----------
app.MapHealthChecks("/health").AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Careers}/{action=Index}/{id?}");

app.Run();