# 06 – Backend Architecture (how everything works)

This document explains the whole backend of the **HR & Recruitment Management System (HRMS)**: the layers, how a request moves through them, the business rules, security and the database. It is written for the practicum report and for anyone who needs to maintain the code.

---

## 1. Technology stack

| Part | Technology |
|---|---|
| Language / runtime | C# on .NET 10 |
| Web UI | ASP.NET Core MVC (Razor views), Bootstrap 5, custom glass/gradient theme (`wwwroot/css/site.css`) |
| REST API | ASP.NET Core Minimal API (`HR.API`), OpenAPI document at `/openapi/v1.json` |
| Data access | Entity Framework Core (Code-First, migrations) |
| Database | Microsoft SQL Server |
| Authentication | Cookie authentication (web), API key header (API) |
| Authorization | Roles + fine-grained permissions (View / Create / Edit / Delete per screen) |

---

## 2. Solution structure (layered architecture)

```
src/
├─ Presentation/HR.Web.UI     → MVC controllers, Razor views, filters, view models   (UI layer)
├─ API/HR.API                 → JSON REST endpoints over the same facades             (API layer)
├─ Business/HR.Facade         → Business rules / services ("Facades")                 (Business layer)
├─ Library/HR.DataAccess      → DbContext, repositories, migrations, seed data        (Data layer)
├─ Library/HR.Entities        → Entity classes = database tables                      (Model)
├─ Library/HR.Framework       → Shared constants: roles, statuses, rules, exceptions  (Cross-cutting)
├─ Library/HR.Integration     → Reporting helpers (CSV export)                        (Integration)
└─ Tests/                     → Facade and DataAccess test programs + manual test plans
```

**Dependency direction (one way only):**

```
HR.Web.UI ─┐
           ├─► HR.Facade ─► HR.DataAccess ─► HR.Entities
HR.API ────┘        │              │
                    └──────────────┴─► HR.Framework
```

The UI never talks to the database directly. It only calls facade interfaces. That makes the business rules identical for the web site and the API.

---

## 3. Request flow (example: HR creates a leave request)

```
Browser POST /Leaves/Create
  │
  ▼
[Cookie authentication]      → who is the user? (claims: Id, Name, Role)
[AuthorizeFilter]            → must be logged in (unless [AllowAnonymous])
[PermissionFilter]           → does the user have "LeaveRequest.Create"?
  │
  ▼
LeavesController.Create(model)      (HR.Web.UI)
  │  calls
  ▼
ILeaveRequestFacade.AddAsync(model) (HR.Facade)
  │  1. Normalize (trim text)
  │  2. Validate data annotations ([Required], [Range], [Choices] …)
  │  3. Check date ranges (FromDate ≤ ToDate …)
  │  4. Module rules (leave balance, overlap, policy …)
  ▼
ILeaveRequestRepository.AddAsync    (HR.DataAccess)
  │
  ▼
ApplicationDbContext.SaveChangesAsync
  │  + writes AuditLog row automatically
  │  + writes status history / notifications where needed
  ▼
SQL Server
```

If a rule fails, the facade throws a **`BusinessException`** with a friendly message. The controller catches it, puts the message in `TempData["Error"]`, and the page shows it as an alert. Users never see a raw database error.

---

## 4. Layers in detail

### 4.1 HR.Entities – the model
* One class per table (≈ 100 entities): `Employee`, `Department`, `JobOpening`, `Candidate`, `JobApplication`, `Interview`, `OfferLetter`, `LeaveRequest`, `Attendance`, `Payroll`, `PerformanceReview`, `Fund`, `Grievance` …
* Primary key name is always `<EntityName>Id` (e.g. `EmployeeId`).
* Data annotations describe validation (`[Required]`, `[StringLength]`, `[Range]`) and allowed values (`[Choices]`).
* Entities that implement **`ISoftDelete`** are never physically removed (see 4.2).

### 4.2 HR.DataAccess – the data layer
| Item | Purpose |
|---|---|
| `ApplicationDbContext` (+ partial files `.Hrms`, `.Audit`, `.Permissions`) | EF Core context, table configuration, relationships, seed roles |
| `Interface/*` + `Implementation/*` | One repository per entity, grouped by module (Recruitment, Employee, Leave, Payroll, Fund, Hrd, Outsourced, Performance, Organization, Administration, Reporting) |
| `Implementation/Common/Repository<T>` | Generic repository: `GetAllAsync`, `GetByIdAsync`, `AddAsync`, `UpdateAsync`, `DeleteAsync` |
| `Migrations/` | Database version history (`InitialCreate`, `AddSoftDelete`, `AddHrmsModules`, `AddHrmsPhase2`, `AddUserPermissions`) |
| `Data/Seed/HrmsSeed` | Demo data (24 employees, attendance, leave, payroll, jobs) |

