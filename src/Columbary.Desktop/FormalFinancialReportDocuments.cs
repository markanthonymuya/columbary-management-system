using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

internal static class FormalFinancialReportDocuments
{
    public static FlowDocument CashPosition(ReportResult report,OrganizationProfile org)
    {
        var d=Start(org,"Cash Position Report",$"All Bank/Cash Accounts\nFrom {report.BeginningDate:MM/dd/yyyy} to {report.EndingDate:MM/dd/yyyy}");
        var t=Table(190,92,92,105,82,100);Header(t,"Bank / Cash Account","Beg. Balance","Receipts (+)","Disbursements (-)","Adjustments","End. Balance");
        foreach(var x in report.Rows)Line(t,x.Column1,x.Column2,x.Column3,x.Column4,x.Column5,x.Column6);
        Line(t,"Total",
            Money(report.Rows.Sum(x=>ParseMoney(x.Column2))),
            Money(report.Rows.Sum(x=>ParseMoney(x.Column3))),
            Money(report.Rows.Sum(x=>ParseMoney(x.Column4))),
            Money(report.Rows.Sum(x=>ParseMoney(x.Column5))),
            Money(report.Rows.Sum(x=>ParseMoney(x.Column6))),bold:true,doubleUnderline:true);
        d.Blocks.Add(t);return d;
    }

    public static FlowDocument AssetsLiabilitiesFundEquity(ReportResult report,OrganizationProfile org,string preparedBy)
    {
        var d=Start(org,"Statement of Assets, Liabilities and Fund Equity",report.EndingDate.ToString("MMMM d, yyyy"));
        var t=Table(470,155);
        var assets=report.Rows.Where(x=>x.Column3=="Asset").ToList();
        var liabilities=report.Rows.Where(x=>x.Column3=="Liability").ToList();
        var equity=report.Rows.Where(x=>x.Column3=="Equity").ToList();
        Line(t,"ASSETS","",bold:true);
        Line(t,"Current Assets","",bold:true,indent:1);
        foreach(var x in assets)Line(t,x.Column2,x.Column5,indent:2);
        Line(t,"TOTAL CURRENT ASSETS",Money(assets.Sum(x=>ParseMoney(x.Column5))),bold:true,indent:2,underline:true);
        Line(t,"TOTAL ASSETS",Money(assets.Sum(x=>ParseMoney(x.Column5))),bold:true,indent:1,doubleUnderline:true);
        Line(t,"LIABILITIES AND FUND EQUITY","",bold:true,topSpace:true);
        Line(t,"LIABILITIES","",bold:true,indent:1);
        foreach(var x in liabilities)Line(t,x.Column2,x.Column6,indent:2);
        if(liabilities.Count>0)Line(t,"TOTAL LIABILITIES",Money(liabilities.Sum(x=>ParseMoney(x.Column6))),bold:true,indent:2,underline:true);
        Line(t,"FUND EQUITY","",bold:true,indent:1);
        foreach(var x in equity)Line(t,x.Column2,x.Column6,indent:2);
        Line(t,"TOTAL FUND EQUITY",Money(equity.Sum(x=>ParseMoney(x.Column6))),bold:true,indent:2,underline:true);
        Line(t,"TOTAL LIABILITIES AND FUND EQUITY",Money(liabilities.Concat(equity).Sum(x=>ParseMoney(x.Column6))),bold:true,indent:1,doubleUnderline:true);
        d.Blocks.Add(t);AddPreparedAndNoted(d,preparedBy,org.ApprovedBy);return d;
    }

