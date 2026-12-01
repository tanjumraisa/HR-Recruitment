# 05 – Implementation Guide

Model, project setup, CRUD, authentication, business logic, the AI Recruitment Assistant, notifications, testing, and how to run the project.

---

## 1. Architecture

> **Edit:** [`diagrams/architecture.drawio`](diagrams/architecture.drawio) in draw.io.

![Layered architecture](diagrams/architecture.png)

| Layer | Project | Responsibility |
|---|---|---|
| Presentation | `HR.Web.UI` | MVC controllers, Razor views, glass / gradient UI, cookie login, `PermissionFilter`, background e-mail worker |
| API | `HR.API` | REST endpoints (Minimal API), API-key security, JSON errors |
| Business | `HR.Facade` | All business rules (≈ 90 facades) |
| Shared | `HR.Framework` | Roles, statuses, rules (office time, allowance %), `BusinessException` |
| Data | `HR.DataAccess` | `ApplicationDbContext`, repositories, migrations, audit log, demo seed |
| Model | `HR.Entities` | ≈ 100 entity classes = tables |
| Integration | `HR.Integration` | Gemini / Claude AI clients, SMTP e-mail sender, CSV export |
| Tests | `HR.UnitTests` | 25 xUnit tests with in-memory fakes |

**Request flow (example – approve leave):**
`Browser → LeavesController.Decide → PermissionFilter (LeaveRequest.Edit) → LeaveRequestFacade.DecideAsync (rules) → LeaveRequestRepository.UpdateAsync → ApplicationDbContext.SaveChangesAsync (+ audit log) → SQL Server`, then `NotificationFacade → Notification row → e-mail queue → SMTP`.

## 2. Project setup

| Step | Action |
|---|---|
| 1 | Install **Visual Studio 2026** (workload *ASP.NET and web development*), **.NET 10 SDK**, **SQL Server Express or LocalDB** and **SSMS**. |
| 2 | Open `src/HR.slnx`. Set **HR.Web.UI** as the start-up project. |
| 3 | Check the connection string in `src/Presentation/HR.Web.UI/appsettings.json` → `ConnectionStrings:DefaultConnection` (default: LocalDB, database `hrdb`). |
| 4 | Press **F5** (or the green ▶). Migrations run automatically, the first admin (`SeedAdmin` in `appsettings.json`) is created, and in Development an empty database receives demo data (24 employees, attendance, payroll, jobs, candidates). |
| 5 | Optional: **Software Settings → Email settings (SMTP)** – Gmail address + app password. |
| 6 | Optional: **Software Settings → AI settings** – provider *Google Gemini (free)*, API key from aistudio.google.com, model e.g. `gemini-3.8-flash` (use **Show models my key can use**). |

**Demo logins:** admin = `SeedAdmin` values in `appsettings.json`; demo employees = `firstname.lastname@demo.hr` / `Demo@12345`.

**Adding a migration** (after changing an entity), Package Manager Console:
```
Add-Migration <Name> -Project HR.DataAccess -StartupProject HR.Web.UI
```

## 3. Model (entities)
Each table is a C# class with data annotations, for example:
```csharp
public class LeaveRequest : ISoftDelete
{
    [Key] public int LeaveRequestId { get; set; }
    public int EmployeeId { get; set; }
    public int LeaveTypeId { get; set; }
    [Column(TypeName = "date")] public DateTime FromDate { get; set; }
    [Column(TypeName = "date")] public DateTime ToDate { get; set; }
    public int TotalDays { get; set; }
    [Required, StringLength(20)] public string Status { get; set; } = LeaveStatus.Pending;
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public virtual Employee Employee { get; set; } = null!;
}
```
Full list of tables and columns: [04 – Database Design](04-Database-Design.md).

## 4. CRUD
- **Generic repository** `Repository<T>`: `GetAllAsync`, `GetByIdAsync`, `AddAsync`, `UpdateAsync`, `DeleteAsync` (soft delete when the entity implements `ISoftDelete`).
- **Generic facade** `CrudFacade<T>`: trims text, checks data annotations, date ranges and duplicates, turns database errors into friendly messages; module facades override `ValidateAsync`, `AfterAddAsync` etc.
- **Generic controller** `CrudController<T>`: list with search, filters, paging, CSV export, create / edit / delete with one shared view. 70+ screens (e.g. `BranchesController : CrudController<Branch>`) need only one line each.
- Core modules (employees, jobs, applications, leave, payroll) have their own controllers and views.

