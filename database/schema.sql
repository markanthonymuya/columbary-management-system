PRAGMA foreign_keys = ON;
PRAGMA journal_mode = WAL;
PRAGMA synchronous = FULL;

CREATE TABLE IF NOT EXISTS schema_info (
    version INTEGER PRIMARY KEY,
    applied_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS organizations (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    address TEXT,
    phone_number TEXT,
    created_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS installations (
    id TEXT PRIMARY KEY,
    organization_id TEXT NOT NULL REFERENCES organizations(id),
    computer_name TEXT NOT NULL,
    database_lineage_id TEXT NOT NULL,
    state INTEGER NOT NULL CHECK (state IN (0,1,2)),
    last_change_sequence INTEGER NOT NULL DEFAULT 0 CHECK (last_change_sequence >= 0),
    last_backup_utc TEXT,
    created_utc TEXT NOT NULL,
    UNIQUE (organization_id, computer_name)
);

CREATE TABLE IF NOT EXISTS users (
    id TEXT PRIMARY KEY,
    google_subject TEXT NOT NULL UNIQUE,
    email TEXT NOT NULL COLLATE NOCASE,
    display_name TEXT NOT NULL,
    role INTEGER NOT NULL CHECK (role IN (1,2)),
    is_active INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0,1)),
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT,
    username TEXT COLLATE NOCASE,
    password_hash TEXT,
    password_salt TEXT,
    must_change_password INTEGER NOT NULL DEFAULT 0 CHECK (must_change_password IN (0,1)),
    last_login_utc TEXT
);

CREATE TABLE IF NOT EXISTS columbary_blocks (
    code TEXT PRIMARY KEY COLLATE NOCASE,
    name TEXT NOT NULL,
    display_order INTEGER NOT NULL,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT REFERENCES users(id)
);

CREATE TABLE IF NOT EXISTS niches (
    id TEXT PRIMARY KEY,
    niche_code TEXT NOT NULL UNIQUE,
    block_code TEXT NOT NULL CHECK (length(block_code) BETWEEN 1 AND 3 AND block_code NOT GLOB '*[^A-Z]*'),
    level INTEGER NOT NULL CHECK (level BETWEEN 1 AND 7),
    position INTEGER NOT NULL CHECK (position BETWEEN 1 AND 50),
    capacity INTEGER NOT NULL DEFAULT 4 CHECK (capacity >= 0),
    status INTEGER NOT NULL,
    remarks TEXT,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id),
    UNIQUE (block_code, level, position)
);

CREATE TABLE IF NOT EXISTS customers (
    id TEXT PRIMARY KEY,
    full_name TEXT NOT NULL,
    contact_number TEXT,
    email TEXT,
    address TEXT,
    remarks TEXT,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id)
);

CREATE INDEX IF NOT EXISTS ix_customers_name ON customers(full_name COLLATE NOCASE);
CREATE INDEX IF NOT EXISTS ix_customers_email ON customers(email COLLATE NOCASE);

CREATE TABLE IF NOT EXISTS niche_assignments (
    id TEXT PRIMARY KEY,
    niche_id TEXT NOT NULL REFERENCES niches(id),
    customer_id TEXT NOT NULL REFERENCES customers(id),
    acquired_date TEXT NOT NULL,
    ended_date TEXT,
    status TEXT NOT NULL,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id)
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_active_niche_assignment
ON niche_assignments(niche_id) WHERE ended_date IS NULL;

CREATE TABLE IF NOT EXISTS interments (
    id TEXT PRIMARY KEY,
    niche_id TEXT NOT NULL REFERENCES niches(id),
    interred_name TEXT NOT NULL,
    scheduled_date TEXT,
    scheduled_time TEXT,
    interment_date TEXT,
    remarks TEXT,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id)
);

CREATE TABLE IF NOT EXISTS account_codes (
    code TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    category TEXT NOT NULL,
    account_type TEXT NOT NULL,
    account_class TEXT NOT NULL,
    normal_balance TEXT NOT NULL CHECK (normal_balance IN ('Debit','Credit')),
    is_cash_account INTEGER NOT NULL DEFAULT 0 CHECK (is_cash_account IN (0,1)),
    is_active INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0,1))
);

CREATE TABLE IF NOT EXISTS document_sequences (
    document_type INTEGER PRIMARY KEY,
    next_value INTEGER NOT NULL DEFAULT 1 CHECK (next_value >= 1),
    updated_utc TEXT NOT NULL,
    updated_by_user_id TEXT REFERENCES users(id)
);

CREATE TABLE IF NOT EXISTS acquisition_payment_verifications (
    id TEXT PRIMARY KEY,
    niche_id TEXT NOT NULL UNIQUE REFERENCES niches(id),
    contract_amount_cents INTEGER NOT NULL,
    verified_paid_cents INTEGER NOT NULL,
    payment_date TEXT,
    reference TEXT,
    verified_utc TEXT NOT NULL,
    verified_by_user_id TEXT NOT NULL REFERENCES users(id)
);

