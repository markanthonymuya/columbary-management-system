using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

public sealed class JournalVoucherDetailWindow : Window
{
    public JournalVoucherDetailWindow(IAccountingService service, AuthenticatedUser user, OrganizationProfile organization, JournalEntryDetail detail, bool canEdit)
    {
        Title = $"Journal Voucher {detail.Header.DocumentNumber}";
        Width = 780;
        Height = 570;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(244, 246, 249));

        var grid = new Grid { Margin = new Thickness(24) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = $"Journal Voucher {detail.Header.DocumentNumber}", FontSize = 25, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(23, 50, 77)) });
        heading.Children.Add(new TextBlock { Text = $"Date: {detail.Header.Date:MMMM d, yyyy}    Reference: {detail.Header.Reference ?? "-"}\nExplanation: {detail.Header.Explanation}\nPrepared by: {detail.Header.PreparedBy}", Margin = new Thickness(0, 6, 0, 14), TextWrapping = TextWrapping.Wrap });
        grid.Children.Add(heading);

        var lines = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, ItemsSource = detail.Lines };
        lines.Columns.Add(new DataGridTextColumn { Header = "Line", Binding = new Binding("LineNumber"), Width = 60 });
        lines.Columns.Add(new DataGridTextColumn { Header = "Code", Binding = new Binding("AccountCode"), Width = 90 });
        lines.Columns.Add(new DataGridTextColumn { Header = "Account", Binding = new Binding("AccountName"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        lines.Columns.Add(new DataGridTextColumn { Header = "Debit", Binding = new Binding("DebitDisplay"), Width = 130 });
        lines.Columns.Add(new DataGridTextColumn { Header = "Credit", Binding = new Binding("CreditDisplay"), Width = 130 });
        Grid.SetRow(lines, 1);
        grid.Children.Add(lines);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        if (canEdit)
        {
            var edit = new Button { Content = "Edit", Width = 110, Background = Brushes.DarkGoldenrod, Foreground = Brushes.White };
            edit.Click += (_, _) =>
            {
                var editor=new JournalVoucherEditWindow(service,user,organization,detail){Owner=this};
                if(editor.ShowDialog()==true)DialogResult=true;
            };
            actions.Children.Add(edit);
        }
        var close = new Button { Content = "Close", Width = 110, Margin = new Thickness(8, 3, 0, 3), Background = Brushes.SlateGray, Foreground = Brushes.White };
        close.Click += (_, _) => Close();
        actions.Children.Add(close);
        Grid.SetRow(actions, 2);
        grid.Children.Add(actions);
        Content = grid;
    }
}
