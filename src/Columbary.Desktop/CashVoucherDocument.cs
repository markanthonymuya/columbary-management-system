using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

internal static class CashVoucherDocument
{
    public static FlowDocument Create(CashVoucherEntry x, OrganizationProfile org)
    {
        var d = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), FontSize = 11 };
        d.Blocks.Add(new Paragraph(new Run(org.Name)) { FontSize = 18, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 3) });
        d.Blocks.Add(new Paragraph(new Run($"{org.Address ?? ""}{(!string.IsNullOrWhiteSpace(org.Address) && !string.IsNullOrWhiteSpace(org.PhoneNumber) ? "  |  " : "")}{org.PhoneNumber ?? ""}")) { FontSize = 9, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 14) });
        d.Blocks.Add(new Paragraph(new Run("CHECK VOUCHER")) { FontSize = 16, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center });

        var numberLine = new Paragraph { Margin = new Thickness(0, 12, 0, 14) };
        numberLine.Inlines.Add(new Run("Voucher No.: "));
        numberLine.Inlines.Add(new Run(x.DocumentNumber) { FontSize = 15, FontWeight = FontWeights.Bold });
        numberLine.Inlines.Add(new Run("                                      Date: "));
        numberLine.Inlines.Add(new Run($"{x.Date:MMMM d, yyyy}") { FontWeight = FontWeights.Bold });
        d.Blocks.Add(numberLine);

        Add(d, "Payee", x.Payee.ToUpperInvariant());
        Add(d, "Account Debit", x.ExpenseLines is {Count:>0} ? "Multiple expense accounts — see itemization below" : $"{x.AccountCode} - {x.AccountName}");
        if(x.ExpenseLines is {Count:>0})AddExpenseItemization(d,x.ExpenseLines);
        if (x.DeductionAmount > 0) Add(d, "Employee Dues Credit", $"{x.DeductionAccountCode} - {x.DeductionAccountName}: {x.DeductionDisplay}");
        if (x.SssDeduction > 0) Add(d, "SSS Payable Credit", $"2110 - SSS Contributions Payable: {x.SssDeduction:₱#,##0.00}");
        if (x.PhilHealthDeduction > 0) Add(d, "PhilHealth Payable Credit", $"2120 - PhilHealth Contributions Payable: {x.PhilHealthDeduction:₱#,##0.00}");
        if (x.PagIbigDeduction > 0) Add(d, "Pag-IBIG Payable Credit", $"2130 - Pag-IBIG Contributions Payable: {x.PagIbigDeduction:₱#,##0.00}");
        if (x.OtherPayableDeduction > 0) Add(d, "Other Payables Credit", $"2190 - Other Payables: {x.OtherPayableDeduction:₱#,##0.00} (see Particulars)");
        Add(d, "Cash in Bank Credit", "1020 - Cash in Bank: " + x.NetAmountDisplay);
        Add(d, "Particulars", x.Particulars);
        Add(d, "Check Number", x.CheckNumber ?? "-");
        Add(d, "Bank Account", x.BankAccount ?? "-");
        if (x.AccountCode is "5110" or "5120")
            AddComputation(d, x);
        else
            Add(d, "Voucher Amount", x.NetAmountDisplay);
        Add(d, "Amount in Words", MoneyInWords.PhilippinePeso(x.NetAmount));

        var signatures = new Table { CellSpacing = 12, Margin = new Thickness(0, 48, 0, 0) };
        for (var i = 0; i < 4; i++) signatures.Columns.Add(new TableColumn());
        var group = new TableRowGroup();
        signatures.RowGroups.Add(group);
        var row = new TableRow();
        foreach (var signature in new[] { (org.PreparedBy,"Prepared by"),(org.CheckedBy,"Checked by"),(org.ApprovedBy,"Approved by"),(null as string,"Received by / Date") })
            row.Cells.Add(new TableCell(new Paragraph(new Run($"{signature.Item1?.ToUpperInvariant()??""}\n__________________\n{signature.Item2}")) { TextAlignment = TextAlignment.Center }));
        group.Rows.Add(row);
        d.Blocks.Add(signatures);
        return d;
    }

    private static void AddExpenseItemization(FlowDocument document,IReadOnlyList<CheckVoucherExpenseLine> lines)
    {
        var table=new Table{CellSpacing=0,Margin=new Thickness(0,10,0,8),BorderBrush=Brushes.Gray,BorderThickness=new Thickness(1)};
        table.Columns.Add(new TableColumn{Width=new GridLength(115)});
        table.Columns.Add(new TableColumn{Width=new GridLength(170)});
        table.Columns.Add(new TableColumn{Width=new GridLength(1,GridUnitType.Star)});
        table.Columns.Add(new TableColumn{Width=new GridLength(110)});
        var group=new TableRowGroup();table.RowGroups.Add(group);
        ItemRow(group,true,"ACCOUNT","ACCOUNT TITLE","DESCRIPTION / PCV","AMOUNT");
        foreach(var line in lines)ItemRow(group,false,line.AccountCode,line.AccountName,line.Description,line.AmountDisplay);
        ItemRow(group,true,"","","TOTAL",$"₱{lines.Sum(x=>x.Amount):N2}");
        document.Blocks.Add(table);
    }

    private static void ItemRow(TableRowGroup group,bool bold,params string[] values)
    {
        var row=new TableRow();
        for(var i=0;i<values.Length;i++)row.Cells.Add(new TableCell(new Paragraph(new Run(values[i])){Margin=new Thickness(4,3,4,3),FontWeight=bold?FontWeights.Bold:FontWeights.Normal,TextAlignment=i==values.Length-1?TextAlignment.Right:TextAlignment.Left}){BorderBrush=Brushes.Gray,BorderThickness=new Thickness(.5)});
        group.Rows.Add(row);
    }

    private static void AddComputation(FlowDocument d, CashVoucherEntry x)
    {
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 14, 0, 8), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
        table.Columns.Add(new TableColumn { Width = new GridLength(3, GridUnitType.Star) });
        table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var group = new TableRowGroup();
        table.RowGroups.Add(group);

        Row(group, "COMPENSATION / DEDUCTION DETAILS", "AMOUNT", true);
        Row(group, "Gross Amount / Income", x.AmountDisplay);
        if (x.DeductionAmount > 0) Row(group, $"Less: Employee Dues — {(!string.IsNullOrWhiteSpace(x.DeductionAccountName) ? x.DeductionAccountName : "Receivable")}", x.DeductionDisplay);
        if (x.SssDeduction > 0) Row(group, "Less: SSS Contribution", x.SssDeduction.ToString("₱#,##0.00"));
        if (x.PhilHealthDeduction > 0) Row(group, "Less: PhilHealth Contribution", x.PhilHealthDeduction.ToString("₱#,##0.00"));
        if (x.PagIbigDeduction > 0) Row(group, "Less: Pag-IBIG Contribution", x.PagIbigDeduction.ToString("₱#,##0.00"));
        if (x.OtherPayableDeduction > 0) Row(group, "Less: Other Payables — details in Particulars", x.OtherPayableDeduction.ToString("₱#,##0.00"));
        if (x.TotalDeductions == 0) Row(group, "Less: Deductions", "₱0.00");
        Row(group, "Total Deductions", x.TotalDeductions.ToString("₱#,##0.00"), true);
        Row(group, "NET CHECK AMOUNT", x.NetAmountDisplay, true);
        d.Blocks.Add(table);
    }

    private static void Row(TableRowGroup group, string label, string amount, bool bold = false)
    {
        var row = new TableRow();
        foreach (var value in new[] { label, amount })
            row.Cells.Add(new TableCell(new Paragraph(new Run(value)) { Margin = new Thickness(5, 3, 5, 3), FontWeight = bold ? FontWeights.Bold : FontWeights.Normal }) { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(.5) });
        group.Rows.Add(row);
    }

    private static void Add(FlowDocument d, string label, string value)
    {
        var p = new Paragraph { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 5, 0, 6), Margin = new Thickness(0) };
        p.Inlines.Add(new Run(label + ":  "));
        p.Inlines.Add(new Run(value) { FontWeight = FontWeights.Bold });
        d.Blocks.Add(p);
    }
}
