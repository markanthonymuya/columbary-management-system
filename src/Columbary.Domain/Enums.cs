namespace Columbary.Domain;

public enum UserRole { Secretary = 1, Administrator = 2 }
public enum InstallationState { Standby = 0, Active = 1, ReconciliationRequired = 2 }
public enum NicheStatus
{
    Available, Reserved, AcquiredVacant, IntermentScheduled,
    Occupied, Full, UnderMaintenance, OnHold, NonAssignable
}
public enum TransactionKind { Charge, Payment, Credit, Donation, Reversal, CustomerAdvance }
public enum DocumentType { AcknowledgementReceipt, DepositVoucher, CashCheckVoucher, JournalVoucher, Invoice }
public enum ReminderStatus { Pending, DraftOpened, UserConfirmedSent, Skipped, FollowUpLater, NotApplicable }
public enum BackupResult { Started, Verified, Failed, Imported, Reconciled }
