# 03 – Use Case Analysis

> **Edit the diagram:** open [`diagrams/use-case-diagram.drawio`](diagrams/use-case-diagram.drawio) in draw.io. The PNG is exported from the same file.

![Use case diagram](diagrams/use-case-diagram.png)

## 1. Actors

| Actor | Type | Description |
|---|---|---|
| Candidate | Primary, external | Registers, uploads a CV, applies for jobs, tracks applications. |
| Employee | Primary | Checks in / out, applies for leave, views payslips and notifications. |
| Recruiter | Primary | Manages job openings, candidates, AI screening and interviews. |
| HR Manager | Primary (inherits Recruiter) | Offers, leave approval, employees, payroll, reports. |
| Admin | Primary (inherits HR Manager) | Users, permissions, e-mail and AI settings, audit log. |
| Google Gemini AI | Secondary system | Analyses CVs and writes job descriptions. |
| SMTP e-mail server | Secondary system | Delivers notification e-mails. |

## 2. Use case list

| ID | Use case | Actors |
|---|---|---|
| UC-01 | Register / log in | Candidate, Employee, all staff |
| UC-02 | Browse open jobs | Candidate |
| UC-03 | Apply for a job with CV | Candidate |
| UC-04 | Track my applications | Candidate |
| UC-05 | Update my profile / CV | Candidate |
| UC-06 | View notifications | Candidate, Employee, staff |
| UC-07 | Manage job openings | Recruiter |
| UC-08 | ✨ Write job description with AI | Recruiter, Gemini |
| UC-09 | ✨ Screen CV with AI | Recruiter, Gemini |
| UC-10 | ✨ Rank candidates by AI score (includes UC-09) | Recruiter |
| UC-11 | Schedule interview | Recruiter |
| UC-12 | Upload CV for a candidate | Recruiter |
| UC-13 | Issue offer letter (accept = hire) | HR Manager |
| UC-14 | Check in / check out | Employee |
| UC-15 | Apply for leave (includes UC-18) | Employee |
| UC-16 | View payslip and reviews | Employee |
| UC-17 | Approve / reject leave (includes UC-18) | HR Manager |
| UC-18 | Send notification (bell + e-mail) | System, SMTP server |
| UC-19 | Manage employees and profiles | HR Manager |
| UC-20 | Generate monthly payroll | HR Manager |
| UC-21 | Reports and registers | HR Manager |
| UC-22 | Manage users and permissions | Admin |
| UC-23 | E-mail and AI settings | Admin |
| UC-24 | View audit log | Admin |

---

## 3. Detailed use case specifications

### UC-03 Apply for a job with CV
| | |
|---|---|
| **Actor** | Candidate |
| **Pre-condition** | Candidate is logged in; the job is *Open* and before its deadline. |
| **Main flow** | 1. Candidate opens *Open jobs* and selects a job. 2. Clicks **Apply**, writes an optional cover letter. 3. System checks that the candidate has not applied to this job before. 4. System saves the application with status *Applied* and writes the first status-history row. 5. System shows "Application submitted". |
| **Alternative** | 3a. Already applied → message "This candidate has already applied for this job." |
| **Post-condition** | Application visible to HR and in *My applications*. |

### UC-09 Screen CV with AI ✨
| | |
|---|---|
| **Actor** | Recruiter (secondary: Google Gemini) |
| **Pre-condition** | AI is ON in *AI settings* with a valid API key. |
| **Main flow** | 1. Recruiter opens an application and clicks **Run AI screening**. 2. System loads the CV file (PDF sent as a document, DOCX converted to text). 3. System builds a prompt with the job requirements, the candidate profile and the scoring rules. 4. Gemini returns JSON. 5. System validates the JSON, clamps the score to 0–100 and saves an `AiScreening` row. 6. System shows the score ring, recommendation, summary, strengths, missing skills and five interview questions. |
| **Alternative** | 2a. No CV → profile only (score max 75). 4a. Model busy → retry after 2 / 5 / 10 s, then other Flash models. 5a. Unreadable answer → "The AI answer could not be read. Please try again." |
| **Business rules** | Only job-related skills are judged; the AI only advises; the decision stays with HR. |
| **Post-condition** | Score appears in the Applications list and in the AI ranking. |

See the activity diagram: [`diagrams/ai-screening-flow.png`](diagrams/ai-screening-flow.png).

### UC-15 Apply for leave
| | |
|---|---|
| **Actor** | Employee |
| **Main flow** | 1. Employee opens *Leave requests → Add*. 2. Selects leave type, from and to date, reason. 3. System calculates total days. 4. System validates: start not in the past, end ≥ start, no overlap with pending/approved leave, yearly balance not exceeded. 5. System saves the request as *Pending*. 6. System notifies every active Admin and HR Manager (UC-18). |
| **Alternative** | 4a. A rule fails → the form shows the reason, e.g. "Leave balance exceeded: Casual Leave allows 10 days per year, 8 already used or pending." |

### UC-17 Approve / reject leave
| | |
|---|---|
| **Actor** | HR Manager / Admin |
| **Main flow** | 1. HR opens *Leave requests*. 2. Clicks **Approve** or **Reject** on a pending request. 3. System checks the request is still pending and the approver is not the same employee. 4. Status becomes *Approved* / *Rejected*. 5. Employee receives a notification and an e-mail (UC-18). |
| **Alternative** | 3a. Own leave → "You cannot approve your own leave." 3b. Not pending → "Only pending requests can be approved or rejected." |

### UC-20 Generate monthly payroll
| | |
|---|---|
| **Actor** | HR Manager |
| **Main flow** | 1. HR selects month and year and clicks **Generate**. 2. For every active employee without a payroll for that month: basic = salary, allowance = 10 %, deduction = 5 %, net = basic + allowance − deduction. 3. System shows how many payrolls were created. |
| **Alternative** | Payroll already exists for an employee → skipped (no duplicates). |

### UC-13 Issue offer letter (accept = hire)
| | |
|---|---|
| **Actor** | HR Manager |
| **Pre-condition** | Application status is *Interview*. |
| **Main flow** | 1. HR issues an offer with salary and joining date. 2. Status → *Offered*; candidate is notified. 3. When the offer is accepted the system creates the employee record automatically, changes the user role from Candidate to Employee and sets the application to *Hired*. |