**Important behaviour of the generic repository**
* Reads use `AsNoTracking` and returned entities are detached, so a changed copy can be saved safely.
* **Soft delete:** for `ISoftDelete` entities, `DeleteAsync` sets the delete flag and date instead of removing the row. It refuses to delete when other active records still use the row: *"This record is used by other active records and cannot be deleted."*
* Hard delete is used only for entities without `ISoftDelete`.

**Automatic records on every save (`ApplicationDbContext.Audit.cs`)**
1. An `AuditLog` row for each insert / update / delete, including which columns changed and who made the change (`ICurrentUserService`).
2. An `ApplicationStatusHistory` row when a job application changes status.
3. A `Notification` to the candidate when their application status changes.

### 4.3 HR.Facade – the business layer
* Every module has an interface (`Interface/<Module>/I…Facade`) and an implementation (`Implementation/<Module>/…Facade`).
* **`CrudFacade<TEntity>`** is the shared base class. It gives every module:
  * text normalization (trim, empty → null for optional fields)
  * data-annotation validation
  * date-range checks (`FromDate/ToDate`, `StartDate/EndDate`, `IssueDate/ExpiryDate` …)
  * duplicate checks (`UniqueProperty` for master tables, `UniqueKeys` for link tables)
  * friendly database error messages
  * hooks for module-specific rules: `ValidateAsync`, `AfterAddAsync`, `AfterUpdateAsync`, `BeforeDeleteAsync`
* Key business rules (examples):
  * **Recruitment:** accepting an offer letter automatically hires the candidate, creating the employee record ("auto-hire").
  * **Attendance:** office start is 09:30 with a 10-minute grace period; later check-ins are marked *Late* (`AttendanceRules`).
  * **Payroll:** allowance = 10 % of basic, deduction = 5 % of basic (`PayrollRules`); net = basic + allowance + components − deductions − loan repayments.
  * **Leave:** balance, policy and overlap checks before approval.
* `DependencyInjection.cs` / `DependencyInjection.Hrms.cs` register the DbContext and every repository + facade (`services.AddHrFacade(configuration)`).

### 4.4 HR.Framework – shared rules
| File | Content |
|---|---|
| `Permission.cs` | `RoleNames` (Admin, HRManager, Recruiter, Employee, Candidate) and role groups (`HrAdmin`, `Staff` …) |
| `Statuses.cs` | Status constants (Pending, Approved, Rejected …) |
| `Rules.cs` | Payroll and attendance constants |
| `BusinessException.cs` | Exception type for rule violations (shown to the user) |
| `ChoicesAttribute.cs` | Allowed-value validation for string fields |
| `UrlRewrite.cs` | Central list of friendly URLs (`/login`, `/register` …) |

### 4.5 HR.Web.UI – the presentation layer
| Folder | Purpose |
|---|---|
| `Controllers/` | Hand-written controllers for core modules (Employees, Jobs, Applications, Leaves, Payroll, Dashboard, Reports, Registers …) |
| `Controllers/Hrms/` | 70+ small controllers that inherit `CrudController<T>`, giving list / filter / create / edit / delete / CSV export for every HRMS table |
| `Views/Shared/Crud/` | One generic list view and one generic form view used by all `CrudController`s |
| `Views/Shared/_PrivateLayout` | Glass sidebar + top bar layout for staff (menu built from `ModuleRegistry`) |
| `Views/Shared/_PublicLayout` | Careers portal / login layout |
| `Filters/PermissionFilter` | Permission check on every request |
| `Helpers/ModuleRegistry` | List of all screens and their menu groups and roles |
| `Helpers/PermissionCatalog` | Creates View/Create/Edit/Delete permissions for every screen at start-up |
| `Helpers/EntityMeta` | Reads entity properties to build generic lists and forms |

### 4.6 HR.API – REST API
* Uses the **same facades** as the web site, so the rules are identical.
* Every `/api` call needs the header `X-Api-Key: <Api:Key in appsettings.json>` (`ApiKeyMiddleware`).
* `ApiExceptionMiddleware` turns `BusinessException` into `400 Bad Request` with the message as JSON.
* Endpoints:
  * `GET /api` – catalog of all endpoints
  * `GET /api/dashboard`, `/api/reports`, `/api/reports/{key}`, `/api/employees/search`, `/api/records/{entity}/{id}`, `/api/lookups/{entity}`
  * CRUD for every HRMS module: `GET/POST /api/{module}`, `GET/PUT/DELETE /api/{module}/{id}`
