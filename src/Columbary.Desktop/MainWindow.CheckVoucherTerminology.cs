using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Columbary.Desktop;

public partial class MainWindow
{
    private bool _checkVoucherTerminologyApplied;

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if(_checkVoucherTerminologyApplied)return;
        _checkVoucherTerminologyApplied=true;
        foreach(var item in VouchersPanel.Items.OfType<TabItem>())
            if(item.Header?.ToString()=="Cash / Check Vouchers")item.Header="Check Vouchers";
        RenameText(this);
    }

    private static void RenameText(DependencyObject parent)
    {
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is TextBlock text)
                text.Text=text.Text.Replace("Cash / Check Voucher","Check Voucher",StringComparison.OrdinalIgnoreCase)
                    .Replace("Cash/Check Voucher","Check Voucher",StringComparison.OrdinalIgnoreCase);
            RenameText(child);
        }
    }
}
