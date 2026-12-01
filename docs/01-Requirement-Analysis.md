# 01 – Requirement Analysis

**Project:** HR & Recruitment Management System (HRMS) with AI Recruitment Assistant
**Technology:** ASP.NET Core MVC (.NET 10), C#, Entity Framework Core, SQL Server, Google Gemini API
**Document:** Requirement analysis (functional and non-functional requirements)

---

## 1. Introduction

### 1.1 Background
Small and medium companies in Bangladesh still manage much of their HR work with spreadsheets, paper files and e-mail: job posts, CV collection, interview schedules, attendance registers, leave applications and salary sheets. This makes the work slow, error-prone and hard to audit. Recruiters in particular spend many hours reading CVs that do not match the job.

### 1.2 Problem statement
- CVs arrive in different formats and are screened manually, one by one.
- Applicants do not know the status of their application.
- Leave, attendance and payroll data live in separate files, so reports are slow and often wrong.
- There is no record of who changed what, and access to sensitive data (salary, documents) is not controlled.

### 1.3 Proposed solution
A web-based **HRMS** that covers the full employee life cycle, from job posting to payroll, in one database, with role-based access. An **AI Recruitment Assistant** (Google Gemini) reads each CV, compares it with the job requirements, gives a match score from 0 to 100 and suggests interview questions, so HR can focus on the best candidates first.

### 1.4 Objectives
1. Digitise recruitment: job openings, careers portal, online applications, interviews and offer letters.
2. Use AI to screen and rank candidates and to write job descriptions.
3. Keep complete employee records in one tabbed profile.
4. Automate attendance, leave approval and monthly payroll.
5. Notify users in the app and by e-mail when something important happens.
6. Protect data with roles, fine-grained permissions and an audit log.

### 1.5 Scope
**In scope:** recruitment with AI screening, employee information, attendance and leave, payroll, performance reviews and training, reports and registers, notifications, administration.
**Out of scope:** outsourced staff, provident fund, canteen, surveys, HSE and labour cases (switched off in this version), biometric devices, bank salary transfer, mobile app, accounting.

---

## 2. Stakeholders and users

| Role | Description | Main goals |
|---|---|---|
| **Admin** | System administrator (e.g. HR Raisa) | Full control: users, permissions, settings (e-mail, AI), audit log |
| **HR Manager** | Head of HR | Employees, leave approval, payroll, offers, reports |
| **Recruiter** | Hiring staff | Job openings, candidates, AI screening, interviews |
| **Employee** | Any staff member | Attendance, leave requests, payslips, notifications |
| **Candidate** | External job seeker | Register, upload CV, apply, track application status |
| **External systems** | Google Gemini / Claude API, SMTP e-mail server | AI analysis, e-mail delivery |

Role hierarchy: **Admin ⊃ HR Manager ⊃ Recruiter**. Employee and Candidate have their own self-service areas.

---

## 3. Functional requirements

Priority: **M** = must have, **S** = should have, **C** = could have. Status: ✅ implemented.

### 3.1 Authentication and administration
| ID | Requirement | Priority | Status |
|---|---|---|---|
| FR-01 | Users log in with e-mail and password (cookie authentication, 2-hour sliding session). | M | ✅ |
| FR-02 | Candidates can register an account themselves. | M | ✅ |
| FR-03 | Passwords are stored as salted hashes (ASP.NET Identity `PasswordHasher`). | M | ✅ |
| FR-04 | Five roles: Admin, HR Manager, Recruiter, Employee, Candidate. | M | ✅ |
| FR-05 | Admin can grant View / Create / Edit / Delete permission per screen to users or groups. | S | ✅ |
| FR-06 | Every insert, update and delete is written to an audit log with user, time and changed columns. | M | ✅ |
| FR-07 | Admin can configure SMTP e-mail and AI settings from the browser; secrets are stored encrypted. | S | ✅ |

### 3.2 Recruitment
| ID | Requirement | Priority | Status |
|---|---|---|---|
| FR-10 | HR creates job openings with department, designation, vacancies, salary range, deadline and status. | M | ✅ |
| FR-11 | Open jobs are listed on a public careers page. | M | ✅ |
| FR-12 | Candidates upload a CV (PDF/DOCX, max 5 MB, file signature checked) and apply. | M | ✅ |
| FR-13 | HR can also upload a CV for a candidate. | S | ✅ |
| FR-14 | Application status workflow: Applied → Shortlisted → Interview → Offered → Hired / Rejected. Every change is saved in a status history. | M | ✅ |
| FR-15 | Interviews are scheduled with an interviewer; double booking is prevented. | M | ✅ |
| FR-16 | Offer letters are issued; when an offer is accepted the candidate is hired automatically (employee record created). | M | ✅ |
| FR-17 | Candidates see their applications and receive a notification when the status changes. | M | ✅ |