* An API test page is served from `wwwroot/index.html`.

---

## 5. Security

| Concern | How it is handled |
|---|---|
| Login | Cookie `HR.Auth`, HttpOnly, SameSite=Lax, 2-hour sliding expiry |
| Passwords | Stored as hashes (never plain text) |
| Every page protected | Global `AuthorizeFilter`; public pages are marked `[AllowAnonymous]` |
| Role access | `ModuleRegistry` roles + `[Authorize(Roles = …)]` |
| Fine-grained access | `PermissionFilter` + `Permission / PermissionGroup / UserPermission` tables; Admin always allowed; cached for 10 minutes and cleared when permissions change |
| CSRF | ASP.NET Core anti-forgery tokens on all POST forms |
| Response headers | `X-Content-Type-Options: nosniff`, `X-Frame-Options: SAMEORIGIN`, `Referrer-Policy` (added in `Program.cs`) |
| Errors | Production: friendly `/Home/Error` page; status codes (404, 403) re-executed to the same page |
| Traceability | `AuditLog` table records who changed what and when |
| API | API key header, exceptions mapped to JSON |

---

## 6. Notifications and e-mail (SMTP)

1. Something important happens: an application status changes, or a request (overtime, transfer, work from home …) is approved or rejected.
2. A `Notification` row is saved for the user. The bell icon shows the unread count.
3. `ApplicationDbContext.SaveChangesAsync` hands the id of every new notification to `INotificationEmailQueue`.
4. `NotificationEmailWorker`, a background service in HR.Web.UI, reads the queue, loads the user's e-mail address and sends an HTML e-mail through `SmtpEmailSender` (HR.Integration, built-in `System.Net.Mail`). The e-mail has a button linking back to the record.
5. The web request does not wait for the e-mail. If sending fails, the error is only logged.

Settings are in the `Smtp` section of `appsettings.json` (`Enabled`, `Host`, `Port`, `EnableSsl`, `UserName`, `Password`, `FromEmail`, `FromName`, `AppBaseUrl`). E-mail is skipped for inactive users and for `.local` demo addresses. Admins can check the settings with **Send test e-mail** on the Notifications page.

---

## 7. Application start-up (`Program.cs`)

1. **Services:** MVC with global filters, current-user service, memory cache, all facades and repositories, SMTP e-mail with its queue and background worker, cookie authentication, authorization, health checks.
2. **Database start-up:** apply migrations, then create the first admin from `SeedAdmin` in `appsettings.json`, then sync permissions for every screen, then load demo data (Development only, empty database).
3. **HTTP pipeline:** exception handler / HSTS (production), status-code pages, security headers, HTTPS redirection, static files, routing, authentication, authorization.
4. **Routes:** `/health` (health check, anonymous) and the default MVC route `{controller=Careers}/{action=Index}/{id?}`.

---

## 8. Modules overview

| Group | Main tables / screens |
|---|---|
| Recruitment | Manpower requisitions, job openings, job advertisements, candidates (education, experience, skills, documents), applications, status history, interviews, panels, feedback, offer letters, recruitment sources |
| Employee information | Employees, addresses, emergency contacts, education, experience, documents, skills, dependents, bank accounts, contracts, promotions, transfers, teams, TA/DA expenses |
| Attendance & leave | Attendance, corrections, shifts and rosters, shift swaps, overtime, holidays, leave types, policies, balances, requests, withdrawals, compensatory leave, work-from-home |
| Payroll | Salary components, employee salary components, payroll, payroll items, bonuses, festival bonus, tax slabs, loans and repayments |
| Fund | Funds, memberships, contributions, withdrawals |
| HRD activities | Performance reviews, review cycles, goals, training programs and enrolments, surveys, grievances, disciplinary actions, HSE incidents, labour cases, HR budget, HR audit, canteen |
| Outsourced | Agencies, outsourced employees, attendance, salary |
| Settings | Branches, departments, designations, grades, employment types, job categories, skills, financial years, users, roles, permissions, audit log |

---

## 9. How to run

1. Install the .NET 10 SDK and SQL Server (LocalDB is enough).
2. Set `ConnectionStrings:DefaultConnection` in `src/Presentation/HR.Web.UI/appsettings.json`.
3. Open `src/HR.slnx` in Visual Studio and set **HR.Web.UI** as the start-up project.
4. Press **F5**. Migrations run automatically and the admin user is created.
5. Log in with `admin@hr.local` / `Admin@12345`. In Development, demo data loads automatically (or use **Load demo data** on the dashboard).
6. Optional: run **HR.API** and open its home page to try the REST API (send the `X-Api-Key` header).
7. Check `https://localhost:<port>/health`. It should return `Healthy`.