CREATE TABLE IF NOT EXISTS account_transactions (
    id TEXT PRIMARY KEY,
    niche_id TEXT NOT NULL REFERENCES niches(id),
    transaction_kind INTEGER NOT NULL,
    transaction_date TEXT NOT NULL,
    account_code TEXT NOT NULL REFERENCES account_codes(code),
    amount_cents INTEGER NOT NULL CHECK (amount_cents > 0),
    document_type INTEGER,
    document_number TEXT,
    description TEXT,
    status TEXT NOT NULL DEFAULT 'Posted',
    reverses_transaction_id TEXT REFERENCES account_transactions(id),
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id),
    origin_installation_id TEXT NOT NULL REFERENCES installations(id),
    change_id TEXT NOT NULL UNIQUE
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_document_number
ON account_transactions(document_type, document_number)
WHERE document_type IS NOT NULL AND document_number IS NOT NULL;

CREATE TABLE IF NOT EXISTS contract_installment_schedule (
    id TEXT PRIMARY KEY,
    niche_id TEXT NOT NULL REFERENCES niches(id),
    due_date TEXT NOT NULL,
    amount_cents INTEGER NOT NULL CHECK (amount_cents > 0),
    installment_number INTEGER NOT NULL CHECK (installment_number >= 1),
    total_installments INTEGER NOT NULL CHECK (total_installments >= 1),
    status TEXT NOT NULL DEFAULT 'Scheduled',
    source_mode TEXT NOT NULL,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id),
    UNIQUE (niche_id, installment_number)
);

CREATE TABLE IF NOT EXISTS annual_rates (
    id TEXT PRIMARY KEY,
    coverage_year INTEGER NOT NULL UNIQUE CHECK (coverage_year BETWEEN 2000 AND 9999),
    amount_cents INTEGER NOT NULL CHECK (amount_cents > 0),
    assessment_date TEXT NOT NULL,
    due_date TEXT NOT NULL,
    remarks TEXT,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id)
);

CREATE TABLE IF NOT EXISTS annual_assessments (
    id TEXT PRIMARY KEY,
    niche_id TEXT NOT NULL REFERENCES niches(id),
    coverage_year INTEGER NOT NULL,
    standard_rate_cents INTEGER NOT NULL CHECK (standard_rate_cents > 0),
    assessed_amount_cents INTEGER NOT NULL CHECK (assessed_amount_cents > 0),
    applied_advance_cents INTEGER NOT NULL DEFAULT 0 CHECK (applied_advance_cents >= 0),
    status TEXT NOT NULL,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id),
    UNIQUE (niche_id, coverage_year)
);

CREATE TABLE IF NOT EXISTS advance_allocations (
    id TEXT PRIMARY KEY,
    payment_transaction_id TEXT NOT NULL REFERENCES account_transactions(id),
    niche_id TEXT NOT NULL REFERENCES niches(id),
    coverage_year INTEGER NOT NULL,
    amount_cents INTEGER NOT NULL CHECK (amount_cents > 0),
    accepted_protected_rate_cents INTEGER NOT NULL CHECK (accepted_protected_rate_cents > 0),
    is_fully_protected INTEGER NOT NULL CHECK (is_fully_protected IN (0,1)),
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id),
    UNIQUE (payment_transaction_id, niche_id, coverage_year)
);

CREATE TABLE IF NOT EXISTS deposits (
    id TEXT PRIMARY KEY,
    document_number TEXT NOT NULL UNIQUE,
    deposit_date TEXT NOT NULL,
    deposit_type TEXT NOT NULL,
    destination TEXT NOT NULL,
    proof_reference TEXT,
    amount_cents INTEGER NOT NULL CHECK (amount_cents > 0),
    remarks TEXT,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id),
    origin_installation_id TEXT NOT NULL REFERENCES installations(id),
    change_id TEXT NOT NULL UNIQUE
);

CREATE TABLE IF NOT EXISTS cash_check_vouchers (
    id TEXT PRIMARY KEY,
    document_number TEXT NOT NULL UNIQUE,
    voucher_date TEXT NOT NULL,
    payee TEXT NOT NULL,
    account_code TEXT NOT NULL REFERENCES account_codes(code),
    particulars TEXT NOT NULL,
    check_number TEXT,
    bank_account TEXT,
    amount_cents INTEGER NOT NULL CHECK (amount_cents > 0),
    deduction_account_code TEXT REFERENCES account_codes(code),
    deduction_amount_cents INTEGER NOT NULL DEFAULT 0,
    sss_deduction_cents INTEGER NOT NULL DEFAULT 0,
    philhealth_deduction_cents INTEGER NOT NULL DEFAULT 0,
    pagibig_deduction_cents INTEGER NOT NULL DEFAULT 0,
    other_payable_deduction_cents INTEGER NOT NULL DEFAULT 0,
    received_by_text TEXT,
    received_date TEXT,
    status TEXT NOT NULL,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id),
    origin_installation_id TEXT NOT NULL REFERENCES installations(id),
    change_id TEXT NOT NULL UNIQUE
);

