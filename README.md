# HR & Recruitment Management System (HRMS) with AI Recruitment Assistant

![.NET](https://img.shields.io/badge/.NET-10-512BD4) ![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET%20Core-MVC-6d28d9) ![EF Core](https://img.shields.io/badge/EF%20Core-SQL%20Server-CC2927) ![AI](https://img.shields.io/badge/AI-Google%20Gemini-4285F4) ![Tests](https://img.shields.io/badge/tests-xUnit-10b981)

A web-based HR system that connects the **whole employee life-cycle in one place**:
job opening → candidate applies → **AI CV screening** → interview → offer → hired → employee → attendance → leave → **attendance-linked payroll** → payslip.

> Practicum project by **Tanjum Raisa** · ASP.NET Core MVC (.NET 10) · Entity Framework Core · SQL Server

---

## ✨ Highlights

| Area | What it does |
|---|---|
| **Interactive dashboard** | 4 core KPIs (active employees, today's attendance %, pending leave, payroll estimate), department & date filters with a "Filtered" badge, headcount and attendance/leave trend charts |
| **One-click approvals** | Approve / reject leave from the dashboard with AJAX – counters, activity feed and e-mail update without page reload |
| **Smart insights & alerts** | Rule-based patterns: highest payroll share, consecutive absences, 3-late rule, contracts expiring (pop-up list), frequent absence (> 3 in 30 days) |
| **Leave engine** | Yearly balance per leave type, overlap check, no past dates, no self-approval, notifications to HR and employee |
| **Payroll rule engine** | Net = basic + 10 % allowance − 5 % statutory − unpaid absent days − ½ day per 3 late check-ins (daily rate = basic ÷ 26) |
| **Exports** | Printable payslip (Print / Save as PDF), payroll CSV, attendance CSV |
| **AI recruitment assistant** | Gemini scores each CV against the job (0–100 with strengths, gaps, recommendation), ranks candidates and writes job descriptions; retry + model fallback |
| **Recruitment pipeline** | Applied → Shortlisted → Interview → Offered → Hired, clickable funnel, convert candidate to employee |
| **Security** | Cookie authentication, hashed passwords, role-based access (Admin, HR Manager, Recruiter, Employee, Candidate), screen permissions, anti-forgery tokens, encrypted settings |
| **Audit trail** | Every insert / update / delete is logged automatically (who, what, old → new, when) |
| **Role switcher** | Preview the dashboard as an Employee (self-service) during demos |

## 🏗️ Architecture

```
Browser ─► HR.Web.UI (MVC) / HR.API (REST)
              │  controllers: receive request, no business logic
              ▼
           HR.Facade        business rules (leave, payroll, AI scoring) → BusinessException
              ▼
           HR.DataAccess    repositories + EF Core DbContext (audit log, soft delete)
              ▼
           SQL Server

HR.Entities (tables) · HR.Framework (roles, statuses, rules) · HR.Integration (SMTP e-mail, Gemini/Claude AI)
Tests: HR.UnitTests (xUnit, fake repositories)
```

![Architecture](docs/diagrams/architecture.png)

## 🧩 Modules

Job openings, careers portal, candidates, applications, interviews, offer letters (auto-hire), AI CV screening & ranking, AI job description writer, employees with tabbed profile, contracts, departments, designations, attendance (check-in / check-out, late detection), leave, payroll & payslips, performance reviews, training, reports & registers, notifications (bell + e-mail), users, roles & permissions, audit log.

## 🚀 Quick start

**Requirements:** Visual Studio 2022/2026 with .NET 10 SDK, SQL Server LocalDB (installed with Visual Studio).

1. Clone the repository and open `src/HR.slnx`.
2. Set **HR.Web.UI** as the start-up project and press **F5**.
   Migrations run automatically and demo data (24 employees, attendance, leave, payroll, jobs) is loaded in Development.
3. Log in with the admin account configured in `SeedAdmin` (`src/Presentation/HR.Web.UI/appsettings.json`).
   **Change the placeholder password before first run.** Demo employees: `firstname.lastname@demo.hr`.
4. Optional: **Software Settings → AI settings** (free Gemini API key from Google AI Studio) and **Email settings (SMTP)**.
   Keys are stored encrypted in `App_Data` and are never committed.
5. Tests: **Test → Test Explorer → Run All**.

Health check: `/health`

## 📚 Documentation

1. [Requirement analysis](docs/01-Requirement-Analysis.md)
2. [ER diagram](docs/02-ER-Diagram.md)
3. [Use case analysis](docs/03-Use-Case.md)
4. [Database design and data dictionary](docs/04-Database-Design.md)
5. [Implementation guide](docs/05-Implementation-Guide.md)
6. [Backend architecture](docs/06-Backend-Architecture.md)

### Diagrams (draw.io)

| Diagram | Editable | Image |
|---|---|---|
| ER diagram | [er-diagram.drawio](docs/diagrams/er-diagram.drawio) | [png](docs/diagrams/er-diagram.png) |
| Use case diagram | [use-case-diagram.drawio](docs/diagrams/use-case-diagram.drawio) | [png](docs/diagrams/use-case-diagram.png) |
| Layered architecture | [architecture.drawio](docs/diagrams/architecture.drawio) | [png](docs/diagrams/architecture.png) |
| AI screening flow | [ai-screening-flow.drawio](docs/diagrams/ai-screening-flow.drawio) | [png](docs/diagrams/ai-screening-flow.png) |

## 🛠️ Tech stack

ASP.NET Core MVC · Minimal API · Entity Framework Core · SQL Server · Razor + Bootstrap (glass UI, SVG charts) · Google Gemini API · SMTP e-mail · BackgroundService · xUnit

## 👩‍💻 Author

**Tanjum Raisa** – [github.com/tanjumraisa](https://github.com/tanjumraisa)
