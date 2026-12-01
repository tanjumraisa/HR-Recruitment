# 02 – Entity Relationship (ER) Diagram

The database has **96 tables**. The diagram below shows the **core entities** that the main business processes depend on: users and roles, recruitment (with the AI screening), employees and organisation, attendance, leave and payroll. The other tables are detail tables that hang off these core entities (for example `EmployeeEducation → Employee`).

> **Edit the diagram:** open [`diagrams/er-diagram.drawio`](diagrams/er-diagram.drawio) in **draw.io** (app.diagrams.net or the draw.io desktop app / VS Code extension). The PNG below is exported from the same file.

![ER diagram – core entities](diagrams/er-diagram.png)

**Notation (crow's foot):** `┼┼` exactly one · `o┼` zero or one · `<` many · dashed line = optional relation. Colours: indigo = recruitment, purple = AI, teal = organisation / employee, pink = attendance, leave and payroll, grey = system.

---

## 1. Core entities

| Entity | Purpose | Key attributes |
|---|---|---|
| **Role** | Five user roles | RoleId, RoleName |
| **User** | Login account for every person | UserId, Email (unique), PasswordHash, RoleId, IsActive |
| **Candidate** | Job seeker profile and CV | CandidateId, UserId (optional), Skills, ExperienceYears, ResumePath |
| **JobOpening** | Vacancy published on the careers page | JobOpeningId, Title, Requirements, Deadline, Status |
| **JobApplication** | A candidate applying to a job | ApplicationId, JobOpeningId, CandidateId, Status |
| **ApplicationStatusHistory** | Every status change of an application | FromStatus, ToStatus, ChangedAt |
| **Interview** | Interview of an application | ScheduledAt, InterviewerId, Score |
| **OfferLetter** | Job offer (accept = hire) | OfferedSalary, JoiningDate, Status |
| **AiScreening** | ✨ AI result for an application | MatchScore (0–100), Recommendation, Strengths, MissingSkills, InterviewQuestions, Model |
| **Department / Designation / Branch** | Organisation structure | Name / Title, BaseSalary |
| **Employee** | Staff member | EmployeeCode, UserId, DepartmentId, DesignationId, ManagerId, Salary, Status |
| **Attendance** | Daily check-in / check-out | Date, CheckIn, CheckOut, Status |
| **LeaveType / LeaveRequest** | Leave rules and applications | DaysPerYear; FromDate, ToDate, TotalDays, Status, ApprovedById |
| **Payroll** | Monthly salary of an employee | Month, Year, BasicSalary, Allowance, Deduction, NetSalary |
| **PerformanceReview** | Appraisal rating | Period, Rating (1–5), ReviewerId |
| **Notification** | Message for a user (bell + e-mail) | UserId, Title, Message, Link, IsRead |
| **AuditLog** | Automatic change history | EntityName, RecordId, Action, Changes, UserName |

## 2. Relationships

| # | Relationship | Cardinality | Meaning |
|---|---|---|---|
| R1 | Role – User | 1 : N | Each user has one role; a role has many users. |
| R2 | User – Employee | 1 : 0..1 | A staff user has one employee record. |
| R3 | User – Candidate | 1 : 0..1 | A candidate may have a login (self-registered) or be added by HR. |
| R4 | User – Notification | 1 : N | A user receives many notifications. |
| R5 | User – JobOpening | 1 : N | The HR user who posted the job. |
| R6 | Candidate – JobApplication | 1 : N | A candidate can apply to many jobs (once per job). |
| R7 | JobOpening – JobApplication | 1 : N | A job receives many applications. |
| R8 | JobApplication – Interview | 1 : N | Several interview rounds per application. |
| R9 | JobApplication – OfferLetter | 1 : 0..1 | At most one offer per application. |
| R10 | JobApplication – ApplicationStatusHistory | 1 : N | Full status trail. |
| R11 | JobApplication – AiScreening | 1 : N | Every AI run is kept; the latest is shown. |
| R12 | Department / Designation – Employee, JobOpening | 1 : N | Organisation structure. |
| R13 | Branch – Employee | 0..1 : N | Optional workstation. |
| R14 | Employee – Employee (ManagerId) | 0..1 : N | "Reports to" (self relation). |
| R15 | Employee – Interview (InterviewerId) | 1 : N | Employee who takes the interview. |
| R16 | Employee – Attendance, LeaveRequest, Payroll, PerformanceReview | 1 : N | Employee activity. |
| R17 | LeaveType – LeaveRequest | 1 : N | Each request uses one leave type. |

## 3. Design notes
- **Surrogate keys:** every table has an `int` identity primary key named `<Entity>Id`.
- **Soft delete:** most tables implement `ISoftDelete` (`IsDeleted`, `DeletedAt`) and a global query filter hides deleted rows. A row that is still used by other active rows cannot be deleted.
- **Audit:** `AuditLog` is written automatically on every save (not by each screen).
- **AI results** are stored in their own table, so the AI can be run again without losing older results.

## 4. All tables by module

| Module | Tables | Names |
|---|---|---|
| Recruitment | 16 | AiScreening, ApplicationStatusHistory, Candidate, CandidateDocument, CandidateEducation, CandidateExperience, CandidateSkill, Interview, InterviewFeedback, InterviewPanel, JobAdvertisement, JobApplication, JobOpening, JobSkill, ManpowerRequisition, OfferLetter |
| Employee information | 15 | BankAccount, Dependent, EmergencyContact, Employee, EmployeeAddress, EmployeeContract, EmployeeDocument, EmployeeEducation, EmployeeExperience, EmployeePromotion, EmployeeSkill, EmployeeTransfer, Team, TeamMember, TravelExpense |
| Attendance & leave | 12 | Attendance, AttendanceCorrection, CompensatoryLeave, EmployeeShift, Holiday, LeaveBalance, LeavePolicy, LeaveRequest, LeaveWithdrawal, OvertimeRecord, ShiftSwapRequest, WorkFromHomeRequest |
| Payroll | 8 | Bonus, EmployeeSalaryComponent, LoanAdvance, LoanRepayment, Payroll, PayrollItem, SalaryComponent, TaxSlab |
| Provident fund | 4 | Fund, FundContribution, FundMembership, FundWithdrawal |
| HRD activities | 16 | CanteenItem, CanteenMeal, DisciplinaryAction, Goal, Grievance, HrAudit, HrBudget, HseIncident, LabourCase, PerformanceReview, ReviewCycle, Survey, SurveyQuestion, SurveyResponse, TrainingEnrollment, TrainingProgram |
| Outsourced employees | 4 | OutsourcedAttendance, OutsourcedEmployee, OutsourcedSalary, OutsourcingAgency |
| Settings / organisation | 13 | Branch, Department, Designation, EmploymentType, FestivalBonusSetup, FinancialYear, Grade, JobCategory, LeaveType, RecruitmentSource, Shift, Skill, User |
| Administration & system | 8 | AuditLog, Company, Notification, Permission, PermissionGroup, PermissionGroupMap, Role, UserPermission |

The complete column list of every table is in [04 – Database Design](04-Database-Design.md).
