# Columbary Management System

A Windows desktop management and accounting application for columbary operations. It brings together donor profiles, niche assignments, inurnment schedules, annual maintenance, receipts, invoices, deposits, vouchers, inventory, accounting reports, audit history, printing, and verified backups.

## Highlights

- Administrator and Secretary accounts with role-based permissions
- Donor profiles, searchable niche map, and inurnment scheduling
- Itemized receipts, deposits, check vouchers, petty-cash vouchers, and journal vouchers
- Double-entry accounting, general ledger, financial statements, A/R aging, and bank reconciliation
- Annual-maintenance assessment, trust-fund payment tracking, reminders, and thank-you notices
- Configurable print designer, PDF/physical printing, and formal registers
- Audit trail with before-and-after values
- Verified SQLite backup and restoration packages

## Technology

- C# / .NET 10
- WPF desktop interface
- SQLite through the Windows native SQLite engine (`winsqlite3.dll`)
- Local role authorization with a Google authentication boundary
- Encrypted, lineage-aware backup/change packages (service contract in M1)

## Projects

- `Columbary.Domain` — entities, enums, invariants, and value rules
- `Columbary.Application` — use-case services and interfaces
- `Columbary.Infrastructure` — SQLite initialization and persistence adapters
- `Columbary.Desktop` — WPF application shell
- `Columbary.SmokeTests` — package-free executable smoke tests

## Build prerequisites

Install the .NET 10 SDK with Windows Desktop support, then run:

```powershell
dotnet restore Columbary.sln
dotnet build Columbary.sln -c Release
dotnet run --project tests/Columbary.SmokeTests
dotnet run --project src/Columbary.Desktop
```

No third-party NuGet package is required.

## Google sign-in configuration

Google OAuth credentials are intentionally excluded from source control. To enable Google sign-in:

1. Create an OAuth 2.0 **Desktop app** credential in Google Cloud.
2. Copy `src/Columbary.Desktop/google-oauth-client.example.json` to `src/Columbary.Desktop/google-oauth-client.json`.
3. Replace the placeholder values with your Desktop client ID and client secret.

Never commit `google-oauth-client.json`. The repository ignores it automatically.

## Data privacy

Local SQLite databases (`*.db`, `*.sqlite`, and related WAL/SHM files), verified backups (`*.cmbak`), signing certificates, generated packages, and OAuth credentials are excluded from the repository. Production donor and financial data must never be committed.

## Current behavior

The application now opens with a secured local sign-in. On the first upgraded launch, the existing administrator receives username `admin` and the one-time password documented in the release handoff; a password change is mandatory before the main window opens. Administrators can create Admin or Secretary accounts, change roles and active status, reset temporary passwords, and view last-login status. Passwords use salted PBKDF2-SHA256 hashes, user changes are audited, deactivated accounts cannot sign in, and the final active administrator cannot be demoted or deactivated. User accounts travel with verified database backups.

The WPF application performs first-run setup, creates Blocks A-J with 3,500 niches, shows live dashboard totals, supports niche search, registers customers with niche assignments, records scheduled or actual interments, enforces capacity, and writes audit/change-log records. Production Google OAuth is represented by `IAuthenticationService`; a development administrator is used until OAuth client credentials are supplied.

Donor profiles now provide charge, payment, donation, and account-statement workflows. Payments and donations use the actual five-digit paper receipt number, prevent duplicates, and advance the continuing suggestion to the entered number plus one. Posted records remain visible; corrections are made through administrator-only reversals with a required reason. Secretaries may record transactions but cannot reverse them.

Payment and donation share one receipt-entry screen. Account statements can be printed or saved through Microsoft Print to PDF. Donor profiles show dates for pending schedules and completed interments, and clicking the dashboard Scheduled card opens the schedule list with the nearest upcoming date selected.

Double-clicking a donor in the customer register opens the full niche/donor profile and its actions. Existing donor data can be corrected only by an administrator. Receipts & Accounts has its own transaction register, defaults to today's transactions, supports a beginning/end date range, and can print or save the filtered register as PDF.

Administration includes editable organization name, address, and phone details. The default name is `Diocesan Shrine and Parish of Our Lady of Fatima`; administrator updates are audited and used in printable statement and transaction-register headers.

The main window opens maximized. Annual Maintenance supports yearly rate setup, automatic assessments for assigned niches, future-year advance receipts with protected rates, outstanding-balance monitoring, and browser/email reminder templates. Fully paid advance-payer notices remain optional.