## 5. Authentication and authorisation
| Mechanism | Where |
|---|---|
| Cookie login (`HR.Auth`, HttpOnly, 2 h sliding) | `Program.cs`, `AccountController` |
| Password hashing | `UserFacade` (`PasswordHasher<User>`) |
| Every page needs login | global `AuthorizeFilter`; public pages use `[AllowAnonymous]` |
| Roles | `RoleNames` (`Admin`, `HRManager`, `Recruiter`, `Employee`, `Candidate`) + `[Authorize(Roles = …)]` |
| Fine-grained permissions | `PermissionFilter` + Permission / PermissionGroup / UserPermission tables (View / Create / Edit / Delete per screen) |
| CSRF | `[ValidateAntiForgeryToken]` on every POST |
| Headers | `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy` |

## 6. Business logic (examples)
| Rule | Code |
|---|---|
| Leave: no past start, end ≥ start, no overlap, yearly balance, no self-approval, notifications | `LeaveRequestFacade` |
| Payroll: allowance 10 %, deduction 5 %, net ≥ 0, one per month | `PayrollFacade`, `PayrollRules` |
| Attendance: late after 09:30 + 10 min | `AttendanceFacade`, `AttendanceRules` |
| Recruitment workflow and auto-hire on accepted offer | `JobApplicationFacade`, `OfferLetterFacade` |
| Interview double-booking check | `InterviewFacade` |
| Audit log, status history, notification e-mail queue | `ApplicationDbContext.Audit.cs` |

## 7. AI Recruitment Assistant ✨

![AI screening activity diagram](diagrams/ai-screening-flow.png)

### 7.1 Features
1. **CV screening** – on each application's *Details* page: **Run AI screening** gives a match score (0–100), recommendation, summary, strengths, missing skills and five tailored interview questions.
2. **Candidate ranking** – *Recruitment → ✨ AI assistant*: screens all new applications of a job and ranks them by score, with KPI cards.
3. **Job description writer** – *Job openings → Add*: **Write with AI** fills *Description* and *Requirements* from the title and short notes.

### 7.2 How it works
| Part | Class |
|---|---|
| Prompt, scoring rules, JSON parsing, saving | `AiRecruitmentFacade` (HR.Facade) |
| Provider switch (Gemini / Claude) | `AiClientRouter` (HR.Integration) |
| Gemini REST call, retry on 503/429, fallback models | `GeminiAiClient` |
| Claude REST call | `ClaudeAiClient` |
| DOCX text extraction | `DocumentText` |
| Stored result | `AiScreening` table |
| Settings page (encrypted key) | `AiSettingsController`, `AiSettingsStore` |

**Scoring rules sent to the AI:** 85–100 meets almost every requirement including years of experience; 65–84 one or two gaps; 45–64 several gaps; 0–44 different field. Without a CV the score is capped at 75. Personal traits (age, gender, religion …) must be ignored. The answer must be one JSON object; the score is clamped to 0–100 by the code.

### 7.3 Screenshots

**AI candidate ranking**

![AI ranking](screenshots/ai-ranking.png)

**AI screening result on an application**

![AI screening result](screenshots/ai-screening-result.png)

> Replace these with screenshots from your own run (Windows: `Win + Shift + S`) and keep the same file names in `docs/screenshots/`.

## 8. Notifications and e-mail
- Notifications are created for application status changes, employee requests (overtime, transfer, work from home …), new leave requests (to HR) and leave decisions (to the employee).
- After a notification is saved, its id is put in an in-memory queue; `NotificationEmailWorker` (background service) loads the user's e-mail and sends an HTML e-mail through `SmtpEmailSender`. Pages never wait for e-mail and failures are only logged.

## 9. Employee profile
`/Employees/Profile/{id}` shows a header card and tabs (Detail, Education, Experience, Documents, Family, Bank & Fund, Career, Leave, Attendance, Payroll). Every related table is loaded through the record facade, with **+ Add** / **Edit** buttons that return to the same tab.

![Employee profile](screenshots/employee-profile.png)

## 10. Testing
- **Automated:** `Tests/HR.UnitTests` – 25 xUnit test cases (leave rules, payroll, AI parsing, DOCX extraction) using in-memory fake repositories and a fake AI. Run: **Test → Test Explorer → Run All**.
- **Manual test plans:** `Tests/HR.Facade.Tests/ManualTestPlan.md`, `Tests/HR.DataAccess.Tests/ManualTestPlan.md`.

## 11. Folder structure
```
HR-Recruitment/
├─ docs/                 01–06 documents, diagrams (.drawio + .png), screenshots, sample CVs
└─ src/
   ├─ API/HR.API
   ├─ Business/HR.Facade
   ├─ Library/HR.DataAccess · HR.Entities · HR.Framework · HR.Integration
   ├─ Presentation/HR.Web.UI   (App_Data: resumes, demo-cvs, encrypted settings)
   └─ Tests/HR.UnitTests · HR.Facade.Tests · HR.DataAccess.Tests
```
