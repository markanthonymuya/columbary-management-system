using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Columbary.Desktop;

internal static class InurnmentTerminology
{
    public static void Apply(Window window)
    {
        window.Title=Replace(window.Title);
        Visit(window);
    }
    private static void Visit(DependencyObject value)
    {
        if(value is TextBlock text)text.Text=Replace(text.Text);
        if(value is ContentControl content&&content.Content is string label)content.Content=Replace(label);
        if(value is FrameworkElement element&&element.ToolTip is string tip)element.ToolTip=Replace(tip);
        if(value is DataGrid grid)foreach(var column in grid.Columns)if(column.Header is string header)column.Header=Replace(header);
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(value);i++)Visit(VisualTreeHelper.GetChild(value,i));
    }
    private static string Replace(string value)=>value
        .Replace("Interments","Inurnments",StringComparison.Ordinal)
        .Replace("Interment","Inurnment",StringComparison.Ordinal)
        .Replace("interments","inurnments",StringComparison.Ordinal)
        .Replace("interment","inurnment",StringComparison.Ordinal)
        .Replace("Interred","Inurned",StringComparison.Ordinal)
        .Replace("interred","inurned",StringComparison.Ordinal);
}