CREATE TABLE IF NOT EXISTS journal_vouchers (
    id TEXT PRIMARY KEY,
    document_number TEXT NOT NULL UNIQUE,
    voucher_date TEXT NOT NULL,
    reference TEXT,
    explanation TEXT NOT NULL,
    status TEXT NOT NULL,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id),
    origin_installation_id TEXT NOT NULL REFERENCES installations(id),
    change_id TEXT NOT NULL UNIQUE,
    source_type TEXT,
    source_id TEXT
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_journal_source
ON journal_vouchers(source_type,source_id) WHERE source_type IS NOT NULL AND source_id IS NOT NULL;

CREATE TABLE IF NOT EXISTS journal_voucher_lines (
    id TEXT PRIMARY KEY,
    journal_voucher_id TEXT NOT NULL REFERENCES journal_vouchers(id) ON DELETE CASCADE,
    line_number INTEGER NOT NULL CHECK (line_number >= 1),
    account_code TEXT NOT NULL REFERENCES account_codes(code),
    debit_cents INTEGER NOT NULL DEFAULT 0 CHECK (debit_cents >= 0),
    credit_cents INTEGER NOT NULL DEFAULT 0 CHECK (credit_cents >= 0),
    CHECK ((debit_cents > 0 AND credit_cents = 0) OR (credit_cents > 0 AND debit_cents = 0)),
    UNIQUE (journal_voucher_id, line_number)
);

CREATE TABLE IF NOT EXISTS print_templates (
    id TEXT PRIMARY KEY,
    template_type TEXT NOT NULL,
    name TEXT NOT NULL,
    version INTEGER NOT NULL CHECK (version >= 1),
    definition_json TEXT NOT NULL,
    is_published INTEGER NOT NULL DEFAULT 0 CHECK (is_published IN (0,1)),
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id),
    UNIQUE (template_type, name, version)
);

CREATE TABLE IF NOT EXISTS email_reminders (
    id TEXT PRIMARY KEY,
    customer_id TEXT NOT NULL REFERENCES customers(id),
    annual_assessment_id TEXT REFERENCES annual_assessments(id),
    recipient_email TEXT NOT NULL,
    subject_snapshot TEXT NOT NULL,
    body_snapshot TEXT NOT NULL,
    status INTEGER NOT NULL,
    opened_utc TEXT,
    confirmed_sent_utc TEXT,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id)
);

CREATE TABLE IF NOT EXISTS audit_events (
    id TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES users(id),
    installation_id TEXT NOT NULL REFERENCES installations(id),
    action TEXT NOT NULL,
    entity_type TEXT NOT NULL,
    entity_id TEXT,
    reason TEXT,
    before_json TEXT,
    after_json TEXT,
    occurred_utc TEXT NOT NULL,
    change_id TEXT NOT NULL UNIQUE
);

CREATE TABLE IF NOT EXISTS change_log (
    change_id TEXT PRIMARY KEY,
    organization_id TEXT NOT NULL REFERENCES organizations(id),
    database_lineage_id TEXT NOT NULL,
    origin_installation_id TEXT NOT NULL REFERENCES installations(id),
    sequence_number INTEGER NOT NULL CHECK (sequence_number > 0),
    entity_type TEXT NOT NULL,
    entity_id TEXT NOT NULL,
    operation TEXT NOT NULL CHECK (operation IN ('Insert','Update','Reverse','Cancel')),
    payload_json TEXT NOT NULL,
    payload_sha256 TEXT NOT NULL,
    occurred_utc TEXT NOT NULL,
    UNIQUE (origin_installation_id, sequence_number)
);

CREATE TABLE IF NOT EXISTS synchronization_conflicts (
    id TEXT PRIMARY KEY,
    imported_change_id TEXT NOT NULL,
    entity_type TEXT NOT NULL,
    entity_id TEXT NOT NULL,
    reason TEXT NOT NULL,
    local_payload_json TEXT NOT NULL,
    imported_payload_json TEXT NOT NULL,
    status TEXT NOT NULL DEFAULT 'Open',
    resolved_utc TEXT,
    resolved_by_user_id TEXT REFERENCES users(id),
    resolution_notes TEXT
);

CREATE TABLE IF NOT EXISTS backup_history (
    id TEXT PRIMARY KEY,
    installation_id TEXT NOT NULL REFERENCES installations(id),
    file_name TEXT NOT NULL,
    destination_category TEXT NOT NULL,
    base_version TEXT NOT NULL,
    change_sequence INTEGER NOT NULL,
    sha256 TEXT NOT NULL,
    result INTEGER NOT NULL,
    created_utc TEXT NOT NULL,
    created_by_user_id TEXT NOT NULL REFERENCES users(id)
);

INSERT OR IGNORE INTO schema_info(version, applied_utc) VALUES (1, CURRENT_TIMESTAMP);
INSERT OR IGNORE INTO document_sequences(document_type, next_value, updated_utc) VALUES
    (0, 1, CURRENT_TIMESTAMP), (1, 1, CURRENT_TIMESTAMP),
    (2, 1, CURRENT_TIMESTAMP), (3, 1, CURRENT_TIMESTAMP),
    (4, 1, CURRENT_TIMESTAMP);
