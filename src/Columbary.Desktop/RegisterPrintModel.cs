using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

internal static class RegisterPrintModel
{
    public static FlowDocument Start(OrganizationProfile organization,string title,string periodSummary)
    {
        var document=new FlowDocument{FontFamily=new FontFamily("Arial"),FontSize=9,Foreground=Brushes.Black};
        document.Blocks.Add(new Paragraph(new Run(organization.Name.ToUpperInvariant())){FontSize=12,FontWeight=FontWeights.Bold});
        if(!string.IsNullOrWhiteSpace(organization.Address)||!string.IsNullOrWhiteSpace(organization.PhoneNumber))
            document.Blocks.Add(new Paragraph(new Run(string.Join(" • ",new[]{organization.Address,organization.PhoneNumber}.Where(x=>!string.IsNullOrWhiteSpace(x))))){FontSize=12});
        document.Blocks.Add(new Paragraph(new Run(title)){FontSize=12,FontWeight=FontWeights.Bold,Margin=new Thickness(0,12,0,0)});
        document.Blocks.Add(new Paragraph(new Run(periodSummary)){FontSize=10,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,8)});
        return document;
    }

    public static Table Table(params double[] widths)
    {
        var table=new Table{CellSpacing=0};
        foreach(var width in widths)table.Columns.Add(new TableColumn{Width=new GridLength(width,GridUnitType.Star)});
        table.RowGroups.Add(new TableRowGroup());
        return table;
    }

    public static void Row(TableRowGroup group,bool header,params string[] values)
    {
        var row=new TableRow();
        for(var i=0;i<values.Length;i++)row.Cells.Add(new TableCell(new Paragraph(new Run(values[i])){Margin=new Thickness(3,2,3,2),LineHeight=14,KeepTogether=true,TextAlignment=i==values.Length-1?TextAlignment.Right:TextAlignment.Left}){BorderBrush=Brushes.Black,BorderThickness=header?new Thickness(0,1,0,1):new Thickness(0,0,0,.35),FontWeight=header?FontWeights.Bold:FontWeights.Normal});
        group.Rows.Add(row);
    }

    public static void DataRow(TableRowGroup group,string[] values,int? combinedAccountIndex=null,int? codeIndex=null,int? accountDescriptionIndex=null,int? donorIndex=null)
    {
        var row=new TableRow();
        for(var i=0;i<values.Length;i++)
        {
            var paragraph=new Paragraph{Margin=new Thickness(3,2,3,2),LineHeight=14,KeepTogether=true,TextAlignment=i==values.Length-1?TextAlignment.Right:TextAlignment.Left};
            if(i==combinedAccountIndex)
            {
                var parts=values[i].Split(" - ",2,StringSplitOptions.None);
                paragraph.Inlines.Add(new Run(parts[0]){FontSize=10,FontWeight=FontWeights.Bold});
                if(parts.Length>1)paragraph.Inlines.Add(new Run($" - {parts[1]}"){FontSize=10});
            }
            else paragraph.Inlines.Add(new Run(values[i]){FontSize=i==codeIndex||i==accountDescriptionIndex?10:11,FontWeight=i==codeIndex||i==donorIndex?FontWeights.Bold:FontWeights.Normal});
            row.Cells.Add(new TableCell(paragraph){BorderBrush=Brushes.Black,BorderThickness=new Thickness(0,0,0,.35)});
        }
        group.Rows.Add(row);
    }
}
