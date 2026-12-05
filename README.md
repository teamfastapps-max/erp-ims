# License & Copyright

**Copyright © 2026 Corpxcloud Technologies Private Limited. All rights reserved.**

This software and its source code are the exclusive property of **Corpxcloud Technologies Private Limited**.

---

## License

This software is proprietary software made available for **personal, educational, and non-commercial use only**, subject to the terms and conditions below.

### Permitted Use

Individuals may:

* Download and use this software for personal learning and experimentation.
* Modify the software for personal, educational, and non-commercial purposes.
* Study and experiment with the source code for learning purposes.
* Create personal modifications, provided that all copyright notices and license terms are retained.

**Commercial use requires prior written permission from Corpxcloud Technologies Private Limited.**

---

## Restrictions

Without prior written permission from **Corpxcloud Technologies Private Limited**, you may not:

* Use this software or any part of it for commercial purposes.
* Sell, sublicense, lease, or otherwise commercially exploit the software.
* Distribute the software or modified versions commercially.
* Use the software as part of a commercial product or service.
* Publish or redistribute the source code, in whole or in part.
* Remove, modify, or obscure copyright, license, or ownership notices.
* Claim ownership of the software or its original source code.
* Represent the software or its source code as your own.

---

## Ownership

All intellectual property rights associated with this software remain the exclusive property of:

**Corpxcloud Technologies Private Limited**

This includes, but is not limited to:

* Copyright
* Source code
* Software architecture
* Trademarks
* Branding
* Documentation
* Other proprietary intellectual property

Permission to use the software does not transfer ownership or grant any intellectual property rights beyond those explicitly provided in this license.

---

## Disclaimer

This software is provided **"AS IS"**, without warranties of any kind, whether express or implied.

This includes, but is not limited to, warranties of:

* Merchantability
* Fitness for a particular purpose
* Non-infringement
* Reliability
* Availability
* Accuracy

To the maximum extent permitted by applicable law, **Corpxcloud Technologies Private Limited** shall not be liable for any direct, indirect, incidental, consequential, special, or other damages or claims arising from or related to the use of this software.

---

## Commercial Licensing

Commercial use, enterprise deployment, redistribution, integration into commercial products or services, or other forms of commercial exploitation require **prior written permission** from Corpxcloud Technologies Private Limited.

For commercial licensing, enterprise usage, redistribution permissions, or other licensing inquiries, please visit:

