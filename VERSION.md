# Columbary Management System

Current release: **Version 2 — Milestone 15**

Version 2 restarts milestone numbering at 1. Milestone 12 adds field-level
before-and-after evidence to the Audit Log. Donor-profile, Deposit Voucher, and
Petty Cash Voucher edits identify each changed field as old value → new value,
store a structured comparison payload, and omit unchanged fields. The Inurnment
Records year navigator now lists only years present in scheduled or completed
records and skips unavailable years when using its previous/next controls.
Selecting either Schedule Notification or Inurnment Records automatically
expands the register to use the full workspace.

Milestone 13 also links every All Transactions Journal line to its originating
record. Double-click opens the source receipt, Check Voucher, Deposit Voucher,
or manual Journal Voucher; administrators can edit supported posted records,
while secretary access and reversed transactions remain view-only.

Milestone 14 adds an administrator-only startup preview of inconsistent
generated journals dated July 1, 2026 onward. It lists every proposed account
and reference correction without changing data. Apply requires a second
confirmation, creates a timestamped safety copy, updates all reviewed rows in
one transaction, and records the operation in the Audit Log.

Milestone 15 replaces the correction rules with strict cash-basis accounting.
Receivable charges remain operational, non-posting A/R; actual collections
against 1100 and 1200 post to 4100 and 4200 respectively. The Cash-Basis
Income screen and printable report show the existing A/R Aging totals only as
collection-monitoring information, excluded from income and RCBN. The
permanent Delete Trial Receipt control has been removed.
