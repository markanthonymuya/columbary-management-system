using System.Globalization;
using System.Windows;
using System.Windows.Input;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class HistoricalRecordsWindow : Window
{
    private readonly IHistoricalRecordsService _service;
    private readonly IAccountingService _accounting;
    private readonly ICoreRecordsService _records;
    private readonly AuthenticatedUser _user;
    public HistoricalRecordsWindow(IHistoricalRecordsService service, IAccountingService accounting, ICoreRecordsService records, AuthenticatedUser user)
    {
        _service=service;_accounting=accounting;_records=records;_user=user;InitializeComponent();
        MonthCombo.ItemsSource=DateTimeFormatInfo.CurrentInfo.MonthNames.Take(12).Select((name,index)=>new MonthChoice(index+1,name)).ToList();
        YearCombo.ItemsSource=new[]{2026};MonthCombo.SelectedValuePath=nameof(MonthChoice.Number);MonthCombo.DisplayMemberPath=nameof(MonthChoice.Name);
        MonthCombo.SelectedValue=6;YearCombo.SelectedItem=2026;
        Loaded+=async(_,_)=>await RefreshAsync();
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};
    }
    private async Task RefreshAsync()
    {
        if(MonthCombo.SelectedValue is not int month||YearCombo.SelectedItem is not int year)return;
        var begin=new DateOnly(year,month,1);var end=begin.AddMonths(1).AddDays(-1);
        RecordsGrid.ItemsSource=await _service.GetAsync(begin,end,SearchBox.Text);
        var s=await _service.GetMonthSummaryAsync(year,month);
        SummaryText.Text=$"Receipts {s.Receipts:₱#,##0.00}  •  Disbursements {s.Disbursements:₱#,##0.00}  •  Net {s.NetMovement:₱#,##0.00}  •  To verify {s.ForVerificationCount}";
    }
    private async void Refresh_Click(object sender,RoutedEventArgs e)=>await RefreshAsync();
    private async void MonthChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(IsLoaded)await RefreshAsync();}
    private async void SearchBox_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;await RefreshAsync();}}
    private async void Add_Click(object sender,RoutedEventArgs e)
    {
        if(MonthCombo.SelectedValue is not int month||YearCombo.SelectedItem is not int year)return;
        var window=new HistoricalRecordEditWindow(_service,_accounting,_records,_user,new DateOnly(year,month,1)){Owner=this};
        if(window.ShowDialog()==true)await RefreshAsync();
    }
    private async void RecordsGrid_DoubleClick(object sender,MouseButtonEventArgs e)
    {
        if(RecordsGrid.SelectedItem is not HistoricalRecordEntry selected)return;
        var window=new HistoricalRecordEditWindow(_service,_accounting,_records,_user,selected.TransactionDate,selected){Owner=this};
        if(window.ShowDialog()==true)await RefreshAsync();
    }
    private sealed record MonthChoice(int Number,string Name);
}
