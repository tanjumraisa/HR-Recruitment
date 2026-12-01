# 04 – Database Design

**DBMS:** Microsoft SQL Server (LocalDB for development) · **ORM:** Entity Framework Core (code-first) · **Database name:** `hrdb`
**Tables:** 96 · generated from the entity classes in `src/Library/HR.Entities`.

---

## 1. Design approach
1. **Code-first:** each C# class in `HR.Entities` is one table. EF Core migrations create and update the schema automatically when the app starts (`db.Database.MigrateAsync()`).
2. **Normalisation:** tables are in third normal form. Repeating data (education, skills, documents, addresses …) lives in its own detail table with a foreign key.
3. **Keys:** `int` identity primary key `<Entity>Id`; foreign keys named after the parent key (`EmployeeId`, `JobOpeningId` …).
4. **Data types:** money `decimal(18,2)`; dates `date`; timestamps `datetime2`; times `time`; text `nvarchar(n)` with the length from `[StringLength]`.
5. **Integrity:** `[Required]`, `[Range]`, `[StringLength]` and `[Choices]` attributes are checked in the business layer before saving; foreign keys and unique checks protect the database.
6. **Soft delete:** tables with `IsDeleted` / `DeletedAt` are never physically deleted; a global query filter hides them. Deletion is refused while active child rows still use the record.
7. **Audit trail:** `ApplicationDbContext.SaveChangesAsync` writes an `AuditLog` row for every insert / update / delete (changed columns, user, time), a status-history row when an application status changes, and queues new notifications for e-mail.
8. **Security of stored data:** passwords are salted hashes; CV files are stored outside `wwwroot` (`App_Data/resumes`) and only their file name is in the database; API keys and SMTP passwords are kept encrypted in `App_Data`, not in the database.

## 2. Unique indexes (database-level rules)
Filtered indexes ignore soft-deleted rows (`[IsDeleted] = 0`).

| Table | Unique on | Rule it enforces |
|---|---|---|
| Role | RoleName | No duplicate roles |
| User | Email | One account per e-mail |
| Department / Designation / LeaveType | Name / Title | No duplicate master data |
| Employee | EmployeeCode, UserId | Unique code; one employee record per user |
| Candidate | Email, UserId | One candidate profile per person |
| JobApplication | JobOpeningId + CandidateId | A candidate applies only once per job |
| OfferLetter | ApplicationId | At most one offer per application |
| Attendance | EmployeeId + Date | One attendance row per employee per day |
| Payroll | EmployeeId + Month + Year | One payroll per employee per month |

## 3. Migrations (schema history)
| Migration | Content |
|---|---|
| `InitialCreate` | Users, roles, departments, designations, employees, recruitment, leave, attendance, payroll, reviews |
| `AddSoftDelete` | `IsDeleted` / `DeletedAt` on business tables |
| `AddHrmsModules` | Branches, grades, shifts, holidays, employee detail tables, requisitions, skills, loans, funds … |
| `AddHrmsPhase2` | Outsourced staff, HRD activities, surveys, canteen, transfers, promotions, TA/DA … |
| `AddUserPermissions` | Permission, PermissionGroup, PermissionGroupMap, UserPermission |
| `AddAiScreening` | `AiScreening` table for the AI Recruitment Assistant |

## 4. Core tables (summary)
See the [ER diagram](02-ER-Diagram.md) for relationships.

| Table | Rows represent | Important rules |
|---|---|---|
| User | Login accounts | Unique e-mail; password hash; role |
| Employee | Staff | Auto employee code; one user per employee |
| JobApplication | Applications | One application per candidate per job; status workflow |
| AiScreening | AI results | Score 0–100; latest result per application is shown |
| LeaveRequest | Leave applications | No overlap; yearly balance per leave type; no self-approval |
| Payroll | Monthly salary | One per employee per month; net ≥ 0 |
| Notification | Messages | Read / unread; e-mailed through a background queue |
| AuditLog | Change history | Written automatically, read-only for Admin |

## 5. Data dictionary