    public static FlowDocument AssetsLiabilitiesFundEquity(IReadOnlyList<BalanceSheetItem> rows,DateOnly date,OrganizationProfile org,string preparedBy)
    {
        var d=Start(org,"Statement of Assets, Liabilities and Fund Equity",date.ToString("MMMM d, yyyy"));
        var t=Table(470,155);
        var assets=rows.Where(x=>x.Classification=="Asset").ToList();
        var current=assets.Where(x=>x.AccountCode!="1400").ToList();
        var nonCurrent=assets.Where(x=>x.AccountCode=="1400").ToList();
        Line(t,"ASSETS","",bold:true);
        if(current.Count>0){Line(t,"Current Assets","",bold:true,indent:1);foreach(var x in current)Line(t,x.AccountName,Money(x.Amount),indent:2);Line(t,"TOTAL CURRENT ASSETS",Money(current.Sum(x=>x.Amount)),bold:true,indent:2,underline:true);}
        if(nonCurrent.Count>0){Line(t,"Property and Equipment","",bold:true,indent:1);foreach(var x in nonCurrent)Line(t,x.AccountName,Money(x.Amount),indent:2);Line(t,"TOTAL PROPERTY AND EQUIPMENT",Money(nonCurrent.Sum(x=>x.Amount)),bold:true,indent:2,underline:true);}
        var totalAssets=assets.Sum(x=>x.Amount);Line(t,"TOTAL ASSETS",Money(totalAssets),bold:true,indent:1,doubleUnderline:true);
        Line(t,"LIABILITIES AND FUND EQUITY","",bold:true,topSpace:true);
        var liabilities=rows.Where(x=>x.Classification=="Liability").ToList();Line(t,"LIABILITIES","",bold:true,indent:1);foreach(var x in liabilities)Line(t,x.AccountName,Money(x.Amount),indent:2);if(liabilities.Count>0)Line(t,"TOTAL LIABILITIES",Money(liabilities.Sum(x=>x.Amount)),bold:true,indent:2,underline:true);
        var equity=rows.Where(x=>x.Classification=="Equity").ToList();Line(t,"FUND EQUITY","",bold:true,indent:1);foreach(var x in equity)Line(t,x.AccountName,Money(x.Amount),indent:2);Line(t,"TOTAL FUND EQUITY",Money(equity.Sum(x=>x.Amount)),bold:true,indent:2,underline:true);
        Line(t,"TOTAL LIABILITIES AND FUND EQUITY",Money(liabilities.Sum(x=>x.Amount)+equity.Sum(x=>x.Amount)),bold:true,indent:1,doubleUnderline:true);
        d.Blocks.Add(t);AddPreparedAndNoted(d,preparedBy,org.ApprovedBy);return d;
    }

    public static FlowDocument ReceiptsDisbursements(ReportResult report,OrganizationProfile org,string preparedBy)
    {
        var d=Start(org,"Statement of Receipts and Disbursements",$"For the period ended {report.EndingDate:MMMM d, yyyy}");
        var t=Table(430,125,70);
        var receipts=report.Rows.Where(x=>x.Column1=="Receipt").ToList();Line(t,"Receipts","","",bold:true);foreach(var x in receipts)Line(t,$"{x.Column2}  {x.Column3}",x.Column5,x.Column6,indent:1);Line(t,"TOTAL RECEIPTS",Money(report.TotalDebit),"100.00%",bold:true,indent:1,underline:true);
        var disbursements=report.Rows.Where(x=>x.Column1=="Disbursement").ToList();if(disbursements.Count>0){Line(t,"Disbursements","","",bold:true,topSpace:true);foreach(var x in disbursements)Line(t,$"{x.Column2}  {x.Column3}",x.Column5,x.Column6,indent:1);Line(t,"TOTAL DISBURSEMENTS",Money(report.TotalCredit),"100.00%",bold:true,indent:1,underline:true);}
        Line(t,"EXCESS OF RECEIPTS OVER DISBURSEMENTS",Money(report.TotalDebit-report.TotalCredit),"",bold:true,topSpace:true,doubleUnderline:true);d.Blocks.Add(t);
        AddPreparedAndNoted(d,preparedBy,org.ApprovedBy);return d;
    }

    public static FlowDocument TrialBalance(ReportResult report,OrganizationProfile org)
    {
        var d=Start(org,"Trial Balance",report.EndingDate.ToString("MMMM d, yyyy"));
        var t=Table(85,330,115,115);Header(t,"Acct.#","Account Title","Debit","Credit");
        foreach(var x in report.Rows)Line(t,x.Column1,x.Column2,x.Column5,x.Column6);
        Line(t,"","TOTAL BALANCES",Money(report.TotalDebit),Money(report.TotalCredit),bold:true,doubleUnderline:true);
        d.Blocks.Add(t);return d;
    }

