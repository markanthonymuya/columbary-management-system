using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class AccountingWindow
{
    private bool _journalRegisterAdded;
    private bool _allJournalDoubleClickAdded;
    private readonly DatePicker _voucherJournalBegin = new();
    private readonly DatePicker _voucherJournalEnd = new();
    private readonly TextBox _voucherJournalSearch = new() { Width = 170, MinHeight = 32, ToolTip = "Search all dates by JV number, reference, explanation, account, source, or preparer" };
    private readonly DataGrid _voucherJournalGrid = new();
    private readonly TextBlock _voucherJournalSummary = new();

    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if(!_allJournalDoubleClickAdded)
        {
            _allJournalDoubleClickAdded=true;
            GeneralJournalGrid.MouseDoubleClick+=GeneralJournalGrid_DoubleClick;
            GeneralJournalGrid.ToolTip="Double-click a line to view its source transaction. Administrators may edit supported source records.";
        }
        AddNewAccountButton();
        if (_journalRegisterAdded) return;
        _journalRegisterAdded = true;
        AddJournalVoucherRegisterTab();
        AccountingDataChanged.Changed += JournalRegisterAccountingChanged;
        Unloaded += (_, _) => AccountingDataChanged.Changed -= JournalRegisterAccountingChanged;
        await RefreshVoucherJournalAsync();
    }

    private async void JournalRegisterAccountingChanged(object? sender, EventArgs e)
    {
        try { await RefreshVoucherJournalAsync(); }
        catch (Exception ex) { Error(ex); }
    }

    private void AddJournalVoucherRegisterTab()
    {
        _voucherJournalBegin.SelectedDate = DateTime.Today;
        _voucherJournalEnd.SelectedDate = DateTime.Today;
        _voucherJournalBegin.Width = _voucherJournalEnd.Width = 140;
        var view = new Button { Content = "View Journal Vouchers", Background = Brushes.SteelBlue, Foreground = Brushes.White };
        view.Click += async (_, _) => await RefreshVoucherJournalAsync();
        var print = new Button { Content = "Print Transactions", Background = Brushes.SlateGray, Foreground = Brushes.White, Margin = new Thickness(8,3,0,3) };
        print.Click += PrintVoucherJournal_Click;
        var search = new Button { Content = "Search JV", Background = new SolidColorBrush(Color.FromRgb(122,90,0)), Foreground = Brushes.White, Margin = new Thickness(7,0,0,0) };
        search.Click += async (_, _) => await SearchVoucherJournalAsync();
        _voucherJournalSearch.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await SearchVoucherJournalAsync();
        };
        var filters = new Grid();
        filters.ColumnDefinitions.Add(new ColumnDefinition());
        filters.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var range = new WrapPanel();
        range.Children.Add(new TextBlock { Text = "Beginning", VerticalAlignment = VerticalAlignment.Center });
        range.Children.Add(_voucherJournalBegin);
        range.Children.Add(new TextBlock { Text = "Ending", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
        range.Children.Add(_voucherJournalEnd);
        range.Children.Add(view);
        range.Children.Add(print);
        filters.Children.Add(range);
        var searchPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        searchPanel.Children.Add(_voucherJournalSearch);
        searchPanel.Children.Add(search);
        Grid.SetColumn(searchPanel, 1);
        filters.Children.Add(searchPanel);

        _voucherJournalGrid.AutoGenerateColumns = false;
        _voucherJournalGrid.IsReadOnly = true;
        _voucherJournalGrid.CanUserAddRows = false;
        _voucherJournalGrid.ToolTip = "Double-click a journal voucher to view its details.";
        _voucherJournalGrid.MouseDoubleClick += VoucherJournalGrid_DoubleClick;
        AddColumn("Date", "Date", 105);
        AddColumn("JV Number", "DocumentNumber", 115);
        AddColumn("Reference", "Reference", 170);
        AddColumn("Explanation", "Explanation", 1, true);
        AddColumn("Total Debit", "TotalDisplay", 135);
        AddColumn("Prepared by", "PreparedBy", 170);
        AddColumn("Status", "Status", 90);

        var grid = new Grid { Margin = new Thickness(14) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.Children.Add(filters);
        _voucherJournalSummary.Margin = new Thickness(0, 10, 0, 0);
        _voucherJournalSummary.FontWeight = FontWeights.SemiBold;
        _voucherJournalSummary.Foreground = new SolidColorBrush(Color.FromRgb(23, 50, 77));
        Grid.SetRow(_voucherJournalSummary, 1);
        grid.Children.Add(_voucherJournalSummary);
        _voucherJournalGrid.Margin = new Thickness(0, 10, 0, 0);
        Grid.SetRow(_voucherJournalGrid, 2);
        grid.Children.Add(_voucherJournalGrid);
        AccountingTabs.Items.Insert(3, new TabItem { Header = "Journal Voucher Register", Content = grid });

        void AddColumn(string header, string path, double width, bool star = false) =>
            _voucherJournalGrid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(path),
                Width = star ? new DataGridLength(width, DataGridLengthUnitType.Star) : new DataGridLength(width)
            });
    }

    private async Task RefreshVoucherJournalAsync()
    {
        var begin = DateOnly.FromDateTime(_voucherJournalBegin.SelectedDate ?? DateTime.Today);
        var end = DateOnly.FromDateTime(_voucherJournalEnd.SelectedDate ?? DateTime.Today);
        if (end < begin) throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");
        var rows = await _service.GetJournalAsync(begin, end);
        _voucherJournalGrid.ItemsSource = rows;
        _voucherJournalSummary.Text = $"{rows.Count} journal voucher(s)    Total: ₱{rows.Sum(x => x.TotalDebit):N2}";
    }

    private async Task SearchVoucherJournalAsync()
    {
        var term = _voucherJournalSearch.Text.Trim();
        if (term.Length == 0) { await RefreshVoucherJournalAsync(); return; }
        var rows = await _service.GetJournalAsync(new DateOnly(1900,1,1), DateOnly.MaxValue, term);
        _voucherJournalGrid.ItemsSource = rows.OrderByDescending(x => x.Date).ThenByDescending(x => x.DocumentNumber).ToList();
        _voucherJournalSummary.Text = $"{rows.Count} journal voucher(s) found across all dates for “{term}”    Total: ₱{rows.Sum(x => x.TotalDebit):N2}";
    }

    private async void VoucherJournalGrid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        try
        {
            if (_voucherJournalGrid.SelectedItem is not JournalEntryItem item) return;
            var detail = await _service.GetJournalEntryAsync(item.Id);
            var dialog = new JournalVoucherDetailWindow(_service,_user,_organization,detail, _user.Role == UserRole.Administrator) { Owner = this };
            if (dialog.ShowDialog() == true) await RefreshVoucherJournalAsync();
        }
        catch (Exception ex) { Error(ex); }
    }

    private async void GeneralJournalGrid_DoubleClick(object sender,MouseButtonEventArgs e)
    {
        try
        {
            if(GeneralJournalGrid.SelectedItem is not JournalTransactionLine line)return;
            if(_user.Role!=UserRole.Administrator)
            {
                var view=await _service.GetJournalEntryAsync(line.JournalId);
                new JournalVoucherDetailWindow(_service,_user,_organization,view,false){Owner=this}.ShowDialog();
                return;
            }
            var changed=false;
            if(line.SourceType=="CashCheckVoucher"&&Guid.TryParse(line.SourceId,out var cashId))
            {
                var item=(await _vouchers.GetCashVouchersAsync()).FirstOrDefault(x=>x.Id==cashId)
                    ??throw new InvalidOperationException("The connected Check Voucher could not be found.");
                changed=new VoucherDetailWindow(_vouchers,_user,item,_organization){Owner=this}.ShowDialog()==true;
            }
            else if(line.SourceType=="DepositVoucher"&&Guid.TryParse(line.SourceId,out var depositId))
            {
                var item=(await _vouchers.GetDepositsAsync()).FirstOrDefault(x=>x.Id==depositId)
                    ??throw new InvalidOperationException("The connected Deposit Voucher could not be found.");
                changed=new VoucherDetailWindow(_vouchers,_user,item,_organization){Owner=this}.ShowDialog()==true;
            }
            else if(line.SourceType=="AccountTransaction"&&Guid.TryParse(line.SourceId,out var transactionId))
            {
                var item=await _financial.GetTransactionAsync(transactionId)
                    ??throw new InvalidOperationException("The connected donor transaction could not be found.");
                if(item.Kind==TransactionKind.Reversal||item.Status!="Posted")throw new InvalidOperationException("Reversed transactions are view-only and must be corrected through a new Journal Voucher.");
                changed=new TransactionEntryWindow(_financial,_user,item,_organization){Owner=this}.ShowDialog()==true;
            }
            else
            {
                var detail=await _service.GetJournalEntryAsync(line.JournalId);
                changed=new JournalVoucherDetailWindow(_service,_user,_organization,detail,
                    _user.Role==UserRole.Administrator&&string.IsNullOrWhiteSpace(line.SourceId)){Owner=this}.ShowDialog()==true;
            }
            if(changed){await RefreshJournalAsync();await RefreshDependentAccountingViewsAsync();AccountingDataChanged.Notify();}
        }
        catch(Exception ex){Error(ex);}
    }

    private async void PrintVoucherJournal_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var begin=DateOnly.FromDateTime(_voucherJournalBegin.SelectedDate??DateTime.Today);
            var end=DateOnly.FromDateTime(_voucherJournalEnd.SelectedDate??DateTime.Today);
            var vouchers=await _service.GetJournalAsync(begin,end);
            var ids=vouchers.Select(x=>x.Id).ToHashSet();
            var lines=(await _service.GetAllJournalTransactionsAsync(begin,end)).Where(x=>ids.Contains(x.JournalId)).ToList();
            new PrintPreviewWindow(AllTransactionsJournalDocument.Create(lines,begin,end,_organization,"JOURNAL VOUCHER REGISTER"),$"Journal Voucher Register {begin:yyyy-MM-dd} to {end:yyyy-MM-dd}",landscape:true){Owner=this}.ShowDialog();
        }
        catch(Exception ex){Error(ex);}
    }
}