- [Recruitment](#recruitment) (16 tables)
- [Employee information](#employee-information) (15 tables)
- [Attendance & leave](#attendance--leave) (12 tables)
- [Payroll](#payroll) (8 tables)
- [Provident fund](#provident-fund) (4 tables)
- [HRD activities](#hrd-activities) (16 tables)
- [Outsourced employees](#outsourced-employees) (4 tables)
- [Settings / organisation](#settings--organisation) (13 tables)
- [Administration & system](#administration--system) (8 tables)

## Recruitment


### AiScreening


| Column | Type | Constraints / notes |
|---|---|---|
| AiScreeningId | int | PK, identity |
| ApplicationId | int | FK → JobApplication; label: Application |
| MatchScore | int | range 0–100; label: Match score |
| Recommendation | nvarchar(30) | required |
| Summary | nvarchar(2000) NULL |  |
| Strengths | nvarchar(2000) NULL |  |
| MissingSkills | nvarchar(2000) NULL | label: Missing skills |
| InterviewQuestions | nvarchar(4000) NULL | label: Interview questions |
| UsedResume | bit | label: CV analysed |
| Model | nvarchar(60) NULL | label: AI model |
| CreatedAt | datetime2 | label: Screened at |

### ApplicationStatusHistory – Every status change of an application
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| ApplicationStatusHistoryId | int | PK, identity |
| ApplicationId | int | FK → JobApplication; label: Application |
| FromStatus | nvarchar(20) NULL | label: From status |
| ToStatus | nvarchar(20) | required; label: To status |
| ChangedById | int NULL | FK → User; label: Changed by |
| ChangedAt | datetime2 | label: Changed at |
| Remarks | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Candidate – Candidate profiles and CVs
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| CandidateId | int | PK, identity |
| UserId | int NULL | FK → User |
| FullName | nvarchar(100) | required |
| Email | nvarchar(150) | required |
| Phone | nvarchar(20) NULL |  |
| Skills | nvarchar(500) NULL |  |
| ExperienceYears | int |  |
| ResumePath | nvarchar(300) NULL |  |
| ResumeFileName | nvarchar(200) NULL |  |
| CreatedAt | datetime2 |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### CandidateDocument – Candidate document
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| CandidateDocumentId | int | PK, identity |
| CandidateId | int | FK → Candidate; label: Candidate |
| DocumentType | nvarchar(20) | required, one of: CV|Certificate|Portfolio|NID|Other; label: Document type |
| Title | nvarchar(150) | required |
| Reference | nvarchar(200) NULL | label: File name / link |
| Remarks | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### CandidateEducation – Candidate academic record
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| CandidateEducationId | int | PK, identity |
| CandidateId | int | FK → Candidate; label: Candidate |
| Degree | nvarchar(100) | required |
| Institution | nvarchar(150) | required |
| PassingYear | int | range 1950–2100; label: Passing year |
| Result | nvarchar(20) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### CandidateExperience – Candidate work history
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| CandidateExperienceId | int | PK, identity |
| CandidateId | int | FK → Candidate; label: Candidate |
| CompanyName | nvarchar(150) | required; label: Company name |
| Position | nvarchar(100) NULL |  |
| FromDate | date | label: From date |
| ToDate | date NULL | label: To date |
| Responsibilities | nvarchar(2000) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### CandidateSkill – Skill of a candidate
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| CandidateSkillId | int | PK, identity |
| CandidateId | int | FK → Candidate; label: Candidate |
| SkillId | int | FK → Skill; label: Skill |
| Proficiency | nvarchar(20) | required, one of: Beginner|Intermediate|Advanced|Expert |
| YearsOfExperience | int | range 0–60; label: Years of experience |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Interview – Interview schedule
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| InterviewId | int | PK, identity |
| ApplicationId | int | FK → JobApplication |
| InterviewerId | int | FK → Employee |
| ScheduledAt | datetime2 |  |
| Mode | nvarchar(30) | required |
| Location | nvarchar(150) NULL |  |
| Status | nvarchar(20) | required |
| Score | int NULL |  |
| Feedback | nvarchar(1000) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### InterviewFeedback – Score sheet of one evaluator
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| InterviewFeedbackId | int | PK, identity |
| InterviewId | int | FK → Interview; label: Interview |
| EmployeeId | int | FK → Employee; label: Evaluator |
| TechnicalScore | int | range 0–10; label: Technical score |
| CommunicationScore | int | range 0–10; label: Communication score |
| AttitudeScore | int | range 0–10; label: Attitude score |
| Recommendation | nvarchar(20) | required, one of: StrongHire|Hire|Hold|Reject |
| Comments | nvarchar(2000) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### InterviewPanel – Interview board member
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| InterviewPanelId | int | PK, identity |
| InterviewId | int | FK → Interview; label: Interview |
| EmployeeId | int | FK → Employee; label: Panel member |
| PanelRole | nvarchar(20) | required, one of: Chair|Member|Observer; label: Panel role |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### JobAdvertisement – Job opening published on a source
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| JobAdvertisementId | int | PK, identity |
| JobOpeningId | int | FK → JobOpening; label: Job opening |
| RecruitmentSourceId | int | FK → RecruitmentSource; label: Recruitment source |
| PostedOn | date | label: Posted on |
| ExpiresOn | date NULL | label: Expires on |
| Cost | decimal(18, 2) | range typeof(decimal)–"0" |
| Url | nvarchar(300) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### JobApplication – Applications and hiring pipeline
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| ApplicationId | int | PK, identity |
| JobOpeningId | int | FK → JobOpening |
| CandidateId | int | FK → Candidate |
| AppliedAt | datetime2 |  |
| Status | nvarchar(20) | required |
| CoverLetter | nvarchar(2000) NULL |  |
| Notes | nvarchar(1000) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### JobOpening – Vacancies published on the careers page
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| JobOpeningId | int | PK, identity |
| Title | nvarchar(150) | required |
| DepartmentId | int | FK → Department |
| DesignationId | int | FK → Designation |
| Vacancies | int |  |
| Description | nvarchar(max) | required |
| Requirements | nvarchar(max) NULL |  |
| SalaryMin | decimal(18, 2) |  |
| SalaryMax | decimal(18, 2) |  |
| EmploymentType | nvarchar(30) | required |
| Deadline | date |  |
| Status | nvarchar(20) | required |
| PostedById | int | FK → User |
| CreatedAt | datetime2 |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### JobSkill – Skill required by a job (used for matching)
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| JobSkillId | int | PK, identity |
| JobOpeningId | int | FK → JobOpening; label: Job opening |
| SkillId | int | FK → Skill; label: Skill |
| IsMandatory | bit | label: Mandatory |
| MinYears | int | range 0–40; label: Min years |
| Weight | int | range 1–10; label: Weight (1-10) |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### ManpowerRequisition – Request for new staff
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| ManpowerRequisitionId | int | PK, identity |
| Title | nvarchar(150) | required |
| DepartmentId | int | FK → Department; label: Department |
| DesignationId | int | FK → Designation; label: Designation |
| JobCategoryId | int NULL | FK → JobCategory; label: Job category |
| RequestedById | int | FK → Employee; label: Requested by |
| NumberOfPositions | int | range 1–500; label: Number of positions |
| RequiredBy | date | required; label: Required by |
| Justification | nvarchar(2000) NULL |  |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected|Fulfilled |
| JobOpeningId | int NULL | FK → JobOpening; label: Job opening created |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### OfferLetter – Offers (accept = hire)
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| OfferId | int | PK, identity |
| ApplicationId | int | FK → JobApplication |
| OfferedSalary | decimal(18, 2) |  |
| JoiningDate | date |  |
| Status | nvarchar(20) | required |
| IssuedAt | datetime2 |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

## Employee information


### BankAccount – Salary bank account
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| BankAccountId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| BankName | nvarchar(100) | required; label: Bank name |
| BranchName | nvarchar(100) NULL | label: Branch name |
| AccountName | nvarchar(100) NULL | label: Account name |
| AccountNumber | nvarchar(30) | required; label: Account number |
| RoutingNumber | nvarchar(20) NULL | label: Routing number |
| IsPrimary | bit | label: Salary account |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Dependent – Family member / nominee
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| DependentId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| Name | nvarchar(100) | required |
| Relationship | nvarchar(20) | required, one of: Spouse|Child|Father|Mother|Other |
| DateOfBirth | date NULL | label: Date of birth |
| Gender | nvarchar(10) | required, one of: Male|Female|Other |
| IsNominee | bit | label: Nominee |
| NomineeSharePercent | decimal(6, 2) | range typeof(decimal)–"0"; label: Nominee share % |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmergencyContact – Person to call in an emergency
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmergencyContactId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| Name | nvarchar(100) | required |
| Relationship | nvarchar(50) NULL |  |
| Phone | nvarchar(20) | required |
| Address | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Employee – Employee master list
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeId | int | PK, identity |
| EmployeeCode | nvarchar(20) | required |
| UserId | int | FK → User |
| DepartmentId | int | FK → Department |
| DesignationId | int | FK → Designation |
| ManagerId | int NULL | FK → Employee |
| BranchId | int NULL | FK → Branch |
| JoinDate | date |  |
| Salary | decimal(18, 2) |  |
| Status | nvarchar(20) | required |
| Address | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeeAddress – Present / permanent address
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeAddressId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| AddressType | nvarchar(20) | required, one of: Present|Permanent; label: Address type |
| AddressLine | nvarchar(250) | required; label: Address line |
| City | nvarchar(60) NULL |  |
| District | nvarchar(60) NULL |  |
| PostCode | nvarchar(10) NULL | label: Post code |
| Country | nvarchar(60) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeeContract – Employment contract
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeContractId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| EmploymentTypeId | int | FK → EmploymentType; label: Employment type |
| GradeId | int | FK → Grade; label: Grade |
| ContractNo | nvarchar(30) | required; label: Contract no |
| StartDate | date | label: Start date |
| EndDate | date NULL | label: End date |
| ProbationMonths | int | range 0–24; label: Probation months |
| BasicSalary | decimal(18, 2) | range typeof(decimal)–"0"; label: Basic salary |
| Status | nvarchar(20) | required, one of: Draft|Active|Expired|Terminated |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeeDocument – Personal document
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeDocumentId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| DocumentType | nvarchar(30) | required, one of: NID|Passport|Birth Certificate|Certificate|Contract|Other; label: Document type |
| Title | nvarchar(150) | required |
| DocumentNo | nvarchar(50) NULL | label: Document no |
| IssueDate | date NULL | label: Issue date |
| ExpiryDate | date NULL | label: Expiry date |
| Remarks | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeeEducation – Academic record
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeEducationId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| Degree | nvarchar(100) | required |
| Institution | nvarchar(150) | required |
| Board | nvarchar(100) NULL |  |
| PassingYear | int | range 1950–2100; label: Passing year |
| Result | nvarchar(20) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeeExperience – Previous job
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeExperienceId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| CompanyName | nvarchar(150) | required; label: Company name |
| Position | nvarchar(100) NULL |  |
| FromDate | date | label: From date |
| ToDate | date NULL | label: To date |
| Responsibilities | nvarchar(2000) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeePromotion – Promotion / increment
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeePromotionId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| FromDesignationId | int NULL | FK → Designation; label: From designation |
| ToDesignationId | int | FK → Designation; label: To designation |
| OldSalary | decimal(18, 2) | range typeof(decimal)–"0"; label: Old salary |
| NewSalary | decimal(18, 2) | range typeof(decimal)–"0"; label: New salary |
| EffectiveDate | date | label: Effective date |
| PromotionType | nvarchar(20) | required, one of: Promotion|Increment|Demotion; label: Promotion type |
| Remarks | nvarchar(250) NULL |  |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeeSkill – Skill of an employee
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeSkillId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| SkillId | int | FK → Skill; label: Skill |
| Proficiency | nvarchar(20) | required, one of: Beginner|Intermediate|Advanced|Expert |
| YearsOfExperience | int | range 0–60; label: Years of experience |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeeTransfer – Department / workstation transfer
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeTransferId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| FromDepartmentId | int NULL | FK → Department; label: From department |
| ToDepartmentId | int | FK → Department; label: To department |
| FromBranchId | int NULL | FK → Branch; label: From workstation |
| ToBranchId | int NULL | FK → Branch; label: To workstation |
| TransferDate | date | label: Transfer date |
| Reason | nvarchar(500) NULL |  |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Team – Team inside a department
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| TeamId | int | PK, identity |
| Name | nvarchar(100) | required |
| DepartmentId | int | FK → Department; label: Department |
| LeadEmployeeId | int NULL | FK → Employee; label: Team lead |
| Description | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### TeamMember – Employee in a team
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| TeamMemberId | int | PK, identity |
| TeamId | int | FK → Team; label: Team |
| EmployeeId | int | FK → Employee; label: Employee |
| MemberRole | nvarchar(30) | required, one of: Member|Lead|Coordinator; label: Role in team |
| JoinedOn | date | label: Joined on |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### TravelExpense – TA/DA travel expense claim
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| TravelExpenseId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| TravelDate | date | label: Travel date |
| FromPlace | nvarchar(100) | required; label: From place |
| ToPlace | nvarchar(100) | required; label: To place |
| Purpose | nvarchar(250) | required |
| TransportCost | decimal(18, 2) | range typeof(decimal)–"0"; label: Transport cost |
| FoodCost | decimal(18, 2) | range typeof(decimal)–"0"; label: Food cost |
| HotelCost | decimal(18, 2) | range typeof(decimal)–"0"; label: Hotel cost |
| OtherCost | decimal(18, 2) | range typeof(decimal)–"0"; label: Other cost |
| TotalAmount | decimal(18, 2) | range typeof(decimal)–"0"; label: Total (calculated) |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected|Paid |
| ApprovedById | int NULL | FK → Employee; label: Approved by |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

## Attendance & leave


### Attendance – Daily check in / check out
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| AttendanceId | int | PK, identity |
| EmployeeId | int | FK → Employee |
| Date | date |  |
| CheckIn | time NULL |  |
| CheckOut | time NULL |  |
| Status | nvarchar(20) | required |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### AttendanceCorrection – Request to fix a punch
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| AttendanceCorrectionId | int | PK, identity |
| AttendanceId | int | FK → Attendance; label: Attendance |
| EmployeeId | int | FK → Employee; label: Requested by |
| RequestedCheckIn | time NULL | label: Requested check in |
| RequestedCheckOut | time NULL | label: Requested check out |
| Reason | nvarchar(500) | required |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### CompensatoryLeave – Leave earned for holiday work
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| CompensatoryLeaveId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| HolidayId | int NULL | FK → Holiday; label: Worked on holiday |
| WorkedOn | date | label: Worked on |
| Days | decimal(6, 2) | range typeof(decimal)–"0" |
| ExpiryDate | date NULL | label: Expiry date |
| Status | nvarchar(20) | required, one of: Available|Used|Expired |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeeShift – Shift roster of an employee
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeShiftId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| ShiftId | int | FK → Shift; label: Shift |
| FromDate | date | label: From date |
| ToDate | date NULL | label: To date |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Holiday – Holiday calendar
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| HolidayId | int | PK, identity |
| Name | nvarchar(100) | required |
| Date | date |  |
| HolidayType | nvarchar(20) | required, one of: Public|Religious|Company; label: Holiday type |
| BranchId | int NULL | FK → Branch; label: Branch (empty = all) |
| Remarks | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### LeaveBalance – Yearly leave balance
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| LeaveBalanceId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| LeaveTypeId | int | FK → LeaveType; label: Leave type |
| Year | int | range 2000–2100 |
| Entitled | int | range 0–365 |
| CarriedForward | int | range 0–365; label: Carried forward |
| Taken | int | range 0–365 |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### LeavePolicy – Leave entitlement rule
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| LeavePolicyId | int | PK, identity |
| LeaveTypeId | int | FK → LeaveType; label: Leave type |
| GradeId | int NULL | FK → Grade; label: Grade (empty = all) |
| DaysPerYear | int | range 0–365; label: Days per year |
| CarryForwardMax | int | range 0–365; label: Carry forward max |
| IsEncashable | bit | label: Encashable |
| MinServiceMonths | int | range 0–120; label: Min service months |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### LeaveRequest – Leave applications
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| LeaveRequestId | int | PK, identity |
| EmployeeId | int | FK → Employee |
| LeaveTypeId | int | FK → LeaveType |
| FromDate | date |  |
| ToDate | date |  |
| TotalDays | int |  |
| Reason | nvarchar(500) NULL |  |
| Status | nvarchar(20) | required |
| ApprovedById | int NULL | FK → Employee |
| AppliedAt | datetime2 |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### LeaveWithdrawal – Request to cancel an approved leave
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| LeaveWithdrawalId | int | PK, identity |
| LeaveRequestId | int | FK → LeaveRequest; label: Leave |
| EmployeeId | int | FK → Employee; label: Employee |
| Reason | nvarchar(500) | required |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### OvertimeRecord – Extra working hours
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| OvertimeRecordId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| AttendanceId | int NULL | FK → Attendance; label: Attendance |
| Date | date |  |
| Hours | decimal(6, 2) | range typeof(decimal)–"0" |
| RatePerHour | decimal(18, 2) | range typeof(decimal)–"0"; label: Rate per hour |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected|Paid |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### ShiftSwapRequest – Shift exchange between two employees
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| ShiftSwapRequestId | int | PK, identity |
| RequesterId | int | FK → Employee; label: Requested by |
| SwapWithId | int | FK → Employee; label: Swap with |
| ShiftId | int | FK → Shift; label: Shift |
| SwapDate | date | label: Swap date |
| Reason | nvarchar(500) NULL |  |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### WorkFromHomeRequest – Remote work request
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| WorkFromHomeRequestId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| FromDate | date | label: From date |
| ToDate | date | label: To date |
| Reason | nvarchar(500) | required |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected |
| ApprovedById | int NULL | FK → Employee; label: Approved by |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

## Payroll


### Bonus – Bonus payment
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| BonusId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| BonusType | nvarchar(20) | required, one of: Festival|Performance|Annual|Other; label: Bonus type |
| Amount | decimal(18, 2) | range typeof(decimal)–"0" |
| Month | int | range 1–12 |
| Year | int | range 2000–2100 |
| PayrollId | int NULL | FK → Payroll; label: Paid in payroll |
| Remarks | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmployeeSalaryComponent – Salary structure of an employee
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmployeeSalaryComponentId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| SalaryComponentId | int | FK → SalaryComponent; label: Salary component |
| Amount | decimal(18, 2) | range typeof(decimal)–"0" |
| EffectiveFrom | date | label: Effective from |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### LoanAdvance – Loan or salary advance
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| LoanAdvanceId | int | PK, identity |
| ReferenceNo | nvarchar(30) | required; label: Reference no |
| EmployeeId | int | FK → Employee; label: Employee |
| LoanType | nvarchar(20) | required, one of: Loan|Advance; label: Loan type |
| Amount | decimal(18, 2) | range typeof(decimal)–"0" |
| Installments | int | range 1–120 |
| InstallmentAmount | decimal(18, 2) | range typeof(decimal)–"0"; label: Installment amount |
| PaidAmount | decimal(18, 2) | range typeof(decimal)–"0"; label: Paid so far |
| IssueDate | date | label: Issue date |
| Status | nvarchar(20) | required, one of: Running|Closed |
| Purpose | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### LoanRepayment – Installment paid
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| LoanRepaymentId | int | PK, identity |
| LoanAdvanceId | int | FK → LoanAdvance; label: Loan |
| PayrollId | int NULL | FK → Payroll; label: Deducted in payroll |
| Amount | decimal(18, 2) | range typeof(decimal)–"0" |
| PaidOn | date | label: Paid on |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Payroll – Monthly payroll and payslips
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| PayrollId | int | PK, identity |
| EmployeeId | int | FK → Employee |
| Month | int |  |
| Year | int |  |
| BasicSalary | decimal(18, 2) |  |
| Allowance | decimal(18, 2) |  |
| Deduction | decimal(18, 2) |  |
| NetSalary | decimal(18, 2) |  |
| Status | nvarchar(20) | required |
| GeneratedAt | datetime2 |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### PayrollItem – Line of a payslip
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| PayrollItemId | int | PK, identity |
| PayrollId | int | FK → Payroll; label: Payroll |
| SalaryComponentId | int | FK → SalaryComponent; label: Salary component |
| Amount | decimal(18, 2) | range typeof(decimal)–"0" |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### SalaryComponent – House rent, medical, PF ...
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| SalaryComponentId | int | PK, identity |
| Name | nvarchar(100) | required |
| ComponentType | nvarchar(20) | required, one of: Earning|Deduction; label: Component type |
| CalculationType | nvarchar(20) | required, one of: Fixed|PercentOfBasic; label: Calculation type |
| DefaultValue | decimal(18, 2) | range typeof(decimal)–"0"; label: Default value |
| IsTaxable | bit | label: Taxable |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### TaxSlab – Income tax slab
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| TaxSlabId | int | PK, identity |
| Description | nvarchar(100) | required |
| FiscalYear | nvarchar(9) | required; label: Fiscal year |
| FromAmount | decimal(18, 2) | range typeof(decimal)–"0"; label: From amount |
| ToAmount | decimal(18, 2) | range typeof(decimal)–"0"; label: To amount |
| RatePercent | decimal(6, 2) | range typeof(decimal)–"0"; label: Rate percent |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

## Provident fund


### Fund – Provident, gratuity, welfare ... fund
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| FundId | int | PK, identity |
| Name | nvarchar(100) | required |
| FundType | nvarchar(30) | required, one of: ProvidentFund|Gratuity|SocialSecurity|WorkersParticipation|WorkersWelfare; label: Fund type |
| EmployeeContributionPercent | decimal(6, 2) | range typeof(decimal)–"0"; label: Employee contribution % |
| EmployerContributionPercent | decimal(6, 2) | range typeof(decimal)–"0"; label: Employer contribution % |
| Description | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### FundContribution – Monthly contribution to a fund
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| FundContributionId | int | PK, identity |
| FundMembershipId | int | FK → FundMembership; label: Member |
| PayrollId | int NULL | FK → Payroll; label: Payroll |
| Month | int | range 1–12 |
| Year | int | range 2000–2100 |
| EmployeeAmount | decimal(18, 2) | range typeof(decimal)–"0"; label: Employee amount |
| EmployerAmount | decimal(18, 2) | range typeof(decimal)–"0"; label: Employer amount |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### FundMembership – Employee member of a fund
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| FundMembershipId | int | PK, identity |
| FundId | int | FK → Fund; label: Fund |
| EmployeeId | int | FK → Employee; label: Employee |
| JoinDate | date | label: Join date |
| NomineeId | int NULL | FK → Dependent; label: Nominee |
| Status | nvarchar(20) | required, one of: Active|Closed |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### FundWithdrawal – Withdrawal / settlement from a fund
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| FundWithdrawalId | int | PK, identity |
| FundMembershipId | int | FK → FundMembership; label: Member |
| RequestDate | date | label: Request date |
| Amount | decimal(18, 2) | range typeof(decimal)–"0" |
| Reason | nvarchar(250) | required |
| Status | nvarchar(20) | required, one of: Pending|Approved|Rejected|Paid |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

## HRD activities


### CanteenItem – Canteen meal / item
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| CanteenItemId | int | PK, identity |
| Name | nvarchar(100) | required |
| MealType | nvarchar(20) | required, one of: Breakfast|Lunch|Snacks|Dinner; label: Meal type |
| UnitPrice | decimal(18, 2) | range typeof(decimal)–"0"; label: Unit price |
| SubsidyPercent | decimal(6, 2) | range typeof(decimal)–"0"; label: Company subsidy % |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### CanteenMeal – Meal taken by an employee
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| CanteenMealId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| CanteenItemId | int | FK → CanteenItem; label: Item |
| Date | date |  |
| Quantity | int | range 1–20 |
| Amount | decimal(18, 2) | range typeof(decimal)–"0"; label: Employee pays (calculated) |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### DisciplinaryAction – Warning, show cause, suspension
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| DisciplinaryActionId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| IssuedById | int NULL | FK → Employee; label: Issued by |
| IncidentDate | date | label: Incident date |
| ActionType | nvarchar(30) | required, one of: VerbalWarning|WrittenWarning|ShowCause|Suspension|Termination; label: Action type |
| Description | nvarchar(2000) | required |
| Status | nvarchar(20) | required, one of: Open|Closed |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Goal – KPI / objective
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| GoalId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| ReviewCycleId | int | FK → ReviewCycle; label: Review cycle |
| Title | nvarchar(150) | required |
| Description | nvarchar(2000) NULL |  |
| Weight | int | range 0–100 |
| ProgressPercent | int | range 0–100; label: Progress percent |
| DueDate | date | label: Due date |
| Status | nvarchar(20) | required, one of: NotStarted|InProgress|Completed |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Grievance – Employee complaint
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| GrievanceId | int | PK, identity |
| EmployeeId | int | FK → Employee; label: Employee |
| Subject | nvarchar(150) | required |
| Details | nvarchar(2000) | required |
| SubmittedOn | date | label: Submitted on |
| AssignedToId | int NULL | FK → Employee; label: Assigned to |
| Status | nvarchar(20) | required, one of: Open|InReview|Resolved|Closed |
| Resolution | nvarchar(2000) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### HrAudit – Internal HR audit
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| HrAuditId | int | PK, identity |
| Title | nvarchar(150) | required |
| DepartmentId | int NULL | FK → Department; label: Department |
| AuditDate | date | label: Audit date |
| Auditor | nvarchar(100) NULL |  |
| Score | int | range 0–100 |
| Findings | nvarchar(2000) NULL |  |
| Status | nvarchar(20) | required, one of: Planned|Done |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### HrBudget – HR budget per department
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| HrBudgetId | int | PK, identity |
| FinancialYearId | int | FK → FinancialYear; label: Financial year |
| DepartmentId | int | FK → Department; label: Department |
| Category | nvarchar(20) | required, one of: Recruitment|Training|Salary|Welfare|Other |
| BudgetAmount | decimal(18, 2) | range typeof(decimal)–"0"; label: Budget amount |
| SpentAmount | decimal(18, 2) | range typeof(decimal)–"0"; label: Spent amount |
| Remarks | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### HseIncident – Health, safety and environment incident
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| HseIncidentId | int | PK, identity |
| IncidentDate | date | label: Incident date |
| BranchId | int NULL | FK → Branch; label: Workstation |
| EmployeeId | int NULL | FK → Employee; label: Affected employee |
| IncidentType | nvarchar(20) | required, one of: Injury|NearMiss|Fire|Illness|Other; label: Incident type |
| Severity | nvarchar(20) | required, one of: Low|Medium|High |
| Description | nvarchar(2000) | required |
| ActionTaken | nvarchar(2000) NULL | label: Action taken |
| Status | nvarchar(20) | required, one of: Open|Closed |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### LabourCase – Case in labour court
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| LabourCaseId | int | PK, identity |
| CaseNo | nvarchar(50) | required; label: Case no |
| EmployeeId | int NULL | FK → Employee; label: Employee |
| Court | nvarchar(150) NULL |  |
| FiledOn | date | label: Filed on |
| NextHearing | date NULL | label: Next hearing |
| Details | nvarchar(2000) NULL |  |
| Status | nvarchar(20) | required, one of: Running|Settled|Closed |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### PerformanceReview – Appraisal ratings
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| ReviewId | int | PK, identity |
| EmployeeId | int | FK → Employee |
| ReviewerId | int | FK → Employee |
| Period | nvarchar(30) | required |
| Rating | int |  |
| Comments | nvarchar(1000) NULL |  |
| ReviewedAt | datetime2 |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### ReviewCycle – Appraisal period
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| ReviewCycleId | int | PK, identity |
| Name | nvarchar(100) | required |
| StartDate | date | label: Start date |
| EndDate | date | label: End date |
| Status | nvarchar(20) | required, one of: Planned|Open|Closed |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Survey – Employee survey
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| SurveyId | int | PK, identity |
| Title | nvarchar(150) | required |
| StartDate | date | label: Start date |
| EndDate | date | label: End date |
| Description | nvarchar(500) NULL |  |
| Status | nvarchar(20) | required, one of: Draft|Open|Closed |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### SurveyQuestion – Question of a survey
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| SurveyQuestionId | int | PK, identity |
| SurveyId | int | FK → Survey; label: Survey |
| QuestionText | nvarchar(300) | required; label: Question text |
| QuestionType | nvarchar(20) | required, one of: Rating|YesNo|Text; label: Question type |
| SortOrder | int | range 0–100; label: Sort order |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### SurveyResponse – Answer of one employee
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| SurveyResponseId | int | PK, identity |
| SurveyQuestionId | int | FK → SurveyQuestion; label: Question |
| EmployeeId | int NULL | FK → Employee; label: Employee (empty = anonymous) |
| Rating | int NULL | range 1–5 |
| Answer | nvarchar(500) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### TrainingEnrollment – Employee in a training
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| TrainingEnrollmentId | int | PK, identity |
| TrainingProgramId | int | FK → TrainingProgram; label: Training |
| EmployeeId | int | FK → Employee; label: Employee |
| Status | nvarchar(20) | required, one of: Enrolled|Completed|Cancelled |
| Score | int NULL | range 0–100 |
| CertificateNo | nvarchar(50) NULL | label: Certificate no |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### TrainingProgram – Training course
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| TrainingProgramId | int | PK, identity |
| Title | nvarchar(150) | required |
| SkillId | int NULL | FK → Skill; label: Skill developed |
| Trainer | nvarchar(100) NULL |  |
| Venue | nvarchar(150) NULL |  |
| StartDate | date | label: Start date |
| EndDate | date | label: End date |
| Capacity | int | range 1–1000 |
| Cost | decimal(18, 2) | range typeof(decimal)–"0" |
| Status | nvarchar(20) | required, one of: Planned|Running|Completed|Cancelled |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

## Outsourced employees


### OutsourcedAttendance – Daily attendance of outsourced worker
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| OutsourcedAttendanceId | int | PK, identity |
| OutsourcedEmployeeId | int | FK → OutsourcedEmployee; label: Worker |
| Date | date |  |
| CheckIn | time NULL | label: Check in |
| CheckOut | time NULL | label: Check out |
| Status | nvarchar(20) | required, one of: Present|Absent|Leave |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### OutsourcedEmployee – Contract / outsourced worker
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| OutsourcedEmployeeId | int | PK, identity |
| FullName | nvarchar(100) | required; label: Full name |
| OutsourcingAgencyId | int | FK → OutsourcingAgency; label: Agency |
| DepartmentId | int | FK → Department; label: Department |
| BranchId | int NULL | FK → Branch; label: Workstation |
| JobTitle | nvarchar(100) NULL | label: Job title |
| Phone | nvarchar(20) NULL |  |
| NationalId | nvarchar(20) NULL | label: NID |
| JoinDate | date | label: Join date |
| DailyRate | decimal(18, 2) | range typeof(decimal)–"0"; label: Daily rate |
| Status | nvarchar(20) | required, one of: Active|Inactive |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### OutsourcedSalary – Monthly wage of outsourced worker
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| OutsourcedSalaryId | int | PK, identity |
| OutsourcedEmployeeId | int | FK → OutsourcedEmployee; label: Worker |
| Month | int | range 1–12 |
| Year | int | range 2000–2100 |
| WorkingDays | int | range 0–31; label: Present days (calculated) |
| DailyRate | decimal(18, 2) | range typeof(decimal)–"0"; label: Daily rate |
| Amount | decimal(18, 2) | range typeof(decimal)–"0"; label: Amount (calculated) |
| Status | nvarchar(20) | required, one of: Generated|Paid |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### OutsourcingAgency – Manpower supplier company
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| OutsourcingAgencyId | int | PK, identity |
| Name | nvarchar(150) | required |
| ContactPerson | nvarchar(100) NULL | label: Contact person |
| Phone | nvarchar(20) NULL |  |
| Address | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

## Settings / organisation


### Branch – Office / workstation of the company
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| BranchId | int | PK, identity |
| Name | nvarchar(100) | required |
| Code | nvarchar(20) NULL |  |
| Address | nvarchar(250) NULL |  |
| Phone | nvarchar(20) NULL |  |
| IsHeadOffice | bit | label: Head office |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Department – Departments
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| DepartmentId | int | PK, identity |
| Name | nvarchar(100) | required |
| Description | nvarchar(500) NULL |  |
| IsActive | bit |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Designation – Designations and base salary
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| DesignationId | int | PK, identity |
| Title | nvarchar(100) | required |
| BaseSalary | decimal(18, 2) |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### EmploymentType – Permanent, contractual, intern ...
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| EmploymentTypeId | int | PK, identity |
| Name | nvarchar(50) | required |
| Description | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### FestivalBonusSetup – Festival bonus rule
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| FestivalBonusSetupId | int | PK, identity |
| Festival | nvarchar(30) | required, one of: EidUlFitr|EidUlAdha|DurgaPuja|Christmas|BuddhaPurnima|Other |
| EmploymentTypeId | int NULL | FK → EmploymentType; label: Employment type (empty = all) |
| CalculationType | nvarchar(20) | required, one of: PercentOfBasic|DaysOfBasic; label: Calculation type |
| Value | decimal(18, 2) | range typeof(decimal)–"0"; label: Percent or days |
| MinServiceMonths | int | range 0–120; label: Min service months |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### FinancialYear – Financial year (July-June)
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| FinancialYearId | int | PK, identity |
| Name | nvarchar(20) | required |
| StartDate | date | label: Start date |
| EndDate | date | label: End date |
| IsCurrent | bit | label: Current year |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Grade – Pay grade with salary band
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| GradeId | int | PK, identity |
| Name | nvarchar(50) | required |
| Level | int | range 1–50 |
| MinSalary | decimal(18, 2) | range typeof(decimal)–"0"; label: Min salary |
| MaxSalary | decimal(18, 2) | range typeof(decimal)–"0"; label: Max salary |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### JobCategory – Job family / category
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| JobCategoryId | int | PK, identity |
| Name | nvarchar(100) | required |
| Description | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### LeaveType – Leave types
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| LeaveTypeId | int | PK, identity |
| Name | nvarchar(50) | required |
| DaysPerYear | int |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### RecruitmentSource – Where candidates come from
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| RecruitmentSourceId | int | PK, identity |
| Name | nvarchar(100) | required |
| SourceType | nvarchar(20) | required, one of: JobPortal|Referral|SocialMedia|Agency|Campus|WalkIn; label: Source type |
| Website | nvarchar(200) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Shift – Working shift
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| ShiftId | int | PK, identity |
| Name | nvarchar(50) | required |
| StartTime | time | label: Start time |
| EndTime | time | label: End time |
| GraceMinutes | int | range 0–120; label: Grace minutes |
| IsNightShift | bit | label: Night shift |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Skill – Skill master (used by employees, candidates, jobs)
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| SkillId | int | PK, identity |
| Name | nvarchar(100) | required |
| Category | nvarchar(30) | required, one of: Technical|Soft|Language|Domain |
| Description | nvarchar(250) NULL |  |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### User – User accounts and roles


| Column | Type | Constraints / notes |
|---|---|---|
| UserId | int | PK, identity |
| FullName | nvarchar(100) | required |
| Email | nvarchar(150) | required |
| PasswordHash | nvarchar(256) | required |
| PhoneNumber | nvarchar(20) NULL |  |
| RoleId | int | FK → Role |
| IsActive | bit |  |
| CreatedAt | datetime2 |  |

## Administration & system


### AuditLog – Who changed what and when (written automatically)


| Column | Type | Constraints / notes |
|---|---|---|
| AuditLogId | int | PK, identity |
| EntityName | nvarchar(100) | required; label: Entity name |
| RecordId | nvarchar(50) NULL | label: Record |
| Action | nvarchar(20) | required |
| Changes | nvarchar(2000) NULL |  |
| UserName | nvarchar(150) NULL | label: User name |
| CreatedAt | datetime2 | label: Created at |

### Company


| Column | Type | Constraints / notes |
|---|---|---|
| CompanyId | int | PK, identity |
| Name | nvarchar(150) | required; label: Company name |
| Address | nvarchar(250) NULL |  |
| Phone | nvarchar(20) NULL |  |
| Email | nvarchar(150) NULL |  |
| IsActive | bit | label: Active |

### Notification – Message to a user
Soft delete: yes.

| Column | Type | Constraints / notes |
|---|---|---|
| NotificationId | int | PK, identity |
| UserId | int | FK → User; label: User |
| Title | nvarchar(150) | required |
| Message | nvarchar(500) NULL |  |
| Link | nvarchar(300) NULL |  |
| IsRead | bit | label: Read |
| CreatedAt | datetime2 | label: Created at |
| IsDeleted | bit |  |
| DeletedAt | datetime2 NULL |  |

### Permission


| Column | Type | Constraints / notes |
|---|---|---|
| PermissionId | int | PK, identity |
| CompanyId | int |  |
| ParentId | int NULL |  |
| Name | nvarchar(500) | required |
| DisplayText | nvarchar(500) NULL |  |
| IsActive | bit |  |

### PermissionGroup


| Column | Type | Constraints / notes |
|---|---|---|
| PermissionGroupId | int | PK, identity |
| CompanyId | int |  |
| Name | nvarchar(50) | required; label: Group name |
| Tag | nvarchar(500) NULL | label: Tag / note |

### PermissionGroupMap


| Column | Type | Constraints / notes |
|---|---|---|
| PermissionGroupMapId | int | PK, identity |
| PermissionGroupId | int |  |
| PermissionId | int |  |
| IsActive | bit |  |
| CompanyId | int |  |

### Role


| Column | Type | Constraints / notes |
|---|---|---|
| RoleId | int | PK, identity |
| RoleName | nvarchar(50) | required |

### UserPermission


| Column | Type | Constraints / notes |
|---|---|---|
| UserPermissionId | int | PK, identity |
| CompanyId | int |  |
| UserId | int |  |
| PermissionId | int NULL |  |
| PermissionGroupId | int NULL |  |