**Website:** [corpxcloud.com](https://corpxcloud.com?utm_source=chatgpt.com)

---

## License Summary

| Use Case                     | Permission                               |
| ---------------------------- | ---------------------------------------- |
| Personal use                 | Allowed                                  |
| Educational use              | Allowed                                  |
| Personal modifications       | Allowed                                  |
| Learning and experimentation | Allowed                                  |
| Commercial use               | Requires written permission              |
| Commercial redistribution    | Requires written permission              |
| Enterprise usage             | Requires written permission              |
| Selling the software         | Not permitted without written permission |
| Sublicensing                 | Not permitted without written permission |
| Publishing source code       | Not permitted without written permission |
| Redistributing source code   | Not permitted without written permission |
| Claiming ownership           | Prohibited                               |
| Removing copyright notices   | Prohibited                               |

---

## Copyright Notice

Any copy or permitted modification of this software must retain the following copyright notice:

> Copyright © 2026 Corpxcloud Technologies Private Limited. All rights reserved.

The copyright notice and applicable license terms must not be removed from copies or permitted modifications.

---

## Acceptance of Terms

By downloading, accessing, modifying, or using this software, you acknowledge that you have read, understood, and agree to comply with the terms and conditions of this license.

If you do not agree with these terms, you must not use, copy, modify, distribute, or otherwise access the software.

---

# IMS Examination Management Module — Setup & Usage Guide

The **Examination Management Module** provides an integrated end-to-end workflow across **Admin**, **Teacher**, **Student**, and **Guardian** portals on ASP.NET Core 8 MVC, raw ADO.NET, and Microsoft SQL Server 2019/2022.

## 1. Prerequisites & Setup

1. **.NET 8 SDK** and **Microsoft SQL Server / LocalDB** (`(localdb)\MSSQLLocalDB`).
2. Update connection strings in `IMS.Web/appsettings.json` (and `appsettings.Development.json` if needed):
   - `ConnectionStrings:DefaultConnection` (SQL Server `IMS` database)
   - `Keycloak` settings (Admin/Staff authentication)
   - `Redis` connection string (optional permission cache)
3. **Deploy Examination Schema, Stored Procedures & Sample Seed Data**:
   ```powershell
   sqlcmd -S "(localdb)\MSSQLLocalDB" -d "IMS" -b -i "database\Examination\00_Examination_Deployment.sql"
   ```
   This idempotent master script deploys tables, TVP types, stored procedures (`02`–`22`), WBBSE/WBCHSE grade scales, and sample seed data (`23_Examination_Seed_SampleData.sql`: 1 admin, 2 teachers, 2 classes/batches, 10 students, and 2 exams).

## 2. Running the Application & Tests

- **Run Automated Tests**:
  ```powershell
  dotnet test IMS.Tests\IMS.Tests.csproj
  ```
- **Build & Run Web App**:
  ```powershell
  dotnet build erp-ims.sln
  dotnet run --project IMS.Web\IMS.Web.csproj
  ```

## 3. Usage Guide

### Admin Panel (`/Exam/Index`)
- **Dashboard Widgets (`/Home/Dashboard`)**: Live counts for Upcoming Exams, Pending Mark Entries, Pass Percentage, and Upcoming Exam schedule table.
- **Exam Types (`/Exam/ExamTypes`)**: Create, edit, delete, and activate/deactivate exam terms (Unit Test, Half-Yearly, Final, etc.).
- **Grade System Settings (`/Exam/GradeScales`)**: Define marks ranges, grade letters, grade points, and remarks (including WBBSE 10-point and WBCHSE Higher Secondary scales).
- **Examinations (`/Exam/Index` & `/Exam/Create`)**: Create exams scoped to Academic Year, Class/Course, Batch/Section, and Exam Type; publish/unpublish exam status.
- **Subjects & Teachers (`/Exam/Subjects/{id}`)**: Configure theory/practical/internal/project marks and assign teachers (enforces server-side teacher scoping).
- **Schedule & Invigilators (`/Exam/Routine/{id}`)**: Assign dates, start/end timings, classrooms, and invigilators with automatic room/batch/date clash detection, then publish routine.
- **Eligibility, Roll Numbers & Admit Cards (`/Exam/Eligibility/{id}`, `/Exam/AdmitCards/{id}`)**: Evaluate eligibility, generate roll numbers, and print individual/batch admit cards.
- **Marks Verification & Audit (`/Exam/MarksVerification/{id}`)**: Review teacher submissions (`Draft -> Submitted -> Verified -> Approved -> Locked`), send back/unlock for edits, and inspect full timestamped audit trail logs.
- **Results, Marksheets & Analytics (`/Exam/Results/{id}`, `/Exam/Marksheet`)**: Filter by class, section, subject, status, or student; recalculate totals/grades/ranks; publish/unpublish results (hidden on Student/Guardian portals until published); export CSV/Excel or print official marksheets.

### Teacher Panel (`/Exam/MyExams` & `/Exam/MyInvigilation`)
- **Assigned Exam Papers (`/Exam/MyExams`)**: Displays only exams, classes, and subjects assigned to the signed-in teacher (enforced server-side via `USP_Examination_Teacher_CheckPaperAccess` — unassigned access returns HTTP 403).
- **Marks Entry (`/Exam/BulkMarksEntry`)**: Enter theory/practical/internal/project marks or flag students as **Absent (`AB`)** / **Exempt (`EX`)**; validates non-negative numeric values capped by configured max marks; supports Save Draft and Final Submit with clear read-only locked banners.
- **Exam Timetable & Invigilation Duties (`/Exam/MyInvigilation`)**: View assigned hall supervision dates, time slots, and room locations, and mark exam hall attendance.
- **Subject Result Summary (`/Exam/SubjectResultSummary`)**: View class average, highest, lowest, pass/fail/absent counts, print subject mark sheets, or export to CSV/Excel.

---

**Copyright © 2026 Corpxcloud Technologies Private Limited. All rights reserved.**
