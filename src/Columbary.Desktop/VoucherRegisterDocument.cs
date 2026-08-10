using System.Windows;
using System.Windows.Documents;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

internal static class VoucherRegisterDocument
{
    public static FlowDocument Deposits(IReadOnlyList<DepositEntry> rows,DateOnly begin,DateOnly end,OrganizationProfile org)
        =>Build(org,"DEPOSIT REGISTER REPORT",begin,end,
            rows.Select(x=>new[]{x.Date.ToString("MM/dd/yyyy"),x.DocumentNumber,x.DepositType,x.Destination,x.ProofReference??"-",Money(x.Amount)}),
            ["DATE","REF. #","TYPE","DESTINATION","PROOF","AMOUNT"],rows.Sum(x=>x.Amount),[],null);

    public static FlowDocument Cash(IReadOnlyList<CashVoucherEntry> rows,DateOnly begin,DateOnly end,OrganizationProfile org,IReadOnlyList<SundrySubtotal>? sundries=null,bool showCheckNumber=true)
    {
        var ordered=rows.OrderBy(x=>Sequence(x.DocumentNumber)).ThenBy(x=>x.Date).ToList();
        return showCheckNumber
            ?Build(org,"DISBURSEMENT REGISTER REPORT",begin,end,Expand(ordered,true),["DATE","REF. #","CHECK #","PAYEE","PARTICULARS","ACCOUNT","AMOUNT"],rows.Sum(x=>x.Amount),sundries??[],5)
            :Build(org,"DISBURSEMENT REGISTER REPORT",begin,end,Expand(ordered,false),["DATE","REF. #","PAYEE","PARTICULARS","ACCOUNT","AMOUNT"],rows.Sum(x=>x.Amount),sundries??[],4);
    }

    private static IEnumerable<string[]> Expand(IEnumerable<CashVoucherEntry> vouchers,bool showCheck)
    {
        foreach(var voucher in vouchers)
        {
            var lines=voucher.ExpenseLines is {Count:>0}
                ?voucher.ExpenseLines
                :[new CheckVoucherExpenseLine(voucher.AccountCode,voucher.AccountName,voucher.Particulars,voucher.Amount)];
            for(var index=0;index<lines.Count;index++)
            {
                var line=lines[index];var first=index==0;
                yield return showCheck
                    ?[first?voucher.Date.ToString("MM/dd/yyyy"):"",first?voucher.DocumentNumber:"",first?voucher.CheckNumber??"-":"",first?voucher.Payee:"",line.Description,$"{line.AccountCode} - {line.AccountName}",Money(line.Amount)]
                    :[first?voucher.Date.ToString("MM/dd/yyyy"):"",first?voucher.DocumentNumber:"",first?voucher.Payee:"",line.Description,$"{line.AccountCode} - {line.AccountName}",Money(line.Amount)];
            }
        }
    }

    private static FlowDocument Build(OrganizationProfile org,string title,DateOnly begin,DateOnly end,IEnumerable<string[]> rows,string[] headers,decimal total,IReadOnlyList<SundrySubtotal> sundries,int? accountIndex)
    {
        var document=RegisterPrintModel.Start(org,title,$"From {begin:MM/dd/yyyy} to {end:MM/dd/yyyy}");
        var widths=Enumerable.Repeat(1d,headers.Length).ToArray();
        if(headers.Length>3){widths[^2]=2.1;widths[Math.Min(3,headers.Length-2)]=2.5;}
        var table=RegisterPrintModel.Table(widths);var group=table.RowGroups[0];
        RegisterPrintModel.Row(group,true,headers);
        foreach(var values in rows)RegisterPrintModel.DataRow(group,values,combinedAccountIndex:accountIndex);
        var totals=Enumerable.Repeat("",headers.Length).ToArray();totals[0]="GRAND TOTAL";totals[^1]=Money(total);
        RegisterPrintModel.Row(group,true,totals);document.Blocks.Add(table);
        if(sundries.Count>0)
        {
            document.Blocks.Add(new Paragraph(new Run("SUNDRY SUMMARY:")){FontSize=10,FontWeight=FontWeights.Bold,Margin=new Thickness(0,12,0,4)});
            var summary=RegisterPrintModel.Table(1,3,1.3);var summaryGroup=summary.RowGroups[0];
            RegisterPrintModel.Row(summaryGroup,true,"ACCT.#","ACCOUNT TITLE","SUBTOTAL");
            foreach(var item in sundries)RegisterPrintModel.DataRow(summaryGroup,[item.AccountCode,item.AccountName,Money(item.Amount)],codeIndex:0,accountDescriptionIndex:1);
            RegisterPrintModel.Row(summaryGroup,true,"","TOTAL",Money(sundries.Sum(x=>x.Amount)));document.Blocks.Add(summary);
        }
        return document;
    }

    private static string Money(decimal value)=>value.ToString("₱#,##0.00");
    private static long Sequence(string? value){try{return string.IsNullOrWhiteSpace(value)?long.MaxValue:DocumentNumber.ParseSequence(value);}catch{return long.MaxValue;}}
}
