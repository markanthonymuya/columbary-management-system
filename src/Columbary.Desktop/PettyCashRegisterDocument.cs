using System.Windows;
using System.Windows.Documents;
using Columbary.Application;

namespace Columbary.Desktop;

internal static class PettyCashRegisterDocument
{
    public static FlowDocument Create(IReadOnlyList<PettyCashVoucherEntry> rows,PettyCashBalance balance,DateOnly begin,DateOnly end,OrganizationProfile org)
    {
        var document=RegisterPrintModel.Start(org,"PETTY CASH REGISTER REPORT",$"From {begin:MM/dd/yyyy} to {end:MM/dd/yyyy}");
        var table=RegisterPrintModel.Table(1.15,1.15,2.45,2.2,3.45,1.35);var group=table.RowGroups[0];
        RegisterPrintModel.Row(group,true,"PCV NO.","DATE","PAYEE","ACCOUNT","PARTICULARS","AMOUNT");
        foreach(var item in rows.OrderBy(x=>x.DocumentNumber))RegisterPrintModel.DataRow(group,
            [item.DocumentNumber,item.Date.ToString("MM/dd/yyyy"),item.Payee,item.AccountDisplay,item.Particulars,Money(item.Amount)],combinedAccountIndex:3);
        RegisterPrintModel.Row(group,true,"GRAND TOTAL","","","","",Money(rows.Sum(x=>x.Amount)));document.Blocks.Add(table);
        document.Blocks.Add(new Paragraph(new Run("SUNDRY SUMMARY:")){FontSize=10,FontWeight=FontWeights.Bold,Margin=new Thickness(0,12,0,4)});
        var summary=RegisterPrintModel.Table(1,3,1.3);var summaryGroup=summary.RowGroups[0];
        RegisterPrintModel.Row(summaryGroup,true,"ACCT.#","ACCOUNT TITLE","SUBTOTAL");
        var sundries=rows.SelectMany(x=>x.ExpenseLines is{Count:>0}?x.ExpenseLines:[new CheckVoucherExpenseLine(x.AccountCode,x.AccountName,x.Particulars,x.Amount)]);
        foreach(var item in sundries.GroupBy(x=>new{x.AccountCode,x.AccountName}).OrderBy(x=>x.Key.AccountCode))
            RegisterPrintModel.DataRow(summaryGroup,[item.Key.AccountCode,item.Key.AccountName,Money(item.Sum(x=>x.Amount))],codeIndex:0,accountDescriptionIndex:1);
        RegisterPrintModel.Row(summaryGroup,true,"","TOTAL",Money(rows.Sum(x=>x.Amount)));document.Blocks.Add(summary);
        return document;
    }

    private static string Money(decimal value)=>value.ToString("₱#,##0.00");
}