### 3.3 AI Recruitment Assistant
| ID | Requirement | Priority | Status |
|---|---|---|---|
| FR-20 | The AI reads the CV (PDF directly, DOCX as text) together with the job requirements and the candidate profile. | M | ✅ |
| FR-21 | The AI returns a match score 0–100, a recommendation (Strong / Good / Possible / Weak match), a summary, strengths, missing skills and five interview questions. | M | ✅ |
| FR-22 | Results are saved, so the page does not call the AI again each time. | M | ✅ |
| FR-23 | HR can screen all new applications of a job at once and see a ranking sorted by score. | S | ✅ |
| FR-24 | HR can ask the AI to write a job description and requirements from a job title and notes. | S | ✅ |
| FR-25 | The AI must judge only job-related skills (no age, gender, religion etc.) and only advise; HR decides. | M | ✅ |
| FR-26 | The provider can be switched between Google Gemini (free) and Claude (paid); busy models are retried automatically. | C | ✅ |

### 3.4 Employee information
| ID | Requirement | Priority | Status |
|---|---|---|---|
| FR-30 | HR maintains employees: code (auto), user account, department, designation, branch, manager, join date, salary, status. | M | ✅ |
| FR-31 | Each employee has a tabbed profile: details, education, experience, documents, family, bank & fund, career, leave, attendance, payroll. | M | ✅ |
| FR-32 | Transfers, promotions, contracts and TA/DA expenses are recorded with approval status. | S | ✅ |

### 3.5 Attendance and leave
| ID | Requirement | Priority | Status |
|---|---|---|---|
| FR-40 | Employees check in and check out; arrival after 09:30 + 10 min grace is marked *Late*. | M | ✅ |
| FR-41 | Employees apply for leave; the system calculates total days. | M | ✅ |
| FR-42 | Leave cannot start in the past, cannot overlap another pending/approved leave and cannot exceed the yearly balance of the leave type. | M | ✅ |
| FR-43 | HR approves or rejects leave; an employee cannot approve their own leave. | M | ✅ |
| FR-44 | A new leave request notifies Admin/HR; the decision notifies the employee (bell + e-mail). | M | ✅ |
| FR-45 | Holidays, shifts, overtime, work-from-home and attendance corrections are supported. | S | ✅ |

### 3.6 Payroll
| ID | Requirement | Priority | Status |
|---|---|---|---|
| FR-50 | Monthly payroll is generated for all active employees: allowance 10 % and deduction 5 % of basic; net = basic + allowance − deduction. | M | ✅ |
| FR-51 | Only one payroll per employee per month; net salary cannot be negative. | M | ✅ |
| FR-52 | Employees see their own payslips. | M | ✅ |
| FR-53 | Bonuses, tax slabs and loans/advances are recorded. | S | ✅ |

### 3.7 Reports, notifications and API
| ID | Requirement | Priority | Status |
|---|---|---|---|
| FR-60 | Dashboard with KPIs and charts (headcount, attendance, leave, hiring pipeline). | M | ✅ |
| FR-61 | 15 reports (salary sheet, attendance, leave, recruitment funnel …) and printable registers / appointment letter; CSV export. | S | ✅ |
| FR-62 | In-app notification bell with unread count; every notification is also e-mailed when SMTP is enabled. | M | ✅ |
| FR-63 | A REST API (API-key protected) exposes the same business rules for other clients. | C | ✅ |

---

## 4. Non-functional requirements

| ID | Category | Requirement |
|---|---|---|
| NFR-01 | Security | All pages require login except the careers portal; role and permission checks on every request; anti-forgery tokens on forms; security headers; HTTPS. |
| NFR-02 | Security / privacy | CVs are stored outside `wwwroot`; API keys and SMTP passwords are encrypted with ASP.NET Data Protection; soft delete keeps history. |
| NFR-03 | Performance | Normal pages load in under 2 s for ~1,000 employees; e-mails are sent in a background queue so pages never wait; AI screening of one CV within ~10–30 s. |
| NFR-04 | Reliability | AI and e-mail failures are logged and shown as friendly messages; they never stop the main action. Busy AI models are retried. |
| NFR-05 | Usability | Modern responsive UI (glass / gradient theme), searchable sidebar menu, works on laptop and mobile browsers. |
| NFR-06 | Maintainability | Layered architecture (UI → Facade → Repository → Database); generic CRUD; 25 automated unit tests. |
| NFR-07 | Portability | Runs on Windows with SQL Server / LocalDB; can be hosted on IIS or Azure. |
| NFR-08 | Fairness | The AI prompt forbids judging personal traits; AI output is advice only. |

---

## 5. Constraints and assumptions
- The free Gemini tier has per-minute and daily limits; an internet connection is needed for AI and e-mail.
- Company rules (office time 09:30, 10 % allowance, 5 % deduction) are constants in `HR.Framework/Rules.cs`.
- One company; Bangladeshi Taka (BDT) as currency.

## 6. System requirements
| | Development | Production (minimum) |
|---|---|---|
| OS | Windows 10/11 | Windows Server 2019+ / any OS with .NET 10 |
| Software | Visual Studio 2026, .NET 10 SDK, SQL Server Express / LocalDB, SSMS | .NET 10 runtime, IIS, SQL Server |
| Hardware | 8 GB RAM, dual-core CPU | 4 GB RAM, 2 vCPU |
| External | Free Google Gemini API key; Gmail app password for SMTP | same |

## 7. Feasibility (summary)
- **Technical:** all technologies are mature and free for development.
- **Economic:** no licence cost (Visual Studio Community, SQL Server Express, free Gemini tier).
- **Operational:** familiar web interface; HR staff need about one hour of training.
