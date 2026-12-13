# Hostel Management Module (`/Modules/Hostel`)

Isolated Hostel Management feature module inside `erp-ims` built on **ASP.NET Core 8 MVC + raw ADO.NET + Microsoft SQL Server + Bootstrap 5 + IMSAlert + SkiaSharp PDF**.

## 1. Database Setup & Migrations
Run both idempotent SQL scripts against your `IMS` database:
```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -d IMS -E -b -I -i "database\Hostel\01_Hostel_Schema.sql"
sqlcmd -S "(localdb)\MSSQLLocalDB" -d IMS -E -b -I -i "database\Hostel\02_Hostel_Seed.sql"
```

## 2. Roles & Access Control
| Role | Access Scope |
|---|---|
| **Admin / Warden** (`hostel.admin`) | Full access: Blocks, Rooms, Beds, Applications, Admit/Reject, Resident Directory, Checkout Settlement, Invoices, Payments, Expenses, Reports, Settings |
| **Accountant** (`hostel.accountant`) | Financial access: Dashboard, Residents (view), Fee Plans, Invoices, Payments, Discounts/Late Fees, Student Expenses, CSV Reports |
| **Student** (`STUDENT` / `hostel.student`) | Read-only access strictly to own Profile, Room/Bed, Expenses, Invoices, Payments, and PDF downloads (`/api/hostel/invoices/{id}/pdf`) |
| **Public** (`[AllowAnonymous]`) | `/hostel/apply` and `POST /api/hostel/applications` (duplicate phone/email check + optional ID proof upload) |

## 3. Routes & REST API (`/api/hostel`)
- **Pages (`/hostel`)**: `/hostel/apply`, `/hostel/dashboard`, `/hostel/applications`, `/hostel/students`, `/hostel/rooms`, `/hostel/invoices`, `/hostel/expenses`, `/hostel/reports`, `/hostel/settings`
- **REST Endpoints**:
  - `POST /api/hostel/applications` (public form apply) & `GET /api/hostel/applications`
  - `POST /api/hostel/applications/{id}/admit` & `POST /api/hostel/applications/{id}/reject`
  - `GET/POST /api/hostel/blocks`, `GET/POST /api/hostel/rooms`, `GET /api/hostel/beds/available`, `PATCH /api/hostel/beds/{id}/status`
  - `GET/POST /api/hostel/fee-plans`, `GET/POST /api/hostel/settings`
  - `GET /api/hostel/students`, `GET /api/hostel/students/{id}`, `POST /api/hostel/students/{id}/checkout`
  - `GET /api/hostel/invoices`, `GET /api/hostel/invoices/{id}`, `POST /api/hostel/invoices/{id}/payments`, `POST /api/hostel/invoices/{id}/adjust`, `POST /api/hostel/invoices/run-monthly`, `GET /api/hostel/invoices/{id}/pdf`
  - `GET/POST /api/hostel/expenses`
  - `GET /api/hostel/dashboard`, `GET /api/hostel/reports/dues`, `GET /api/hostel/reports/collections`, `GET /api/hostel/reports/export`

## 4. Entity Relationship Diagram

```mermaid
erDiagram
    HostelBlocks_HB ||--o{ HostelRooms_HR : "contains"
    HostelRooms_HR ||--o{ HostelBeds_HBD : "contains"
    HostelApplications_HA ||--o| HostelStudents_HS : "admitted as"
    HostelBeds_HBD ||--o| HostelStudents_HS : "allocated to (1 active max)"
    HostelFeePlans_HFP ||--o{ HostelStudents_HS : "governs fees"
    HostelStudents_HS ||--o{ HostelInvoices_HI : "billed via"
    HostelStudents_HS ||--o{ HostelExpenses_HEX : "incurs"
    HostelInvoices_HI ||--o{ HostelInvoiceItems_HII : "line items"
    HostelInvoices_HI ||--o{ HostelPayments_HP : "settled by"
    HostelInvoices_HI |o--o{ HostelExpenses_HEX : "rolls up"
```

## 5. Monthly Cron Billing
`HostelMonthlyBillingWorker` (`BackgroundService`) checks on day 1 of each month and idempotently creates `MONTHLY` invoices for all `ACTIVE` residents, automatically rolling up all unbilled `HostelExpenses_HEX` (`HEX_Billed = 0`). Admins/Accountants can also trigger `POST /api/hostel/invoices/run-monthly` on demand.

## 6. Running Automated Tests
```powershell
dotnet test "IMS.Tests\IMS.Tests.csproj" --filter "FullyQualifiedName~HostelModuleTests"
```
