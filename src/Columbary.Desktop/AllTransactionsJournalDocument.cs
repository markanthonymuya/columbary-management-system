using System.Windows.Documents;
using Columbary.Application;

namespace Columbary.Desktop;

internal static class AllTransactionsJournalDocument
{
    public static FlowDocument Create(IReadOnlyList<JournalTransactionLine> lines,DateOnly begin,DateOnly end,OrganizationProfile organization,string title="ALL TRANSACTIONS JOURNAL")
    {
        var document=RegisterPrintModel.Start(organization,title,$"From {begin:MM/dd/yyyy} to {end:MM/dd/yyyy}");
        var table=RegisterPrintModel.Table(1.15,1.15,1.55,2.6,.8,2.25,1.3,1.3);var group=table.RowGroups[0];
        RegisterPrintModel.Row(group,true,"DATE","DOCUMENT","SOURCE","EXPLANATION","CODE","ACCOUNT","DEBIT","CREDIT");
        foreach(var item in lines)RegisterPrintModel.DataRow(group,
            [item.Date.ToString("MM/dd/yyyy"),item.DocumentNumber,item.Source,item.Explanation,item.AccountCode,item.AccountName,item.Debit==0?"-":Money(item.Debit),item.Credit==0?"-":Money(item.Credit)],
            codeIndex:4,accountDescriptionIndex:5);
        RegisterPrintModel.Row(group,true,"GRAND TOTAL","","","","","",Money(lines.Sum(x=>x.Debit)),Money(lines.Sum(x=>x.Credit)));
        document.Blocks.Add(table);return document;
    }

    private static string Money(decimal value)=>value.ToString("₱#,##0.00");
}