The annual collection list hides fully paid assessments and displays the total unpaid amount. Creating an annual assessment automatically posts an Annual Maintenance Fee charge to the donor account; payments recorded against that account are applied to the oldest outstanding assessment first.

Statements of Account show the donor's niche/account reference but omit numeric accounting codes from transaction rows. Deposits & Vouchers now records deposit vouchers and cash/check vouchers with independent continuing five-digit document sequences and named accounting accounts.

Voucher registers default to today's date and support beginning/ending date filters. Cash/check vouchers can be searched by payee or particulars, and double-clicking a register row opens full details. Both registers can print or save the filtered results through Microsoft Print to PDF.

Cash/check voucher accounting choices include salaries and wages, employee benefits, electricity, water, telephone/internet, repairs, supplies, transportation, professional fees, permits, and miscellaneous expenses. Users may save normally, record-and-print immediately, or print a selected voucher later with paper-signature spaces.

Deposit and cash/check voucher forms show editable five-digit pre-printed voucher numbers and advance suggestions from the actual number saved. Successful saves clear text inputs. Individual cash/check vouchers print organization address/contact details, a larger bold voucher number, bold detail values, amount in words, and aligned Prepared by, Checked by, Approved by, and Received by/Date signature spaces.

All voucher and register printing opens a document preview before the Windows print dialog. Cash/check date-range output is titled `Disbursement Register`; Search remains left-aligned while date-range and selected-voucher print actions are right-aligned.

Print Designer now provides an administrator editing mode and a secretary read-only preview mode. Administrators can create drafts, publish templates, select document type and orientation, adjust base typography and per-printer horizontal/vertical offsets, control organization/contact and paper-signature elements, and import/export `.cmtemplate` profiles. Preview and test-print output uses locked sample placeholders so template design cannot change authoritative financial values.

The design preview is an interactive canvas: administrators may select and drag objects, delete selected objects, add custom text objects, or reset the layout. Object positions and deletions are stored with each template. Statements of Account, Acknowledgement Receipts, and Deposit Vouchers contain only a Prepared by signature line; cash/check vouchers retain Prepared, Checked, Approved, and Received/Date lines, while journal vouchers retain Prepared, Checked, and Approved lines.

System-data labels are separate from locked values. Administrators may double-click labels such as Party / Payee / Donor to edit their wording, hide selected objects, and restore hidden objects with Show All. Prepared by automatically displays the signed-in encoder's name, including on the Annual Maintenance Notice. Every designed document includes a movable upper-right print timestamp, and the fixed-layout preview/print path preserves the exact canvas positions, visibility, edited labels, offsets, and typography in printed or PDF output.

Designed pages print from a complete fixed canvas at their original 100% design scale. The print engine never enlarges the page; it scales down only when the selected printer's printable area is smaller, then centers the intact page so right-edge fields such as the timestamp are not clipped.

The Reports center provides date/as-of filtering for Cash Position, Receipts and Disbursements, Source Transaction Trial Balance, Outstanding Donor Accounts, and Niche Inventory. Results display in a searchable operational grid, open in print/PDF preview with organization identity, signed-in Prepared by name and print timestamp, and export as UTF-8 Excel-compatible CSV. Cash position and receipts/disbursement totals have automated regression coverage. Full derived double-entry general-ledger rebuilding remains the next reporting increment.

Niche identities use column-first numbering: block + column + two-digit row (`A1-01` through `A50-07`). The map displays Upper B, Upper A, Middle C, Middle B, Middle A, Lower B, and Lower A from top to bottom. Blocks are named Sister Lucia, Saint Francisco, Saint Jacinta, Angel of Peace, Sacred Heart of Jesus, Immaculate Heart of Mary, Saint Joseph, San Lorenzo Ruiz, San Pedro Calungsod, and Padre Pio for A through J respectively. Existing databases migrate their displayed niche codes without changing record IDs or linked financial/interment history.

Backup & Continuity can create a verified `.cmbak` package in a user-selected USB drive or folder. It checkpoints SQLite, includes the database snapshot and print templates, stores installation and sequence metadata plus SHA-256 checksums, reopens the package to verify its database payload, and records successful backup history. Restore, encryption/password handling, failover activation, and cross-computer change import remain subsequent continuity increments.

The schema is defined in `database/schema.sql` and is also applied by `DatabaseInitializer`.
