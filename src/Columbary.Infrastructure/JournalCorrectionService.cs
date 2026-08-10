using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Infrastructure;

public sealed class JournalCorrectionService(string databasePath):IJournalCorrectionService
{
    public Task<IReadOnlyList<JournalCorrectionItem>> PreviewAsync(CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();using var db=NativeSqliteDatabase.Open(databasePath);var result=new List<JournalCorrectionItem>();
        var rows=db.Query("""
            SELECT j.id journal_id,j.document_number journal_number,j.reference,j.voucher_date,t.id transaction_id,
                   t.transaction_kind,t.account_code,t.amount_cents,t.document_number source_document,t.description,
                   t.reverses_transaction_id,n.niche_code
            FROM journal_vouchers j JOIN account_transactions t ON j.source_type='AccountTransaction' AND j.source_id=t.id
            JOIN niches n ON n.id=t.niche_id
            WHERE j.status='Posted' AND j.voucher_date>='2026-07-01'
            ORDER BY j.voucher_date,j.document_number
            """);
        foreach(var x in rows)
        {
            var kind=(TransactionKind)int.Parse(x["transaction_kind"]!);var account=x["account_code"]!;var date=DateOnly.Parse(x["voucher_date"]!);
            var amount=long.Parse(x["amount_cents"]!);string debit,credit;var nonPosting=kind==TransactionKind.Charge;
            if(kind==TransactionKind.Reversal)
            {
                var original=db.Query("SELECT transaction_kind,account_code,transaction_date FROM account_transactions WHERE id=?1",x["reverses_transaction_id"]??"").SingleOrDefault();
                if(original is null)continue;var originalKind=(TransactionKind)int.Parse(original["transaction_kind"]!);var originalAccount=original["account_code"]!;nonPosting=originalKind==TransactionKind.Charge;
                debit=nonPosting?"NON-POSTING":CashIncome(originalAccount);credit=nonPosting?"NON-POSTING":"1000";
            }
            else{debit=nonPosting?"NON-POSTING":"1000";credit=nonPosting?"NON-POSTING":CashIncome(account);}
            var lines=db.Query("SELECT account_code,debit_cents,credit_cents FROM journal_voucher_lines WHERE journal_voucher_id=?1 ORDER BY line_number",x["journal_id"]!);
            var currentDebit=string.Join(", ",lines.Where(l=>long.Parse(l["debit_cents"]!)>0).Select(l=>l["account_code"]!));
            var currentCredit=string.Join(", ",lines.Where(l=>long.Parse(l["credit_cents"]!)>0).Select(l=>l["account_code"]!));
            var currentReference=x["reference"]??"";var sourceDocument=x["source_document"]??"";var proposedReference=string.IsNullOrWhiteSpace(sourceDocument)?x["journal_number"]!:sourceDocument;
            var linesWrong=nonPosting?lines.Count>0:lines.Count!=2||currentDebit!=debit||currentCredit!=credit||
                lines.Sum(l=>long.Parse(l["debit_cents"]!))!=amount||lines.Sum(l=>long.Parse(l["credit_cents"]!))!=amount;
            if(!linesWrong)continue;
            var reasons=new List<string>{nonPosting?"uncollected receivable charge must be operational and non-posting under cash basis":$"cash collected must post to {credit} income"};
            result.Add(new(Guid.Parse(x["journal_id"]!),Guid.Parse(x["transaction_id"]!),date,x["journal_number"]!,x["niche_code"]!,
                string.IsNullOrWhiteSpace(sourceDocument)?"(blank)":sourceDocument,x["description"]??"Donor account transaction",amount/100m,
                string.IsNullOrWhiteSpace(currentDebit)?"—":currentDebit,string.IsNullOrWhiteSpace(currentCredit)?"—":currentCredit,
                debit,credit,string.IsNullOrWhiteSpace(currentReference)?"(blank)":currentReference,proposedReference,string.Join("; ",reasons)));
        }
        return Task.FromResult<IReadOnlyList<JournalCorrectionItem>>(result);
    }

    public Task<JournalCorrectionResult> ApplyAsync(IReadOnlyList<JournalCorrectionItem> preview,AuthenticatedUser administrator,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();if(administrator.Role!=UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may apply journal corrections.");
        if(preview.Count==0)return Task.FromResult(new JournalCorrectionResult(0,""));
        var directory=Path.GetDirectoryName(databasePath)!;var safety=Path.Combine(directory,$"columbary_before_journal_correction_{DateTime.Now:yyyyMMdd_HHmmss}.db");
        File.Copy(databasePath,safety,false);using var db=NativeSqliteDatabase.Open(databasePath);db.Execute("BEGIN IMMEDIATE");
        try
        {
            foreach(var item in preview)
            {
                var current=db.QueryText("SELECT source_id FROM journal_vouchers WHERE id=?1 AND source_type='AccountTransaction' AND status='Posted'",item.JournalId.ToString());
                if(current!=item.SourceTransactionId.ToString())throw new InvalidOperationException($"Journal {item.JournalNumber} changed after preview. Cancelled without applying corrections.");
                db.Execute("UPDATE journal_vouchers SET reference=?1 WHERE id=?2",item.ProposedReference,item.JournalId.ToString());
                db.Execute("DELETE FROM journal_voucher_lines WHERE journal_voucher_id=?1",item.JournalId.ToString());
                if(item.ProposedDebit=="NON-POSTING"){db.Execute("UPDATE journal_vouchers SET status='Non-Posting' WHERE id=?1",item.JournalId.ToString());continue;}
                db.Execute("UPDATE journal_vouchers SET status='Posted' WHERE id=?1",item.JournalId.ToString());
                db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,1,?3,?4,0)",Guid.NewGuid().ToString(),item.JournalId.ToString(),item.ProposedDebit,ToCents(item.Amount));
                db.Execute("INSERT INTO journal_voucher_lines(id,journal_voucher_id,line_number,account_code,debit_cents,credit_cents) VALUES(?1,?2,2,?3,0,?4)",Guid.NewGuid().ToString(),item.JournalId.ToString(),item.ProposedCredit,ToCents(item.Amount));
            }
            AuditLog.Record(db,administrator,"RepairGeneratedTransactionJournals","JournalVoucher",null,
                $"Applied {preview.Count} administrator-reviewed generated journal correction(s). Safety copy: {safety}","Update");
            db.Execute("COMMIT");
        }
        catch{db.Execute("ROLLBACK");throw;}
        return Task.FromResult(new JournalCorrectionResult(preview.Count,safety));
    }
    private static string CashIncome(string account)=>account switch{"1100"=>"4100","1200"=>"2500",_=>account};
    private static long ToCents(decimal amount)=>decimal.ToInt64(decimal.Round(amount*100m));
}
