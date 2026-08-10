using System.Windows;
using System.Windows.Documents;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

internal static class TransactionRegisterDocument
{
    public static FlowDocument Create(TransactionRegister register,OrganizationProfile organization,IReadOnlyList<SundrySubtotal>? sundries=null)
    {
        var document=RegisterPrintModel.Start(organization,"RECEIPTS REGISTER REPORT",$"From {register.BeginningDate:MM/dd/yyyy} to {register.EndingDate:MM/dd/yyyy}");
        var table=RegisterPrintModel.Table(1.05,1.15,3.2,.8,2.2,1.2,1.2);
        var group=table.RowGroups[0];
        RegisterPrintModel.Row(group,true,"DATE","REF. #","PARTICULARS","ACCT.#","ACCOUNT TITLE","DEBIT","CREDIT");
        foreach(var item in register.Items.OrderBy(x=>Sequence(x.ReceiptNumber)).ThenBy(x=>x.Date).ThenBy(x=>x.Id))
            RegisterPrintModel.DataRow(group,
                [item.Date.ToString("MM/dd/yyyy"),item.ReceiptNumber??"-",$"{item.CustomerName??"-"} ({item.NicheCode}) — {item.Description}",item.AccountCode,item.AccountName,Money(item.Amount),Money(item.Amount)],
                codeIndex:3,accountDescriptionIndex:4,donorIndex:2);
        RegisterPrintModel.Row(group,true,"GRAND TOTAL","","","","",Money(register.TotalReceipts),Money(register.TotalReceipts));
        document.Blocks.Add(table);

        document.Blocks.Add(new Paragraph(new Run("SUNDRY SUMMARY:")){FontSize=10,FontWeight=FontWeights.Bold,Margin=new Thickness(0,12,0,4)});
        var summary=RegisterPrintModel.Table(1,3,1.3);
        var summaryGroup=summary.RowGroups[0];
        RegisterPrintModel.Row(summaryGroup,true,"ACCT.#","ACCOUNT TITLE","CREDIT");
        foreach(var item in sundries??[])
            RegisterPrintModel.DataRow(summaryGroup,[item.AccountCode,item.AccountName,Money(item.Amount)],codeIndex:0,accountDescriptionIndex:1);
        RegisterPrintModel.Row(summaryGroup,true,"","TOTAL",Money((sundries??[]).Sum(x=>x.Amount)));
        document.Blocks.Add(summary);
        return document;
    }

    private static long Sequence(string? value)
    {
        try{return string.IsNullOrWhiteSpace(value)?long.MaxValue:DocumentNumber.ParseSequence(value);}
        catch{return long.MaxValue;}
    }

    private static string Money(decimal value)=>value.ToString("₱#,##0.00");
}