    private static FlowDocument Start(OrganizationProfile org,string title,string subtitle)
    {
        var d=new FlowDocument{FontFamily=new FontFamily("Arial"),FontSize=10,Foreground=Brushes.Black};
        d.Blocks.Add(new Paragraph(new Run(org.Name)){FontSize=18,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,18)});
        d.Blocks.Add(new Paragraph(new Run($"{title}\n{subtitle}")){FontSize=10.5,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,10)});
        return d;
    }
    private static Table Table(params double[] widths){var t=new Table{CellSpacing=0};foreach(var width in widths)t.Columns.Add(new TableColumn{Width=new GridLength(width)});t.RowGroups.Add(new TableRowGroup());return t;}
    private static void Header(Table table,params string[] values){var r=new TableRow();for(var i=0;i<values.Length;i++)r.Cells.Add(Cell(values[i],true,i>=values.Length-2,new Thickness(0,1,0,1)));table.RowGroups[0].Rows.Add(r);}
    private static void Line(Table table,string label,string amount,bool bold=false,int indent=0,bool underline=false,bool doubleUnderline=false,bool topSpace=false)=>Line(table,label,amount,"",bold,indent,underline,doubleUnderline,topSpace);
    private static void Line(Table table,string label,string amount,string percent,bool bold=false,int indent=0,bool underline=false,bool doubleUnderline=false,bool topSpace=false)
    {
        var r=new TableRow();var bottom=doubleUnderline?3:underline?1:0;var top=topSpace?new Thickness(0,12,0,0):new Thickness(0);r.Cells.Add(Cell(label,bold,false,new Thickness(0,top.Top,0,0),indent));r.Cells.Add(Cell(amount,bold,true,new Thickness(0,top.Top,0,bottom)));if(table.Columns.Count>2)r.Cells.Add(Cell(percent,bold,true,new Thickness(0,top.Top,0,bottom)));table.RowGroups[0].Rows.Add(r);
    }
    private static void Line(Table table,string code,string title,string debit,string credit,bool bold=false,bool doubleUnderline=false){var r=new TableRow();var border=new Thickness(0,0,0,doubleUnderline?3:0);r.Cells.Add(Cell(code,bold,false,border));r.Cells.Add(Cell(title,bold,false,border));r.Cells.Add(Cell(debit,bold,true,border));r.Cells.Add(Cell(credit,bold,true,border));table.RowGroups[0].Rows.Add(r);}
    private static void Line(Table table,string account,string beginning,string receipts,string disbursements,string adjustments,string ending,bool bold=false,bool doubleUnderline=false){var r=new TableRow();var border=new Thickness(0,0,0,doubleUnderline?3:0);var values=new[]{account,beginning,receipts,disbursements,adjustments,ending};for(var i=0;i<values.Length;i++)r.Cells.Add(Cell(values[i],bold,i>0,border));table.RowGroups[0].Rows.Add(r);}
    private static TableCell Cell(string text,bool bold,bool right,Thickness border,int indent=0)=>new(new Paragraph(new Run(text)){Margin=new Thickness(indent*16,3,3,3),TextAlignment=right?TextAlignment.Right:TextAlignment.Left}){FontWeight=bold?FontWeights.Bold:FontWeights.Normal,BorderBrush=Brushes.Black,BorderThickness=border};
    private static TableCell Signature(string name,string label)=>new(new Paragraph(new Run($"{name.ToUpperInvariant()}\n____________________________\n{label}")){TextAlignment=TextAlignment.Center,Margin=new Thickness(20,0,20,0)});
    private static void AddPreparedAndNoted(FlowDocument document,string preparedBy,string? parishPriest)
    {
        var signatures=new Table{Margin=new Thickness(0,70,0,0)};
        signatures.Columns.Add(new TableColumn{Width=new GridLength(1,GridUnitType.Star)});
        signatures.Columns.Add(new TableColumn{Width=new GridLength(1,GridUnitType.Star)});
        var group=new TableRowGroup();signatures.RowGroups.Add(group);
        var row=new TableRow();row.Cells.Add(Signature(preparedBy,"Prepared by"));row.Cells.Add(Signature(parishPriest??"","Noted by"));group.Rows.Add(row);
        document.Blocks.Add(signatures);
    }
    private static string Money(decimal value)=>value.ToString("#,##0.00;(#,##0.00);-");
    private static decimal ParseMoney(string value)=>decimal.TryParse(new string(value.Where(c=>char.IsDigit(c)||c is '.' or '-' or '(' or ')').ToArray()).Replace("(","-").Replace(")",""),out var amount)?amount:0;
}
