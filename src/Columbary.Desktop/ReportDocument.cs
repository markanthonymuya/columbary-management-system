using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

internal static class ReportDocument
{
    public static FlowDocument Create(ReportResult report,OrganizationProfile organization,string preparedBy)
    {
        if(report.Title=="Cash Position Report")return FormalFinancialReportDocuments.CashPosition(report,organization);
        if(report.Title=="Statement of Receipts and Disbursements")return FormalFinancialReportDocuments.ReceiptsDisbursements(report,organization,preparedBy);
        if(report.Title=="Statement of Assets, Liabilities, and Fund Equity")return FormalFinancialReportDocuments.AssetsLiabilitiesFundEquity(report,organization,preparedBy);
        if(report.Title=="Trial Balance")return FormalFinancialReportDocuments.TrialBalance(report,organization);
        var document=new FlowDocument{FontFamily=new FontFamily("Segoe UI"),FontSize=10,PagePadding=new Thickness(35),ColumnWidth=double.PositiveInfinity};
        document.Blocks.Add(new Paragraph(new Run(organization.Name)){FontSize=18,FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,0,0,2)});
        if(!string.IsNullOrWhiteSpace(organization.Address)||!string.IsNullOrWhiteSpace(organization.PhoneNumber))
            document.Blocks.Add(new Paragraph(new Run(string.Join(" • ",new[]{organization.Address,organization.PhoneNumber}.Where(x=>!string.IsNullOrWhiteSpace(x))))){TextAlignment=TextAlignment.Center,Margin=new Thickness(0)});
        document.Blocks.Add(new Paragraph(new Run(report.Title.ToUpperInvariant())){FontSize=15,FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,12,0,3)});
        document.Blocks.Add(new Paragraph(new Run($"Period: {report.BeginningDate:MMMM d, yyyy} to {report.EndingDate:MMMM d, yyyy}")){TextAlignment=TextAlignment.Center});
        var table=new Table{CellSpacing=0};foreach(var _ in report.Headers)table.Columns.Add(new TableColumn());var group=new TableRowGroup();table.RowGroups.Add(group);Add(group,true,report.Headers.ToArray());foreach(var row in report.Rows)Add(group,false,row.Column1,row.Column2,row.Column3,row.Column4,row.Column5,row.Column6);document.Blocks.Add(table);
        var totals=report.Title=="Budget and Variance Report"?$"Total Budget: {report.TotalDebitDisplay}     Total Actual: {report.TotalCreditDisplay}":$"Debit / Inflow: {report.TotalDebitDisplay}     Credit / Outflow: {report.TotalCreditDisplay}";
        document.Blocks.Add(new Paragraph(new Run(totals)){TextAlignment=TextAlignment.Right,FontWeight=FontWeights.Bold,Margin=new Thickness(0,12,0,0)});
        if(report.Title=="Budget and Variance Report")document.Blocks.Add(new Paragraph(new Run("Legend: F = Favorable; U = Unfavorable.\nIncome variance: Actual minus Budget. Expense variance: Budget minus Actual.")){FontSize=8,FontWeight=FontWeights.Normal,Foreground=Brushes.DimGray,Margin=new Thickness(0,10,0,0),KeepTogether=true});
        document.Blocks.Add(new Paragraph(new Run($"{preparedBy.ToUpperInvariant()}\n____________________________\nPrepared by")){FontSize=9,Margin=new Thickness(0,25,0,0)});
        return document;
    }
    private static void Add(TableRowGroup group,bool header,params string[] values){var row=new TableRow{Background=header?new SolidColorBrush(Color.FromRgb(225,233,241)):Brushes.White};foreach(var value in values)row.Cells.Add(new TableCell(new Paragraph(new Run(value)){Margin=new Thickness(4),KeepTogether=true}){BorderBrush=Brushes.LightGray,BorderThickness=new Thickness(.5),FontWeight=header?FontWeights.Bold:FontWeights.Normal});group.Rows.Add(row);}
}
