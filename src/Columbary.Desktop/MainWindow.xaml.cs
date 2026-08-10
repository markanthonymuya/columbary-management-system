using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Documents;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Collections.ObjectModel;
using Microsoft.Win32;
using Columbary.Application;
using Columbary.Infrastructure;
using Domain = Columbary.Domain;

namespace Columbary.Desktop;

public partial class MainWindow : Window
{
    private readonly ICoreRecordsService _records;
    private readonly IFinancialService _financial;
    private readonly IAnnualMaintenanceRecordsService _annual;
    private readonly IVoucherService _vouchers;
    private readonly IReportService _reports;
    private readonly IBackupService _backups;
    private readonly IUserAccountService _userAccounts;
    private readonly AuthenticatedUser _user;
    private readonly string _databasePath;
    private bool _hasUnbackedChanges = true;
    private TransactionRegister? _transactionRegister;
    private IReadOnlyList<SundrySubtotal> _receiptSundries=[],_disbursementSundries=[];
    private OrganizationProfile? _organization;
    private ReportResult? _currentReport;
    private readonly TextBox _depositVoucherNumberBox=new(){Margin=new Thickness(0,4,0,11),MinHeight=32,FontSize=15,FontWeight=FontWeights.Bold,Padding=new Thickness(7,4,7,4)};
    private readonly TextBox _cashVoucherNumberBox=new(){Margin=new Thickness(0,4,0,11),MinHeight=32,FontSize=15,FontWeight=FontWeights.Bold,Padding=new Thickness(7,4,7,4)};
    private readonly ComboBox _voucherDeductionAccountCombo=new(){Margin=new Thickness(0,4,0,11),MinHeight=32,DisplayMemberPath="Display"};
    private readonly TextBox _voucherDeductionAmountBox=new(){Margin=new Thickness(0,4,0,11),MinHeight=32,Padding=new Thickness(7,4,7,4),ToolTip="Employee dues credited to Employee Salary Deductions Receivable; reduces the net check."};
    private readonly TextBox _voucherSssBox=DeductionBox("SSS employee contribution credited to 2110 SSS Contributions Payable.");
    private readonly TextBox _voucherPhilHealthBox=DeductionBox("PhilHealth employee contribution credited to 2120 PhilHealth Contributions Payable.");
    private readonly TextBox _voucherPagIbigBox=DeductionBox("Pag-IBIG employee contribution credited to 2130 Pag-IBIG Contributions Payable.");
    private readonly TextBox _voucherOtherPayableBox=DeductionBox("Other withholding credited to 2190 Other Payables. Describe the healthcare benefit or other obligation in Particulars.");
    private readonly StackPanel _payrollDeductionPanel=new(){Visibility=Visibility.Collapsed};
    private readonly TextBox _annualSearchBox=new(){Width=280,ToolTip="Search donor name or niche code"};
    private readonly TextBox _depositVoucherSearchBox=new(){Width=145,MinHeight=32,ToolTip="Search DV number, deposit type, destination, proof, or remarks"};
    private readonly Button _setBudgetButton=new(){Content="Set Budget",Background=new SolidColorBrush(Color.FromRgb(122,90,0)),Foreground=Brushes.White,Margin=new Thickness(7,3,0,3),HorizontalContentAlignment=HorizontalAlignment.Center,Visibility=Visibility.Collapsed};
    private readonly CheckBox _showDisbursementCheckNumber=new(){Content="Show check number",IsChecked=true,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0),ToolTip="Check numbers are included by default. Clear this only when a short register is needed."};
    private readonly DataGridTextColumn _voucherCheckNumberColumn=new(){Header="Check Number",Binding=new System.Windows.Data.Binding(nameof(CashVoucherEntry.CheckNumber)),Width=115};
    private readonly ObservableCollection<CheckVoucherLineEdit> _additionalVoucherLines=[];
    private readonly DataGridComboBoxColumn _additionalVoucherAccountColumn=new(){Header="Debit Account — type code",SelectedValuePath="Code",DisplayMemberPath="Display",SelectedValueBinding=new System.Windows.Data.Binding(nameof(CheckVoucherLineEdit.AccountCode)){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},EditingElementStyle=(Style)System.Windows.Application.Current.FindResource("AccountCodeEditingComboBoxStyle"),Width=285};
    private readonly DatePicker _voucherCheckDate=new(){SelectedDate=DateTime.Today,Width=135};
    private readonly DatePicker _voucherClearedDate=new(){Width=135};
    private readonly TextBlock _voucherLineTotal=new(){FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Right};
    private readonly TextBox _voucherGrossExpenseAmount=new(){IsReadOnly=true,Background=new SolidColorBrush(Color.FromRgb(238,242,245)),FontWeight=FontWeights.Bold,FontSize=16,Text="0.00"};
    private AnnualMaintenanceOverview? _annualOverview;
    private readonly Image _organizationLogoPreview=new(){Width=150,Height=90,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left};
    private readonly TextBlock _organizationLogoStatus=new(){Foreground=new SolidColorBrush(Color.FromRgb(102,118,132)),TextWrapping=TextWrapping.Wrap};
    private bool _navigationCollapsed;
    private bool _checkVoucherBrowseMode;
    private bool _depositBrowseMode;
    private bool _inurnmentBrowseMode;
    private bool _inurnmentYearLoading=true;
    private int _inurnmentYear=DateTime.Today.Year;
    private int _assignedNicheSearchVersion;
    private bool _selectingAssignedNiche;
    private string? _selectedAssignedNiche;
    private PettyCashVoucherControl? _pettyCashControl;

    public MainWindow(ICoreRecordsService records, IFinancialService financial, IAnnualMaintenanceRecordsService annual, IVoucherService vouchers, IReportService reports, IBackupService backups, IUserAccountService userAccounts, AuthenticatedUser user, string databasePath)
    {
        _records = records;
        _financial = financial;
        _annual = annual;
        _vouchers = vouchers;
        _reports = reports;
        _backups = backups;
        _userAccounts = userAccounts;
        _user = user;
        _databasePath = databasePath;
        InitializeComponent();
        InurnmentRegisterTabs.SelectionChanged+=InurnmentRegisterTabs_SelectionChanged;
        foreach(var tab in InurnmentRegisterTabs.Items.OfType<TabItem>())
            tab.PreviewMouseLeftButtonDown+=(_,_)=>SetInurnmentWorkspaceMode(true);
        ReceiptNumberSearchBox.KeyDown+=(sender,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;SearchReceiptNumber_Click(sender,new RoutedEventArgs());}};
        ReportGrid.MouseDoubleClick+=ReportGrid_DoubleClick;
        ReportGrid.ToolTip="Double-click a result row to view its supporting transaction details.";
        InurnmentYearBox.ItemsSource=Array.Empty<int>();_inurnmentYearLoading=false;
        ConfigureOrganizationLogo();
        AnnualGrid.Columns.Add(new DataGridTextColumn{Header="Notice",Binding=new System.Windows.Data.Binding(nameof(AnnualMaintenanceRow.NoticeAction)),Width=185});
        ConfigureAnnualAssessmentSearch();
        VoucherAccountCombo.DisplayMemberPath="Display";
        VoucherAccountCombo.SelectionChanged+=VoucherAccountCombo_SelectionChanged;
        if(ManageUsersButton.Parent is StackPanel administrationActions)
        {
            var manageBlocks=new Button{Content="Manage Blocks and Niches",Background=new SolidColorBrush(Color.FromRgb(46,94,135)),HorizontalContentAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,0)};
            manageBlocks.Click+=ManageBlocks_Click;administrationActions.Children.Add(manageBlocks);
            var auditTrail=new Button{Content="Audit Log",Background=new SolidColorBrush(Color.FromRgb(92,69,122)),HorizontalContentAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,0)};
            auditTrail.Click+=AuditTrail_Click;administrationActions.Children.Add(auditTrail);
        }
        InsertVoucherNumberField(DepositDatePicker,_depositVoucherNumberBox,"Pre-printed deposit voucher number *");
        InsertVoucherNumberField(VoucherDatePicker,_cashVoucherNumberBox,"Pre-printed check voucher number *");
        ConfigureSalaryDeductionFields();
        ConfigureAdditionalVoucherLines();
        ConfigureDepositActions();
        ConfigureDepositRegisterActions();
        MakeDepositFormScrollable();
        ConfigureFocusedDepositWorkspace();
        AlignCashVoucherRegisterActions();
        ConfigureFocusedCheckVoucherWorkspace();
        _pettyCashControl=new PettyCashVoucherControl(_vouchers,_records,_user);
        _pettyCashControl.WorkspaceModeChanged+=(_,_)=>UpdateWorkspaceViewToggle();
        VouchersPanel.Items.Add(new TabItem{Header="Petty Cash Voucher",Content=_pettyCashControl});
        ReceiptTransactionGrid.MouseDoubleClick+=ReceiptTransactionGrid_DoubleClick;
        if(ReceiptBeginningDate.Parent is StackPanel receiptActions){receiptActions.Children.Insert(0,new TextBlock{Text="Date Range",FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(23,50,77)),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)});foreach(var button in receiptActions.Children.OfType<Button>())if(Equals(button.Content,"Print / Save as PDF"))button.Content="Print Transactions";}
        if(CompletionDatePicker.Parent is StackPanel intermentActions){var manageInterments=new Button{Content="Manage Inurnment Records",Background=new SolidColorBrush(Color.FromRgb(46,94,135)),Foreground=Brushes.White,Margin=new Thickness(8,0,0,0)};manageInterments.Click+=ManageInterments_Click;intermentActions.Children.Add(manageInterments);}
        ComputerNameText.Text = Environment.MachineName;
        UserNameText.Text = user.DisplayName;
        UserRoleText.Text = $"{user.Role} • Local secured account";
        AdministrationButton.Visibility = user.Role == Domain.UserRole.Administrator ? Visibility.Visible : Visibility.Collapsed;
        PrintDesignerButton.Visibility = user.Role == Domain.UserRole.Administrator ? Visibility.Visible : Visibility.Collapsed;
        DatabasePathText.Text = databasePath;
        AcquiredDatePicker.SelectedDate = DateTime.Today;
        ReceiptBeginningDate.SelectedDate = DateTime.Today;
        ReceiptEndingDate.SelectedDate = DateTime.Today;
        AnnualYearBox.Text=DateTime.Today.Year.ToString();AnnualDueDate.SelectedDate=DateTime.Today.AddDays(30);
        DepositDatePicker.SelectedDate=DateTime.Today;VoucherDatePicker.SelectedDate=DateTime.Today;
        DepositRegisterBeginning.SelectedDate=DateTime.Today;DepositRegisterEnding.SelectedDate=DateTime.Today;
        VoucherRegisterBeginning.SelectedDate=DateTime.Today;VoucherRegisterEnding.SelectedDate=DateTime.Today;
        ReportTypeCombo.Items.Insert(3,new ComboBoxItem{Content="Statement of Assets, Liabilities, and Fund Equity"});
        ReportTypeCombo.Items.Insert(4,new ComboBoxItem{Content="Budget and Variance Report"});
        ReportTypeCombo.Items.Insert(5,new ComboBoxItem{Content="Full-Year 2026 Consolidated Report"});
        ConfigureBudgetReport();
        ReportTypeCombo.SelectedIndex=0;ReportBeginningDate.SelectedDate=new DateTime(DateTime.Today.Year,1,1);ReportEndingDate.SelectedDate=DateTime.Today;
        Loaded += async (_, _) => await RefreshAllAsync();
    }

    private async Task RefreshAllAsync()
    {
        await RefreshOrganizationAsync();
        await RefreshBlocksAsync();
        await RefreshDashboardAsync();
        await RefreshNichesAsync();
        await RefreshCustomersAsync();
        await RefreshNicheChoicesAsync();
        await RefreshScheduleAsync();
        await RefreshInurnmentRecordsAsync();
    }

    private async Task RefreshBlocksAsync(string? selectCode=null)
    {
        var prior=selectCode??(BlockCombo.SelectedItem as ColumbaryBlock)?.Code;
        var blocks=await _records.GetBlocksAsync();BlockCombo.ItemsSource=blocks;
        BlockCombo.SelectedItem=blocks.FirstOrDefault(x=>x.Code.Equals(prior,StringComparison.OrdinalIgnoreCase))??blocks.FirstOrDefault();
    }

    private async Task RefreshDashboardAsync()
    {
        var value = await _records.GetDashboardAsync();
        TotalNichesText.Text = value.TotalAssignable.ToString("N0");
        AvailableText.Text = value.Available.ToString("N0");
        CustomersText.Text = value.Customers.ToString("N0");
        SpacesText.Text = value.AvailableUrnSpaces.ToString("N0");
        ReservedText.Text = value.Reserved.ToString("N0");
        AcquiredText.Text = value.Acquired.ToString("N0");
        OccupiedText.Text = $"{value.Occupied:N0} / {value.Full:N0}";
        var today=DateOnly.FromDateTime(DateTime.Today);
        var through=today.AddDays(13);
        var weekly=(await _records.GetScheduledIntermentsAsync())
            .Where(x=>x.ScheduledDate<=through)
            .OrderBy(x=>x.ScheduledAt).ThenBy(x=>x.InterredName).ToList();
        WeeklyIntermentGrid.ItemsSource=weekly;
        ScheduledText.Text=weekly.Count.ToString("N0");
        WeeklyScheduleSummaryText.Text=weekly.Count==0
            ? $"No overdue or upcoming interments through {through:MMMM d, yyyy}."
            : $"{weekly.Count(x=>x.Status=="Overdue"):N0} overdue; {weekly.Count(x=>x.Status!="Overdue"):N0} scheduled through {through:MMMM d, yyyy}. Double-click an entry to open the complete schedule.";
    }

    private async void WeeklyIntermentGrid_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e)
    {
        if(WeeklyIntermentGrid.SelectedItem is not ScheduledIntermentItem selected)return;
        ShowPage("Interments");await RefreshNicheChoicesAsync();await RefreshScheduleAsync();
        if(ScheduleGrid.ItemsSource is IEnumerable<ScheduledIntermentItem> items&&items.FirstOrDefault(x=>x.Id==selected.Id) is { } target)
        {ScheduleGrid.SelectedItem=target;ScheduleGrid.ScrollIntoView(target);ScheduleGrid.Focus();}
    }

    private async Task RefreshNichesAsync()
    {
        if (BlockCombo.SelectedItem is not ColumbaryBlock block) return;
        var niches = await _records.GetNichesAsync(block.Code, NicheSearchBox.Text);
        RenderNicheMap(niches);
    }

    private void RenderNicheMap(IReadOnlyList<NicheListItem> niches)
    {
        PositionHeaderGrid.Children.Clear(); PositionHeaderGrid.ColumnDefinitions.Clear();
        NicheMapGrid.Children.Clear(); NicheMapGrid.ColumnDefinitions.Clear(); NicheMapGrid.RowDefinitions.Clear();
        for (var column = 0; column <= 50; column++)
        {
            var width = column == 0 ? 100 : 62;
            PositionHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            NicheMapGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        }
        for (var level = 1; level <= 7; level++) NicheMapGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(58) });

        for (var position = 1; position <= 50; position++)
        {
            var label = new TextBlock { Text = position.ToString("00"), FontSize = 10, Foreground = Brushes.DimGray,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(label, position); PositionHeaderGrid.Children.Add(label);
        }
        var byLocation = niches.ToDictionary(x => (x.Level, x.Position));
        var rowNames=new[]{"Lower A","Lower B","Middle A","Middle B","Middle C","Upper A","Upper B"};
        for (var visualRow = 0; visualRow < 7; visualRow++)
        {
            var level=7-visualRow;
            var levelLabel = new TextBlock { Text = rowNames[level-1], FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(23,50,77)), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(levelLabel, visualRow); NicheMapGrid.Children.Add(levelLabel);
            for (var position = 1; position <= 50; position++)
            {
                if (!byLocation.TryGetValue((level, position), out var item)) continue;
                var button = new Button
                {
                    Tag = item, Padding = new Thickness(2), Margin = new Thickness(2),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromRgb(190,200,210)),
                    Background = StatusBrush(item), Foreground = StatusForeground(item),
                    ToolTip = $"{item.NicheCode}\n{item.StatusLabel}\n{item.CustomerName ?? "No donor assigned"}\nAvailable urn spaces: {item.AvailableSpaces}"+
                              (item.HasAccountForVerification?"\nPAYMENT / OUTSTANDING BALANCE FOR FILE VERIFICATION":item.HasOutstandingDue?"\nOUTSTANDING AMOUNT DUE":"\nFULLY PAID / NO AMOUNT DUE")
                };
                var stack = new StackPanel();
                stack.Children.Add(new TextBlock { Text = item.NicheCode, FontWeight = FontWeights.SemiBold, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center });
                if (!string.IsNullOrWhiteSpace(item.CustomerName))
                    stack.Children.Add(new TextBlock { Text = ShortName(item.CustomerName), FontSize = 8, TextTrimming = TextTrimming.CharacterEllipsis, Width = 52, TextAlignment = TextAlignment.Center });
                button.Content = stack; button.Click += NicheBox_Click;
                if (_user.Role == Domain.UserRole.Administrator)
                {
                    var menu = new ContextMenu();
                    if (item.Status is Domain.NicheStatus.Available or Domain.NicheStatus.NonAssignable)
                    {
                        var action = new MenuItem { Header = item.Status == Domain.NicheStatus.Available ? "Mark Non-Assignable" : "Restore to Available", Tag = item };
                        action.Click += StructuralStatus_Click;
                        menu.Items.Add(action);
                    }
                    if (item.Status == Domain.NicheStatus.Available && string.IsNullOrWhiteSpace(item.CustomerName))
                    {
                        var deleteEmpty = new MenuItem
                        {
                            Header = "Permanently Delete Empty Niche...",
                            Tag = item,
                            Foreground = new SolidColorBrush(Color.FromRgb(163, 58, 50))
                        };
                        deleteEmpty.Click += DeleteEmptyNiche_Click;
                        menu.Items.Add(deleteEmpty);
                    }
                    if (!string.IsNullOrWhiteSpace(item.CustomerName))
                    {
                        var remove = new MenuItem
                        {
                            Header = "Remove Erroneous Niche Assignment...",
                            Tag = item,
                            Foreground = new SolidColorBrush(Color.FromRgb(163, 58, 50))
                        };
                        remove.Click += RemoveNicheAssignment_Click;
                        menu.Items.Add(remove);
                    }
                    if (menu.Items.Count > 0) button.ContextMenu = menu;
                }
                Grid.SetRow(button, visualRow); Grid.SetColumn(button, position); NicheMapGrid.Children.Add(button);
            }
        }
    }

    private static Brush StatusBrush(NicheListItem item) => item.HasAccountForVerification
        ? new SolidColorBrush(Color.FromRgb(142,68,173))
        : item.HasOutstandingDue
        ? new SolidColorBrush(Color.FromRgb(207,112,47))
        : item.Status switch
    {
        Domain.NicheStatus.Available => new SolidColorBrush(Color.FromRgb(63,176,92)),
        Domain.NicheStatus.Reserved => new SolidColorBrush(Color.FromRgb(255,243,205)),
        Domain.NicheStatus.AcquiredVacant => new SolidColorBrush(Color.FromRgb(222,235,247)),
        Domain.NicheStatus.IntermentScheduled => new SolidColorBrush(Color.FromRgb(232,222,247)),
        Domain.NicheStatus.Occupied => new SolidColorBrush(Color.FromRgb(255,224,199)),
        Domain.NicheStatus.Full => new SolidColorBrush(Color.FromRgb(246,196,190)),
        Domain.NicheStatus.NonAssignable => new SolidColorBrush(Color.FromRgb(70,76,82)),
        _ => new SolidColorBrush(Color.FromRgb(235,235,235))
    };
    private static Brush StatusForeground(NicheListItem item) =>
        item.HasAccountForVerification || item.HasOutstandingDue || item.Status is Domain.NicheStatus.NonAssignable or Domain.NicheStatus.Available
            ? Brushes.White : new SolidColorBrush(Color.FromRgb(23,50,77));
    private static string ShortName(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 1 ? name : $"{parts[0]} {parts[^1][0]}.";
    }

    private async Task RefreshCustomersAsync() =>
        CustomerGrid.ItemsSource = await _records.SearchCustomersAsync(CustomerSearchBox.Text);

    private async Task RefreshNicheChoicesAsync()
    {
        AvailableNicheCombo.ItemsSource = await _records.GetAvailableNicheCodesAsync();
    }

    private async void AssignedNicheSearchBox_TextChanged(object sender,TextChangedEventArgs e)
    {
        if(_selectingAssignedNiche)return;_selectedAssignedNiche=null;AssignedNicheMatchText.Text="";
        var text=AssignedNicheSearchBox.Text.Trim();if(text.Length<1){AssignedNichePopup.IsOpen=false;AssignedNicheSuggestions.ItemsSource=null;return;}var version=++_assignedNicheSearchVersion;
        try
        {
            var matches=(await _records.SearchCustomersAsync(text)).Where(x=>!string.IsNullOrWhiteSpace(x.NicheCode)).Take(20)
                .Select(x=>new AssignedNicheChoice(x.NicheCode!,x.FullName,$"{x.NicheCode} — {x.FullName}")).ToList();
            if(version!=_assignedNicheSearchVersion||!string.Equals(AssignedNicheSearchBox.Text.Trim(),text,StringComparison.Ordinal))return;
            AssignedNicheSuggestions.ItemsSource=matches;AssignedNicheSuggestions.SelectedIndex=-1;AssignedNichePopup.IsOpen=matches.Count>0;
        }catch(Exception ex){ShowError(ex);}
    }

    private void AssignedNicheSearchBox_KeyDown(object sender,System.Windows.Input.KeyEventArgs e)
    {
        if(!AssignedNichePopup.IsOpen)return;
        if(e.Key==System.Windows.Input.Key.Down){AssignedNicheSuggestions.SelectedIndex=Math.Min(AssignedNicheSuggestions.Items.Count-1,AssignedNicheSuggestions.SelectedIndex+1);AssignedNicheSuggestions.ScrollIntoView(AssignedNicheSuggestions.SelectedItem);e.Handled=true;}
        else if(e.Key==System.Windows.Input.Key.Up){AssignedNicheSuggestions.SelectedIndex=Math.Max(0,AssignedNicheSuggestions.SelectedIndex-1);AssignedNicheSuggestions.ScrollIntoView(AssignedNicheSuggestions.SelectedItem);e.Handled=true;}
        else if(e.Key==System.Windows.Input.Key.Enter&&AssignedNicheSuggestions.SelectedItem is AssignedNicheChoice choice){SelectAssignedNiche(choice);e.Handled=true;}
    }
    private void AssignedNicheSuggestion_Click(object sender,System.Windows.Input.MouseButtonEventArgs e){if(AssignedNicheSuggestions.SelectedItem is AssignedNicheChoice choice)SelectAssignedNiche(choice);}
    private void SelectAssignedNiche(AssignedNicheChoice choice)
    {
        _selectedAssignedNiche=choice.NicheCode;AssignedNichePopup.IsOpen=false;_selectingAssignedNiche=true;AssignedNicheSearchBox.Text=choice.NicheCode;AssignedNicheSearchBox.CaretIndex=AssignedNicheSearchBox.Text.Length;_selectingAssignedNiche=false;AssignedNicheMatchText.Text=$"Selected: {choice.DonorName} — niche {choice.NicheCode}";
    }
    private void SetAssignedNiche(string nicheCode)=>SelectAssignedNiche(new(nicheCode,"Assigned donor",nicheCode));
    private async Task<string> ResolveAssignedNicheAsync()
    {
        if(!string.IsNullOrWhiteSpace(_selectedAssignedNiche))return _selectedAssignedNiche;
        var text=AssignedNicheSearchBox.Text.Trim();var codes=await _records.GetAssignedNicheCodesAsync();var exact=codes.FirstOrDefault(x=>x.Equals(text,StringComparison.OrdinalIgnoreCase));if(exact is not null)return exact;
        var donors=(await _records.SearchCustomersAsync(text)).Where(x=>!string.IsNullOrWhiteSpace(x.NicheCode)).ToList();var donor=donors.FirstOrDefault(x=>x.FullName.Equals(text,StringComparison.OrdinalIgnoreCase));
        if(donor?.NicheCode is not null)return donor.NicheCode;throw new InvalidOperationException("Select the assigned donor or niche from the suggestion list.");
    }
    private sealed record AssignedNicheChoice(string NicheCode,string DonorName,string Display);

    private async Task RefreshScheduleAsync()
    {
        var schedules = await _records.GetScheduledIntermentsAsync();
        ScheduleGrid.ItemsSource = schedules;
        SelectNearestSchedule(schedules);
    }

    private async Task RefreshInurnmentRecordsAsync()
    {
        var search=InurnmentRecordSearchBox.Text.Trim();
        var allRows=await _records.GetIntermentRecordsAsync(search);
        if(string.IsNullOrWhiteSpace(search))
        {
            var availableYears=allRows.SelectMany(x=>new[]{x.IntermentDate?.Year,x.ScheduledDate?.Year})
                .Where(x=>x.HasValue).Select(x=>x!.Value).Distinct().OrderByDescending(x=>x).ToList();
            _inurnmentYearLoading=true;InurnmentYearBox.ItemsSource=availableYears;
            if(availableYears.Count>0&&!availableYears.Contains(_inurnmentYear))_inurnmentYear=availableYears[0];
            InurnmentYearBox.SelectedItem=availableYears.Contains(_inurnmentYear)?_inurnmentYear:null;_inurnmentYearLoading=false;
        }
        IEnumerable<IntermentRecordItem> rows=allRows;
        if(string.IsNullOrWhiteSpace(search))
            rows=rows.Where(x=>x.IntermentDate?.Year==_inurnmentYear||(x.IntermentDate is null&&x.ScheduledDate?.Year==_inurnmentYear));
        var ordered=rows.Where(x=>x.IntermentDate is null).OrderBy(x=>x.ScheduledDate??DateOnly.MaxValue).ThenBy(x=>x.ScheduledTime??TimeOnly.MaxValue).ThenBy(x=>x.InterredName)
            .Concat(rows.Where(x=>x.IntermentDate is not null).OrderByDescending(x=>x.IntermentDate).ThenByDescending(x=>x.ScheduledDate).ThenBy(x=>x.InterredName)).ToList();
        InurnmentRecordsGrid.ItemsSource=ordered;
        InurnmentRecordSummaryText.Text=string.IsNullOrWhiteSpace(search)
            ? $"{ordered.Count:N0} record(s) for {_inurnmentYear}. Pending schedules appear first."
            : $"{ordered.Count:N0} matching record(s) across all years.";
    }

    private async void SearchInurnmentRecords_Click(object sender,RoutedEventArgs e)
    {
        try{await RefreshInurnmentRecordsAsync();InurnmentRegisterTabs.SelectedIndex=1;}catch(Exception ex){ShowError(ex);}
    }

    private async void InurnmentRecordSearchBox_KeyDown(object sender,System.Windows.Input.KeyEventArgs e)
    {
        if(e.Key!=System.Windows.Input.Key.Enter)return;e.Handled=true;await RefreshInurnmentRecordsAsync();
    }

    private async void InurnmentYearChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_inurnmentYearLoading||InurnmentYearBox.SelectedItem is not int year)return;
        _inurnmentYear=year;InurnmentRecordSearchBox.Clear();await RefreshInurnmentRecordsAsync();
    }

    private void PreviousInurnmentYear_Click(object sender,RoutedEventArgs e)=>SelectAdjacentInurnmentYear(1);
    private void NextInurnmentYear_Click(object sender,RoutedEventArgs e)=>SelectAdjacentInurnmentYear(-1);
    private void SelectAdjacentInurnmentYear(int offset)
    {
        var years=InurnmentYearBox.Items.Cast<int>().ToList();var current=years.IndexOf(_inurnmentYear);
        var target=current+offset;if(target>=0&&target<years.Count)InurnmentYearBox.SelectedItem=years[target];
    }

    private async void InurnmentRecordsGrid_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            if(InurnmentRecordsGrid.SelectedItem is not IntermentRecordItem)return;
            var window=new IntermentRecordsWindow(_records,_user,InurnmentRecordSearchBox.Text){Owner=this};window.ShowDialog();
            if(window.RecordsChanged){_hasUnbackedChanges=true;await RefreshScheduleAsync();await RefreshInurnmentRecordsAsync();await RefreshDashboardAsync();}
        }
        catch(Exception ex){ShowError(ex);}
    }

    private void SetInurnmentWorkspaceMode(bool browse)
    {
        _inurnmentBrowseMode=browse;
        if(_inurnmentBrowseMode){InurnmentEntryColumn.Width=new GridLength(0);InurnmentGutterColumn.Width=new GridLength(0);InurnmentEntryPane.Visibility=Visibility.Collapsed;}
        else{InurnmentEntryColumn.Width=new GridLength(400);InurnmentGutterColumn.Width=new GridLength(25);InurnmentRegisterColumn.Width=new GridLength(1,GridUnitType.Star);InurnmentEntryPane.Visibility=Visibility.Visible;}
        UpdateWorkspaceViewToggle();
    }

    private void WorkspaceViewToggle_Click(object sender,RoutedEventArgs e)
    {
        if(IntermentsPanel.Visibility==Visibility.Visible)SetInurnmentWorkspaceMode(!_inurnmentBrowseMode);
        else if(VouchersPanel.Visibility==Visibility.Visible)switch(VouchersPanel.SelectedIndex)
        {
            case 0:SetDepositWorkspaceMode(!_depositBrowseMode);break;
            case 1:SetCheckVoucherWorkspaceMode(!_checkVoucherBrowseMode);break;
            case 2:_pettyCashControl?.ToggleWorkspaceMode();UpdateWorkspaceViewToggle();break;
        }
    }

    private async void PrepareVoucher_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(sender is not FrameworkElement{Tag:VoucherEntryMode mode})return;
            _organization??=await _records.GetOrganizationAsync();
            var window=new VoucherEntryModal(_vouchers,_user,_organization,mode){Owner=this};window.ShowDialog();
            if(window.Saved){_hasUnbackedChanges=true;await RefreshVouchersAsync();}
        }
        catch(Exception ex){ShowError(ex);}
    }

    private void VouchersPanel_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(ReferenceEquals(e.Source,VouchersPanel))UpdateWorkspaceViewToggle();
    }

    private void InurnmentRegisterTabs_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(!ReferenceEquals(e.Source,InurnmentRegisterTabs))return;
        SetInurnmentWorkspaceMode(true);
    }

    private void UpdateWorkspaceViewToggle()
    {
        bool? browse=null;
        if(IntermentsPanel.Visibility==Visibility.Visible)browse=_inurnmentBrowseMode;
        else if(VouchersPanel.Visibility==Visibility.Visible)browse=null;
        WorkspaceViewToggle.Visibility=browse is null?Visibility.Collapsed:Visibility.Visible;
        if(browse is null)return;
        WorkspaceViewToggle.Content=browse.Value?"Add New Entry":"Expand Register";
        WorkspaceViewToggle.Background=new SolidColorBrush(browse.Value?Color.FromRgb(38,115,77):Color.FromRgb(79,100,117));
    }

    private void SelectNearestSchedule(IReadOnlyList<ScheduledIntermentItem> schedules)
    {
        var nearest = schedules.FirstOrDefault(x=>x.Status=="Overdue") ?? schedules.FirstOrDefault();
        if (nearest is null) return;
        ScheduleGrid.SelectedItem = nearest;
        ScheduleGrid.ScrollIntoView(nearest);
    }

    private async void ScheduledDashboard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        ShowPage("Interments");
        await RefreshNicheChoicesAsync();
        await RefreshScheduleAsync();
        ScheduleGrid.Focus();
        StatusText.Text = ScheduleGrid.SelectedItem is ScheduledIntermentItem nearest
            ? $"{nearest.Status} interment: {nearest.InterredName}, {nearest.NicheCode}, {nearest.ScheduledDate:MMMM d, yyyy}{(nearest.ScheduledTime is null?"":$" at {nearest.ScheduledTime:h:mm tt}")}."
            : "There are no pending interment schedules.";
    }

    private async void Navigate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string page }) return;
        HighlightNavigation(page);
        if (page == "PrintDesigner")
        {
            if (_user.Role != Domain.UserRole.Administrator) return;
            new PrintDesignerWindow(_user, _organization ?? await _records.GetOrganizationAsync()) { Owner = this }.ShowDialog();
            return;
        }
        if (page == "Accounting")
        {
            var accounting=new AccountingService(_databasePath);await accounting.EnsureReadyAsync();
            new AccountingWindow(accounting,_financial,_vouchers,_user,_organization??await _records.GetOrganizationAsync()){Owner=this}.ShowDialog();
            AccountingDataChanged.Notify();
            await RefreshVouchersAsync();
            if(ReportsPanel.Visibility==Visibility.Visible)await GenerateReportAsync();
            _hasUnbackedChanges=true;
            return;
        }
        if (page == "Historical")
        {
            var accounting=new AccountingService(_databasePath);
            await accounting.EnsureReadyAsync();
            new HistoricalRecordsWindow(new HistoricalRecordsService(_databasePath),accounting,_records,_user){Owner=this}.ShowDialog();
            _hasUnbackedChanges=true;
            return;
        }
        ShowPage(page);
        if (page == "Dashboard") await RefreshDashboardAsync();
        if (page == "Niche Map") await RefreshNichesAsync();
        if (page == "Customers") { await RefreshCustomersAsync(); await RefreshNicheChoicesAsync(); }
        if (page == "Interments") { await RefreshNicheChoicesAsync(); await RefreshScheduleAsync(); await RefreshInurnmentRecordsAsync(); }
        if (page == "Receipts") await RefreshTransactionRegisterAsync();
        if (page == "Administration") await RefreshOrganizationAsync();
        if (page == "Annual") await RefreshAnnualAsync();
        if (page == "Vouchers") await RefreshVouchersAsync();
        if (page == "Reports") { try{await GenerateReportAsync();}catch(Exception ex){ShowError(ex);} }
    }

    private void ManageUsers_Click(object sender,RoutedEventArgs e)
    {
        if(_user.Role!=Domain.UserRole.Administrator){MessageBox.Show("Only an administrator may manage users.");return;}
        new UserManagementWindow(_userAccounts,_user){Owner=this}.ShowDialog();
        _hasUnbackedChanges=true;
    }

    private async void ManageBlocks_Click(object sender,RoutedEventArgs e)
    {
        if(_user.Role!=Domain.UserRole.Administrator){MessageBox.Show("Only an administrator may manage blocks and niches.");return;}
        var window=new BlockManagementWindow(_records,_user){Owner=this};window.ShowDialog();
        _hasUnbackedChanges|=window.RecordsChanged;await RefreshBlocksAsync(window.SelectedBlockCode);await RefreshNichesAsync();await RefreshDashboardAsync();await RefreshNicheChoicesAsync();
    }

    private void AuditTrail_Click(object sender,RoutedEventArgs e)
    {
        if(_user.Role!=Domain.UserRole.Administrator){MessageBox.Show("Only an administrator may view the audit trail.");return;}
        new AuditTrailWindow(new AuditTrailService(_databasePath),_user){Owner=this}.ShowDialog();
    }

    private void ShowPage(string page)
    {
        DashboardPanel.Visibility = page == "Dashboard" ? Visibility.Visible : Visibility.Collapsed;
        NichePanel.Visibility = page == "Niche Map" ? Visibility.Visible : Visibility.Collapsed;
        CustomersPanel.Visibility = page == "Customers" ? Visibility.Visible : Visibility.Collapsed;
        IntermentsPanel.Visibility = page == "Interments" ? Visibility.Visible : Visibility.Collapsed;
        ReceiptsPanel.Visibility = page == "Receipts" ? Visibility.Visible : Visibility.Collapsed;
        AdministrationPanel.Visibility = page == "Administration" ? Visibility.Visible : Visibility.Collapsed;
        AnnualPanel.Visibility = page == "Annual" ? Visibility.Visible : Visibility.Collapsed;
        VouchersPanel.Visibility = page == "Vouchers" ? Visibility.Visible : Visibility.Collapsed;
        ReportsPanel.Visibility = page == "Reports" ? Visibility.Visible : Visibility.Collapsed;
        BackupPanel.Visibility = page == "Backup" ? Visibility.Visible : Visibility.Collapsed;
        ComingPanel.Visibility = page == "Coming" ? Visibility.Visible : Visibility.Collapsed;
        UpdateWorkspaceViewToggle();
    }

    private void ToggleNavigation_Click(object sender,RoutedEventArgs e)
    {
        SetNavigationCollapsed(!_navigationCollapsed);
    }

    private void SetNavigationCollapsed(bool collapsed)
    {
        _navigationCollapsed=collapsed;
        NavigationColumn.Width=new GridLength(_navigationCollapsed?72:245);
        NavigationToggleButton.Content="☰";
        foreach(var button in VisualChildren<Button>(NavigationSidebar).Where(x=>x.Tag is string))
        {
            var full=button.Tag?.ToString() switch
            {
                "Dashboard"=>"Dashboard","Niche Map"=>"Niche Map","Customers"=>"Donors","Interments"=>"Inurnments",
                "Receipts"=>"Receipts & Accounts","Annual"=>"Annual Maintenance","Vouchers"=>"Deposits & Vouchers",
                "Accounting"=>"Accounting","Reports"=>"Reports","PrintDesigner"=>"Print Designer",
                "Backup"=>"Backup & Continuity","Administration"=>"Administration",_=>button.Tag?.ToString()??""
            };
            button.ToolTip=full;
            button.Content=_navigationCollapsed?NavigationAbbreviation(full):full;
            button.HorizontalContentAlignment=_navigationCollapsed?HorizontalAlignment.Center:HorizontalAlignment.Left;
        }
        StatusText.Text=_navigationCollapsed?"Navigation collapsed. Hover over an icon for its page name.":"Navigation expanded.";
    }

    private static string NavigationAbbreviation(string text)=>text switch
    {
        "Dashboard"=>"⌂","Niche Map"=>"▦","Donors"=>"D","Inurnments"=>"I","Receipts & Accounts"=>"R",
        "Annual Maintenance"=>"A","Deposits & Vouchers"=>"V","Accounting"=>"₱","Reports"=>"▤",
        "Print Designer"=>"P","Backup & Continuity"=>"B","Administration"=>"⚙",_=>"•"
    };

    private void HighlightNavigation(string page)
    {
        foreach(var button in VisualChildren<Button>(NavigationSidebar).Where(x=>x.Tag is string))
            button.Background=new SolidColorBrush(button.Tag?.ToString()==page?Color.FromRgb(61,113,154):Colors.Transparent);
    }

    private static IEnumerable<T> VisualChildren<T>(DependencyObject parent) where T:DependencyObject
    {
        for(var index=0;index<VisualTreeHelper.GetChildrenCount(parent);index++)
        {
            var child=VisualTreeHelper.GetChild(parent,index);
            if(child is T match)yield return match;
            foreach(var descendant in VisualChildren<T>(child))yield return descendant;
        }
    }

    private async void CustomerGrid_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (CustomerGrid.SelectedItem is not CustomerListItem customer || string.IsNullOrWhiteSpace(customer.NicheCode)) return;
        var profile=await _records.GetNicheProfileAsync(customer.NicheCode);
        var window=new NicheProfileWindow(profile,_records,_financial,_user){Owner=this};
        if(window.ShowDialog()==true&&window.RequestedIntermentNiche is { } niche)
        {
            ShowPage("Interments");
            await RefreshNicheChoicesAsync();
            await RefreshScheduleAsync();
            SetAssignedNiche(niche);
            InterredNameBox.Focus();
            StatusText.Text=$"Record an interment for niche {niche}.";
        }
        await RefreshCustomersAsync();
    }

    private async Task RefreshTransactionRegisterAsync()
    {
        var beginning=ReceiptBeginningDate.SelectedDate is {} begin?DateOnly.FromDateTime(begin):DateOnly.FromDateTime(DateTime.Today);
        var ending=ReceiptEndingDate.SelectedDate is {} end?DateOnly.FromDateTime(end):beginning;
        _transactionRegister=await _financial.GetTransactionsAsync(beginning,ending);
        _receiptSundries=await _financial.GetReceiptSundriesAsync(beginning,ending);
        _transactionRegister=_transactionRegister with{Items=_transactionRegister.Items.Where(x=>x.Kind!=Domain.TransactionKind.Reversal&&(x.Status=="Posted"||x.Status=="Cancelled")).ToList()};
        ReceiptTransactionGrid.ItemsSource=_transactionRegister.Items;
        RegisterTotalReceiptsText.Text=Money(_transactionRegister.TotalReceipts);RegisterPaymentsText.Text=Money(_transactionRegister.Payments);RegisterDonationsText.Text=Money(_transactionRegister.Donations);RegisterAdvancesText.Text=Money(_transactionRegister.CustomerAdvances);
    }

    private async void OpenReceiptEntry_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            _organization??=await _records.GetOrganizationAsync();
            var window=new ReceiptEntryWindow(_financial,_records,_user,_organization){Owner=this};
            window.ShowDialog();
            if(window.HasChanges){_hasUnbackedChanges=true;await RefreshTransactionRegisterAsync();await RefreshDashboardAsync();}
        }
        catch(Exception ex){ShowError(ex);}
    }

    private async void ViewTransactions_Click(object sender,RoutedEventArgs e){try{await RefreshTransactionRegisterAsync();}catch(Exception ex){ShowError(ex);}}
    private async void SearchReceiptNumber_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var search=ReceiptNumberSearchBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(search))
            {
                await RefreshTransactionRegisterAsync();
                StatusText.Text="Showing all receipt transactions in the selected date range.";
                return;
            }
            if (search.All(char.IsDigit) && long.TryParse(search,out var sequence))
                search=Domain.DocumentNumber.Format(Domain.DocumentType.AcknowledgementReceipt,sequence);
            var allReceipts=await _financial.GetTransactionsAsync(new DateOnly(1900,1,1),new DateOnly(9999,12,31));
            var matches=allReceipts.Items
                .Where(x=>x.Kind!=Domain.TransactionKind.Reversal&&(x.Status=="Posted"||x.Status=="Cancelled"))
                .Where(x=>x.ReceiptNumber?.Contains(search,StringComparison.OrdinalIgnoreCase)==true)
                .ToList();
            ReceiptTransactionGrid.ItemsSource=matches;
            if(matches.Count>0)
            {
                ReceiptBeginningDate.SelectedDate=matches.Min(x=>x.Date).ToDateTime(TimeOnly.MinValue);
                ReceiptEndingDate.SelectedDate=matches.Max(x=>x.Date).ToDateTime(TimeOnly.MinValue);
            }
            StatusText.Text=matches.Count==0
                ? $"No posted receipt matching {search} was found in any date."
                : $"Found {matches.Count} posted receipt transaction line(s) matching {search} across all dates.";
        }
        catch(Exception ex){ShowError(ex);}
    }
    private void PrintTransactions_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(_transactionRegister is null)return;
            var document=TransactionRegisterDocument.Create(_transactionRegister,_organization??throw new InvalidOperationException("Organization information is unavailable."),_receiptSundries);
            new PrintPreviewWindow(document,"Receipts Register",landscape:true){Owner=this}.ShowDialog();
        }
        catch(Exception ex){ShowError(ex);}
    }

    private static string Money(decimal value)=>value.ToString("₱#,##0.00");
    private static long VoucherSequence(string? value){try{return string.IsNullOrWhiteSpace(value)?long.MaxValue:Domain.DocumentNumber.ParseSequence(value);}catch{return long.MaxValue;}}
    private async Task RefreshOrganizationAsync()
    {
        _organization=await _records.GetOrganizationAsync();if(string.IsNullOrWhiteSpace(_organization.PreparedBy))_organization=_organization with{PreparedBy=_user.DisplayName};OrganizationHeaderText.Text=_organization.Name;OrganizationContactHeaderText.Text=string.Join(" • ",new[]{_organization.Address,_organization.PhoneNumber}.Where(x=>!string.IsNullOrWhiteSpace(x)));ShowOrganizationLogo(_organization.LogoBase64);
        OrganizationNameBox.Text=_organization.Name;OrganizationAddressBox.Text=_organization.Address;OrganizationPhoneBox.Text=_organization.PhoneNumber;PreparedByBox.Text=_organization.PreparedBy;CheckedByBox.Text=_organization.CheckedBy;ApprovedByBox.Text=_organization.ApprovedBy;
        SaveOrganizationButton.IsEnabled=_user.Role==Domain.UserRole.Administrator;
        SaveOrganizationButton.ToolTip=SaveOrganizationButton.IsEnabled?"Save organization identity.":"Only an administrator may edit organization information.";
    }

    private async void SaveOrganization_Click(object sender,RoutedEventArgs e)
    {
        try{await _records.UpdateOrganizationSignatoriesAsync(OrganizationNameBox.Text,OrganizationAddressBox.Text,OrganizationPhoneBox.Text,PreparedByBox.Text,CheckedByBox.Text,ApprovedByBox.Text,_user);_hasUnbackedChanges=true;await RefreshOrganizationAsync();StatusText.Text="Organization information and document signatories updated.";}
        catch(Exception ex){ShowError(ex);}
    }
    private void ConfigureOrganizationLogo()
    {
        if(OrganizationPhoneBox.Parent is not StackPanel panel)return;var index=panel.Children.IndexOf(OrganizationPhoneBox)+1;
        var section=new StackPanel{Margin=new Thickness(0,8,0,8)};
        section.Children.Add(new TextBlock{Text="Organization logo",FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(23,50,77))});
        section.Children.Add(_organizationLogoPreview);section.Children.Add(_organizationLogoStatus);
        var upload=new Button{Content="Upload / Replace Logo",Background=new SolidColorBrush(Color.FromRgb(79,100,117)),Foreground=Brushes.White,HorizontalContentAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,7,0,0),IsEnabled=_user.Role==Domain.UserRole.Administrator};
        upload.Click+=UploadOrganizationLogo_Click;section.Children.Add(upload);panel.Children.Insert(index,section);
    }
    private async void UploadOrganizationLogo_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var picker=new OpenFileDialog{Title="Select organization logo",Filter="Image files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"};
            if(picker.ShowDialog()!=true)return;var bytes=await File.ReadAllBytesAsync(picker.FileName);if(bytes.Length>2_000_000)throw new InvalidOperationException("Select a logo image smaller than 2 MB.");
            var base64=Convert.ToBase64String(bytes);await _records.UpdateOrganizationLogoAsync(base64,_user);_hasUnbackedChanges=true;await RefreshOrganizationAsync();StatusText.Text="Organization logo uploaded and stored in the database backup.";
        }catch(Exception ex){ShowError(ex);}
    }
    private void ShowOrganizationLogo(string? base64)
    {
        try
        {
            if(string.IsNullOrWhiteSpace(base64)){_organizationLogoPreview.Source=null;_organizationLogoStatus.Text="No organization logo uploaded.";return;}
            var bytes=Convert.FromBase64String(base64);using var stream=new MemoryStream(bytes);var image=new System.Windows.Media.Imaging.BitmapImage();image.BeginInit();image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();_organizationLogoPreview.Source=image;_organizationLogoStatus.Text="Logo stored with the application database and backups.";
        }catch{_organizationLogoPreview.Source=null;_organizationLogoStatus.Text="The stored logo could not be displayed. Upload a replacement image.";}
    }

    private async Task RefreshAnnualAsync()
    {
        if(!int.TryParse(AnnualYearBox.Text,out var year))year=DateTime.Today.Year;
        _annualOverview=await _annual.GetOverviewAsync(year);ApplyAnnualFilter();
        if(_annualOverview.Rate is {} rate)AnnualRateBox.Text=rate.ToString("0.00");if(_annualOverview.DueDate is {} due)AnnualDueDate.SelectedDate=due.ToDateTime(TimeOnly.MinValue);
    }
    private async void AnnualPaidVisibilityChanged(object sender,RoutedEventArgs e){try{await RefreshAnnualAsync();}catch(Exception ex){ShowError(ex);}}
    private void ConfigureAnnualAssessmentSearch()
    {
        AnnualGrid.MouseDoubleClick+=AnnualGrid_DoubleClick;
        if(!AnnualGrid.Columns.Any(x=>Equals(x.Header,"Email notice")))AnnualGrid.Columns.Add(new DataGridTextColumn{Header="Email notice",Binding=new System.Windows.Data.Binding(nameof(AnnualMaintenanceRow.NoticeAction)),Width=205});
        if(AnnualGrid.Parent is not Grid host)return;
        host.RowDefinitions.Insert(1,new RowDefinition{Height=GridLength.Auto});Grid.SetRow(AnnualGrid,2);
        var searchPanel=new WrapPanel{Margin=new Thickness(0,0,0,9)};
        searchPanel.Children.Add(new TextBlock{Text="Search unpaid assessments",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});
        searchPanel.Children.Add(_annualSearchBox);
        var searchButton=new Button{Content="Search",Background=new SolidColorBrush(Color.FromRgb(46,94,135)),Foreground=Brushes.White,Margin=new Thickness(8,3,0,3)};
        searchButton.Click+=AnnualSearch_Click;searchPanel.Children.Add(searchButton);
        searchPanel.Children.Add(new TextBlock{Text="Double-click a result to record payment or donation.",VerticalAlignment=VerticalAlignment.Center,Foreground=new SolidColorBrush(Color.FromRgb(102,118,132)),Margin=new Thickness(12,0,0,0)});
        Grid.SetRow(searchPanel,1);host.Children.Add(searchPanel);
    }
    private void ApplyAnnualFilter()
    {
        if(_annualOverview is null)return;var showPaid=NotifyAdvancePayersCheck.IsChecked==true;IEnumerable<AnnualMaintenanceRow> displayed=showPaid?_annualOverview.AllRows??_annualOverview.Rows:_annualOverview.Rows;var search=_annualSearchBox.Text.Trim();
        if(search.Length>0)displayed=displayed.Where(x=>x.CustomerName.Contains(search,StringComparison.OrdinalIgnoreCase)||x.NicheCode.Contains(search,StringComparison.OrdinalIgnoreCase));
        var rows=displayed.ToList();AnnualGrid.ItemsSource=rows;var paid=(_annualOverview.AllRows??_annualOverview.Rows).Count(x=>!x.HasBalance);
        AnnualSummaryText.Text=$"{_annualOverview.Rows.Count:N0} unpaid assessments • Total for collection: {Money(_annualOverview.TotalOutstanding)}"+(showPaid?$" • {paid:N0} fully paid shown in green":"")+(search.Length>0?$" • {rows.Count:N0} search result(s)":"");
    }
    private void AnnualSearch_Click(object sender,RoutedEventArgs e)=>ApplyAnnualFilter();
    private async void AnnualGrid_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            if(AnnualGrid.SelectedItem is not AnnualMaintenanceRow row)return;
            var entry=new TransactionEntryWindow(_financial,_user,row.NicheCode,Domain.TransactionKind.Payment,_organization,_records){Owner=this};
            var saved=entry.ShowDialog()==true;if(saved||entry.ProfileChanged){_hasUnbackedChanges=true;await RefreshAnnualAsync();}
        }catch(Exception ex){ShowError(ex);}
    }

    private async void SetAnnualRate_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(!int.TryParse(AnnualYearBox.Text,out var year))throw new InvalidOperationException("Enter a valid coverage year.");
            if(!decimal.TryParse(AnnualRateBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var rate))throw new InvalidOperationException("Enter a valid annual rate.");
            var due=AnnualDueDate.SelectedDate is {} date?DateOnly.FromDateTime(date):throw new InvalidOperationException("Select a due date.");
            await _annual.SetRateAndAssessAsync(year,rate,due,_user);_hasUnbackedChanges=true;await RefreshAnnualAsync();
            MessageBox.Show("The annual rate and assessments were updated. Review the list and use Open Email Reminder for donors you wish to notify.","Annual maintenance updated",MessageBoxButton.OK,MessageBoxImage.Information);
        }catch(Exception ex){ShowError(ex);}
    }

    private async void RecordAdvance_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(AnnualGrid.SelectedItem is not AnnualMaintenanceRow row)throw new InvalidOperationException("Select a donor assessment first.");
            var yearText=Microsoft.VisualBasic.Interaction.InputBox($"Coverage year for the advance payment by {row.CustomerName}:","Advance coverage year",(row.CoverageYear+1).ToString());if(string.IsNullOrWhiteSpace(yearText))return;if(!int.TryParse(yearText,out var coverageYear))throw new InvalidOperationException("Enter a valid coverage year.");
            var amountText=Microsoft.VisualBasic.Interaction.InputBox($"Advance amount for {row.CustomerName}, coverage year {coverageYear}:","Record advance payment",row.StandardRate.ToString("0.00"));if(string.IsNullOrWhiteSpace(amountText))return;
            if(!decimal.TryParse(amountText,NumberStyles.Number,CultureInfo.CurrentCulture,out var amount))throw new InvalidOperationException("Enter a valid amount.");
            var suggested=await _financial.SuggestNextReceiptNumberAsync();var receipt=Microsoft.VisualBasic.Interaction.InputBox("Enter the actual five-digit physical receipt number:","Advance payment receipt",suggested);if(string.IsNullOrWhiteSpace(receipt))return;
            await _annual.RecordAdvancePaymentAsync(row.NicheCode,coverageYear,amount,receipt,_user);_hasUnbackedChanges=true;await RefreshAnnualAsync();
        }catch(Exception ex){ShowError(ex);}
    }

    private async void AnnualEmail_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(AnnualGrid.SelectedItem is not AnnualMaintenanceRow row)throw new InvalidOperationException("Select a donor first.");
            if(!row.HasCompletedInurnment)throw new InvalidOperationException("No annual-maintenance email will be prepared because this niche is reservation-only and has no completed inurnment record.");
            if(string.IsNullOrWhiteSpace(row.Email))throw new InvalidOperationException("This donor has no email address in the profile.");
            if(row.Balance<=0&&NotifyAdvancePayersCheck.IsChecked!=true)throw new InvalidOperationException("This donor is fully paid. Select 'Show fully paid accounts for thank-you notices' first.");
            var organizationProfile=_organization??await _records.GetOrganizationAsync();var organization=organizationProfile.Name;string subject;string body;
            if(row.Balance>0)
            {
                var overview=await _annual.GetOverviewAsync(row.CoverageYear);var invoiceDate=DateOnly.FromDateTime(DateTime.Today);var dueDate=overview.DueDate??invoiceDate.AddDays(30);
                var invoice=await _financial.GetOrCreateAnnualMaintenanceInvoiceAsync(row.NicheCode,row.CoverageYear,invoiceDate,dueDate,row.Balance,_user);_hasUnbackedChanges=true;
                var message=InvoiceEmailTemplate.Create(invoice,organizationProfile,_user.DisplayName,row.AssessedAmount,Math.Max(0,row.AssessedAmount-row.Balance));subject=message.Subject;body=message.Body;
            }
            else
            {
                subject=$"Thank You for Your Annual Maintenance Payment – {row.CoverageYear} – {organization}";
                body=new StringBuilder().AppendLine(DateTime.Today.ToString("MMMM d, yyyy")).AppendLine().AppendLine($"Dear Mr./Ms. {row.CustomerName},").AppendLine().AppendLine($"Our records show that the annual maintenance fee for niche {Domain.NicheCode.Describe(row.NicheCode)} is fully paid for {row.CoverageYear}. Thank you for your payment and continued support.").AppendLine().AppendLine("Thank you,").AppendLine(_user.DisplayName).AppendLine(organization).ToString();
            }
            var uri=$"mailto:{Uri.EscapeDataString(row.Email)}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});
        }catch(Exception ex){ShowError(ex);}
    }

    private async Task RefreshVouchersAsync()
    {
        var depositBegin=DateOnly.FromDateTime(DepositRegisterBeginning.SelectedDate??DateTime.Today);var depositEnd=DateOnly.FromDateTime(DepositRegisterEnding.SelectedDate??DateTime.Today);
        var voucherBegin=DateOnly.FromDateTime(VoucherRegisterBeginning.SelectedDate??DateTime.Today);var voucherEnd=DateOnly.FromDateTime(VoucherRegisterEnding.SelectedDate??DateTime.Today);
        if(depositEnd<depositBegin||voucherEnd<voucherBegin)throw new InvalidOperationException("Ending date cannot be earlier than beginning date.");
        DepositGrid.ItemsSource=await _vouchers.GetDepositsAsync(depositBegin,depositEnd);
        if(!DepositGrid.Columns.Any(x=>Equals(x.Header,"Status")))DepositGrid.Columns.Insert(Math.Min(2,DepositGrid.Columns.Count),new DataGridTextColumn{Header="Status",Binding=new System.Windows.Data.Binding(nameof(DepositEntry.Status)),Width=90});
        var voucherRows=await _vouchers.GetCashVouchersAsync(voucherBegin,voucherEnd,null);VoucherGrid.ItemsSource=voucherRows.OrderBy(x=>VoucherSequence(x.DocumentNumber)).ThenBy(x=>x.Date).ToList();_disbursementSundries=await _vouchers.GetDisbursementSundriesAsync(voucherBegin,voucherEnd);
        if(!VoucherGrid.Columns.Any(x=>Equals(x.Header,"Status")))VoucherGrid.Columns.Insert(Math.Min(2,VoucherGrid.Columns.Count),new DataGridTextColumn{Header="Status",Binding=new System.Windows.Data.Binding(nameof(CashVoucherEntry.Status)),Width=90});
        var voucherCodes=await _vouchers.GetVoucherAccountCodesAsync();VoucherAccountCombo.ItemsSource=voucherCodes;_additionalVoucherAccountColumn.ItemsSource=voucherCodes;if(VoucherAccountCombo.SelectedIndex<0)VoucherAccountCombo.SelectedIndex=0;
        _voucherDeductionAccountCombo.ItemsSource=await _vouchers.GetDeductionAccountCodesAsync();if(_voucherDeductionAccountCombo.SelectedIndex<0)_voucherDeductionAccountCombo.SelectedIndex=0;
        if(string.IsNullOrWhiteSpace(_depositVoucherNumberBox.Text))_depositVoucherNumberBox.Text=await _vouchers.SuggestDocumentNumberAsync(false);
        if(string.IsNullOrWhiteSpace(_cashVoucherNumberBox.Text))_cashVoucherNumberBox.Text=await _vouchers.SuggestDocumentNumberAsync(true);
    }

    private static void InsertVoucherNumberField(DatePicker datePicker,TextBox numberBox,string label)
    {
        if(datePicker.Parent is not StackPanel panel)return;var index=panel.Children.IndexOf(datePicker)-1;panel.Children.Insert(index,new TextBlock{Text=label});panel.Children.Insert(index+1,numberBox);
    }

    private void ConfigureSalaryDeductionFields()
    {
        if(VoucherAmountBox.Parent is not StackPanel panel)return;var amountIndex=panel.Children.IndexOf(VoucherAmountBox);if(amountIndex>0&&panel.Children[amountIndex-1] is TextBlock amountLabel)amountLabel.Text="Gross expense amount";
        _payrollDeductionPanel.Children.Add(new TextBlock{Text="Employee dues receivable account (optional)"});_payrollDeductionPanel.Children.Add(_voucherDeductionAccountCombo);_payrollDeductionPanel.Children.Add(new TextBlock{Text="Employee dues deduction (optional)"});_payrollDeductionPanel.Children.Add(_voucherDeductionAmountBox);_payrollDeductionPanel.Children.Add(new TextBlock{Text="SSS employee contribution (optional)"});_payrollDeductionPanel.Children.Add(_voucherSssBox);_payrollDeductionPanel.Children.Add(new TextBlock{Text="PhilHealth employee contribution (optional)"});_payrollDeductionPanel.Children.Add(_voucherPhilHealthBox);_payrollDeductionPanel.Children.Add(new TextBlock{Text="Pag-IBIG employee contribution (optional)"});_payrollDeductionPanel.Children.Add(_voucherPagIbigBox);_payrollDeductionPanel.Children.Add(new TextBlock{Text="Other Payables deduction (describe in Particulars)"});_payrollDeductionPanel.Children.Add(_voucherOtherPayableBox);panel.Children.Insert(amountIndex+1,_payrollDeductionPanel);
    }
    private static TextBox DeductionBox(string tip)=>new(){Margin=new Thickness(0,4,0,11),MinHeight=32,Padding=new Thickness(7,4,7,4),ToolTip=tip};
    private void ConfigureAdditionalVoucherLines()
    {
        if(VoucherAmountBox.Parent is not StackPanel panel)return;if(panel.Parent is ScrollViewer scroll&&scroll.Parent is Grid layout&&layout.ColumnDefinitions.Count>0){layout.ColumnDefinitions[0].Width=new GridLength(760);if(layout.ColumnDefinitions.Count>1)layout.ColumnDefinitions[1].Width=new GridLength(12);}
        var title=panel.Children.OfType<TextBlock>().FirstOrDefault();if(title is not null)title.Text="Prepare Check Voucher";
        if(panel.Parent is ScrollViewer{Parent:Grid voucherLayout}&&voucherLayout.Parent is TabItem tab)tab.Header="Check Vouchers";
        var entryHeader=new Border{Background=new SolidColorBrush(Color.FromRgb(157,184,211)),Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,4,0,8),Child=new TextBlock{Text="CHECK VOUCHER",FontSize=18,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(10,35,60))}};panel.Children.Insert(1,entryHeader);
        var banking=new Grid{Margin=new Thickness(0,5,0,8)};banking.ColumnDefinitions.Add(new ColumnDefinition());banking.ColumnDefinitions.Add(new ColumnDefinition());var left=new StackPanel{Margin=new Thickness(0,0,8,0)};left.Children.Add(new TextBlock{Text="Reference No.",FontWeight=FontWeights.SemiBold});left.Children.Add(new TextBlock{Text="Use the pre-printed CV reference number above.",Foreground=new SolidColorBrush(Color.FromRgb(102,118,132))});var right=new StackPanel{Margin=new Thickness(8,0,0,0)};right.Children.Add(new TextBlock{Text="Account to Credit (Checking Account)",FontWeight=FontWeights.SemiBold});right.Children.Add(new TextBox{Text="1020 - Cash-in-Bank",IsReadOnly=true,Background=new SolidColorBrush(Color.FromRgb(238,242,245))});var dates=new WrapPanel{Margin=new Thickness(0,6,0,0)};dates.Children.Add(new TextBlock{Text="Check Date",VerticalAlignment=VerticalAlignment.Center});dates.Children.Add(_voucherCheckDate);dates.Children.Add(new TextBlock{Text="  Cleared",VerticalAlignment=VerticalAlignment.Center});dates.Children.Add(_voucherClearedDate);right.Children.Add(dates);banking.Children.Add(left);Grid.SetColumn(right,1);banking.Children.Add(right);panel.Children.Insert(2,banking);
        var accountIndex=panel.Children.IndexOf(VoucherAccountCombo);if(accountIndex>0)panel.Children[accountIndex-1].Visibility=Visibility.Collapsed;VoucherAccountCombo.Visibility=Visibility.Collapsed;
        var amountIndex=panel.Children.IndexOf(VoucherAmountBox);if(amountIndex>0)panel.Children[amountIndex-1].Visibility=Visibility.Collapsed;VoucherAmountBox.Visibility=Visibility.Collapsed;_payrollDeductionPanel.Visibility=Visibility.Collapsed;
        var grid=new DataGrid{Height=245,AutoGenerateColumns=false,CanUserAddRows=false,ItemsSource=_additionalVoucherLines,Margin=new Thickness(0,5,0,5),HeadersVisibility=DataGridHeadersVisibility.Column,GridLinesVisibility=DataGridGridLinesVisibility.All};
        grid.Columns.Add(_additionalVoucherAccountColumn);
        grid.Columns.Insert(0,new DataGridTextColumn{Header="Details",Binding=new System.Windows.Data.Binding(nameof(CheckVoucherLineEdit.Description)){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged},Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
        grid.Columns.Add(new DataGridTextColumn{Header="DR Amount",Binding=new System.Windows.Data.Binding(nameof(CheckVoucherLineEdit.Amount)){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged,StringFormat="N2"},Width=105});
        var add=new Button{Content="Add Expense Line",Background=new SolidColorBrush(Color.FromRgb(46,94,135)),Foreground=Brushes.White};add.Click+=(_,_)=>{var line=new CheckVoucherLineEdit();WatchVoucherLine(line);_additionalVoucherLines.Add(line);UpdateVoucherBreakdownTotal();};
        var remove=new Button{Content="Remove Selected Line",Margin=new Thickness(8,3,0,3)};remove.Click+=(_,_)=>{if(grid.SelectedItem is CheckVoucherLineEdit line){_additionalVoucherLines.Remove(line);UpdateVoucherBreakdownTotal();}};
        var actions=new WrapPanel();actions.Children.Add(add);actions.Children.Add(remove);
        var block=new StackPanel{Margin=new Thickness(0,8,0,8)};block.Children.Add(new TextBlock{Text="Debit Breakdown",FontWeight=FontWeights.SemiBold,FontSize=16,Foreground=new SolidColorBrush(Color.FromRgb(23,50,77))});block.Children.Add(new TextBlock{Text="Add one row for each description, 1xxx/2xxx/5xxx debit account, and amount included in this check.",TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(102,118,132))});block.Children.Add(grid);block.Children.Add(_voucherLineTotal);block.Children.Add(actions);block.Children.Add(new TextBlock{Text="Total Check Amount",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,2)});block.Children.Add(_voucherGrossExpenseAmount);
        panel.Children.Insert(panel.Children.IndexOf(VoucherAmountBox)+1,block);
        panel.Children.Add(new TextBlock{Text=$"Prepared by: {_user.DisplayName.ToUpperInvariant()}\nChecked by: {(_organization?.CheckedBy??"").ToUpperInvariant()}\nApproved by: {(_organization?.ApprovedBy??"").ToUpperInvariant()}",Margin=new Thickness(0,10,0,4),FontWeight=FontWeights.SemiBold});
        AddBlankVoucherExpenseLines(3);UpdateVoucherBreakdownTotal();
    }
    private void AddBlankVoucherExpenseLines(int count)
    {
        for(var index=0;index<count;index++){var line=new CheckVoucherLineEdit();WatchVoucherLine(line);_additionalVoucherLines.Add(line);}
    }
    private void WatchVoucherLine(CheckVoucherLineEdit line)=>line.PropertyChanged+=(_,_)=>Dispatcher.BeginInvoke(new Action(UpdateVoucherBreakdownTotal));
    private void UpdateVoucherBreakdownTotal()
    {
        try{var total=_additionalVoucherLines.Sum(x=>x.Amount);_voucherLineTotal.Text=$"Total Credit (1020 Cash-in-Bank): ₱{total:N2}";_voucherGrossExpenseAmount.Text=total.ToString("N2");}
        catch{_voucherLineTotal.Text="Complete the amounts to calculate the total.";_voucherGrossExpenseAmount.Text="0.00";}
    }
    private static decimal ReadOptionalMoney(TextBox box,string label){if(string.IsNullOrWhiteSpace(box.Text))return 0;if(!decimal.TryParse(box.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var amount))throw new InvalidOperationException($"Enter a valid {label} amount.");return amount;}
    private void VoucherAccountCombo_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        var payroll=VoucherAccountCombo.SelectedItem is AccountCodeOption{Code:"5110" or "5120"};_payrollDeductionPanel.Visibility=payroll?Visibility.Visible:Visibility.Collapsed;
        if(!payroll){_voucherDeductionAmountBox.Clear();_voucherSssBox.Clear();_voucherPhilHealthBox.Clear();_voucherPagIbigBox.Clear();_voucherOtherPayableBox.Clear();}
    }

    private void ConfigureDepositActions()
    {
        if(DepositDatePicker.Parent is not StackPanel panel)return;var save=panel.Children.OfType<Button>().FirstOrDefault(x=>Equals(x.Content,"Save Deposit Voucher"));if(save is null)return;
        panel.Children.Remove(save);save.Content="Save Deposit";save.Margin=new Thickness(0,3,5,3);
        var savePrint=new Button{Content="Save & Print Deposit",Background=new SolidColorBrush(Color.FromRgb(38,115,77)),Foreground=Brushes.White,HorizontalContentAlignment=HorizontalAlignment.Center,Tag="print",Margin=new Thickness(5,3,0,3)};savePrint.Click+=SaveDeposit_Click;
        var actions=new UniformGrid{Columns=2,Margin=new Thickness(0,8,0,0)};actions.Children.Add(save);actions.Children.Add(savePrint);panel.Children.Add(actions);
    }

    private void ConfigureDepositRegisterActions()
    {
        if(DepositGrid.Parent is not Grid container||container.Children.OfType<StackPanel>().FirstOrDefault() is not StackPanel actions)return;
        var view=actions.Children.OfType<Button>().FirstOrDefault(x=>Equals(x.Content,"View"));if(view is not null){view.Content="View Transactions";view.Foreground=Brushes.White;view.HorizontalContentAlignment=HorizontalAlignment.Center;view.Click+=(_,_)=>SetDepositWorkspaceMode(true);}
        var print=actions.Children.OfType<Button>().FirstOrDefault(x=>Equals(x.Content,"Print / Save PDF"));if(print is not null){print.Content="Print Transactions";print.Foreground=Brushes.White;print.Margin=new Thickness(8,3,0,3);}
        var controls=actions.Children.Cast<UIElement>().ToList();actions.Children.Clear();actions.Orientation=Orientation.Vertical;actions.Margin=new Thickness(0,0,0,10);
        var top=new Grid{Margin=new Thickness(0,0,0,6)};top.ColumnDefinitions.Add(new ColumnDefinition());top.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var rangeRow=new WrapPanel();foreach(var control in controls.Where(x=>x is not Button))rangeRow.Children.Add(control);top.Children.Add(rangeRow);
        var searchButton=new Button{Content="Search DV",Background=new SolidColorBrush(Color.FromRgb(122,90,0)),Foreground=Brushes.White,MinWidth=105,Margin=new Thickness(7,0,0,0),HorizontalContentAlignment=HorizontalAlignment.Center};searchButton.Click+=SearchDepositVoucher_Click;
        var searchRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};searchRow.Children.Add(_depositVoucherSearchBox);searchRow.Children.Add(searchButton);Grid.SetColumn(searchRow,1);top.Children.Add(searchRow);
        _depositVoucherSearchBox.KeyDown+=(sender,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;SearchDepositVoucher_Click(sender,new RoutedEventArgs());}};
        var bottom=new Grid();bottom.ColumnDefinitions.Add(new ColumnDefinition());bottom.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var buttonRow=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Left};foreach(var button in controls.OfType<Button>()){button.MinWidth=140;button.Margin=buttonRow.Children.Count==0?new Thickness(0,3,0,3):new Thickness(8,3,0,3);buttonRow.Children.Add(button);}bottom.Children.Add(buttonRow);
        var prepare=new Button{Content="Prepare Deposit Voucher",Tag=VoucherEntryMode.Deposit,Background=new SolidColorBrush(Color.FromRgb(38,115,77)),Foreground=Brushes.White,MinWidth=190,HorizontalContentAlignment=HorizontalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};prepare.Click+=PrepareVoucher_Click;Grid.SetColumn(prepare,1);bottom.Children.Add(prepare);
        actions.Children.Add(top);actions.Children.Add(bottom);
    }

    private void ConfigureFocusedDepositWorkspace()
    {
        DepositEntryPane.PreviewMouseDown+=(_,_)=>SetDepositWorkspaceMode(false);
        DepositGrid.PreviewMouseDown+=(_,_)=>SetDepositWorkspaceMode(true);
        SetDepositWorkspaceMode(true);
    }

    private void SetDepositWorkspaceMode(bool browse)
    {
        _depositBrowseMode=browse;
        if(browse){DepositEntryColumn.Width=new GridLength(0);DepositGutterColumn.Width=new GridLength(0);DepositEntryPane.Visibility=Visibility.Collapsed;}
        else{DepositEntryColumn.Width=new GridLength(2,GridUnitType.Star);DepositGutterColumn.Width=new GridLength(16);DepositRegisterColumn.Width=new GridLength(3,GridUnitType.Star);DepositEntryPane.Visibility=Visibility.Visible;}
        UpdateWorkspaceViewToggle();
        StatusText.Text=browse?"Deposit register expanded. Double-click a voucher to view it.":"Deposit entry mode. The preparation form has been widened.";
    }

    private void MakeDepositFormScrollable()
    {
        if(DepositDatePicker.Parent is not StackPanel panel||panel.Parent is not Grid container)return;
        var column=Grid.GetColumn(panel);container.Children.Remove(panel);
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=panel};
        Grid.SetColumn(scroll,column);container.Children.Add(scroll);
    }

    private void AlignCashVoucherRegisterActions()
    {
        if(VoucherGrid.Columns.FirstOrDefault(x=>Equals(x.Header,"Account")) is DataGridTextColumn accountColumn)accountColumn.Binding=new System.Windows.Data.Binding(nameof(CashVoucherEntry.AccountDisplay));
        if(!VoucherGrid.Columns.Contains(_voucherCheckNumberColumn))VoucherGrid.Columns.Insert(Math.Min(2,VoucherGrid.Columns.Count),_voucherCheckNumberColumn);
        _showDisbursementCheckNumber.Checked+=(_,_)=>_voucherCheckNumberColumn.Visibility=Visibility.Visible;
        _showDisbursementCheckNumber.Unchecked+=(_,_)=>_voucherCheckNumberColumn.Visibility=Visibility.Collapsed;
        if(VoucherGrid.Parent is not Grid container)return;if(container.Parent is Grid voucherLayout&&voucherLayout.ColumnDefinitions.Count>=2){voucherLayout.ColumnDefinitions[0].Width=new GridLength(350);voucherLayout.ColumnDefinitions[1].Width=new GridLength(16);}var wrap=container.Children.OfType<WrapPanel>().FirstOrDefault(x=>Grid.GetRow(x)==1);if(wrap is null)return;
        var buttons=wrap.Children.OfType<Button>().ToList();foreach(var button in buttons)wrap.Children.Remove(button);
        var search=buttons.First(x=>Equals(x.Content,"Search"));search.Content="View Transactions";search.Foreground=Brushes.White;search.Background=new SolidColorBrush(Color.FromRgb(46,94,135));search.MinWidth=140;search.HorizontalContentAlignment=HorizontalAlignment.Center;search.Margin=new Thickness(8,0,0,0);
        search.Click+=(_,_)=>SetCheckVoucherWorkspaceMode(true);var print=buttons.FirstOrDefault(x=>Equals(x.Content,"Print Date Range PDF"));if(print is not null){print.Content="Print Transactions";print.Foreground=Brushes.White;print.Background=new SolidColorBrush(Color.FromRgb(79,100,117));print.Margin=new Thickness(8,0,0,0);}
        if(VoucherRegisterSearch.Parent is StackPanel filters)
        {
            var rangeControls=filters.Children.Cast<UIElement>().Where(x=>!ReferenceEquals(x,VoucherRegisterSearch)).ToList();filters.Children.Clear();filters.Orientation=Orientation.Vertical;
            var top=new Grid{Margin=new Thickness(0,0,0,6)};top.ColumnDefinitions.Add(new ColumnDefinition());top.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            var rangeRow=new WrapPanel();foreach(var control in rangeControls)rangeRow.Children.Add(control);top.Children.Add(rangeRow);
            VoucherRegisterSearch.ToolTip="Search CV number, payee, particulars, account, check number, or bank";VoucherRegisterSearch.Width=170;
            var searchButton=new Button{Content="Search CV",Background=new SolidColorBrush(Color.FromRgb(122,90,0)),Foreground=Brushes.White,MinWidth=105,Margin=new Thickness(7,0,0,0),HorizontalContentAlignment=HorizontalAlignment.Center};searchButton.Click+=SearchCheckVoucher_Click;
            var searchRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};searchRow.Children.Add(VoucherRegisterSearch);searchRow.Children.Add(searchButton);Grid.SetColumn(searchRow,1);top.Children.Add(searchRow);filters.Children.Add(top);
            VoucherRegisterSearch.KeyDown+=(sender,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;SearchCheckVoucher_Click(sender,new RoutedEventArgs());}};
        }
        container.Children.Remove(wrap);var actions=new Grid{Margin=new Thickness(0,0,0,10)};actions.ColumnDefinitions.Add(new ColumnDefinition());actions.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var left=new WrapPanel();search.Margin=new Thickness(0,0,0,0);left.Children.Add(search);if(print is not null)left.Children.Add(print);left.Children.Add(_showDisbursementCheckNumber);actions.Children.Add(left);
        var prepare=new Button{Content="Prepare Check Voucher",Tag=VoucherEntryMode.Check,Background=new SolidColorBrush(Color.FromRgb(38,115,77)),Foreground=Brushes.White,MinWidth=180,HorizontalContentAlignment=HorizontalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};prepare.Click+=PrepareVoucher_Click;Grid.SetColumn(prepare,1);actions.Children.Add(prepare);Grid.SetRow(actions,1);container.Children.Add(actions);
    }

    private void ConfigureFocusedCheckVoucherWorkspace()
    {
        CheckVoucherEntryPane.PreviewMouseDown+=(_,_)=>SetCheckVoucherWorkspaceMode(false);
        VoucherGrid.PreviewMouseDown+=(_,_)=>SetCheckVoucherWorkspaceMode(true);
        SetCheckVoucherWorkspaceMode(true);
    }

    private void SetCheckVoucherWorkspaceMode(bool browse)
    {
        _checkVoucherBrowseMode=browse;
        if(browse)
        {
            CheckVoucherEntryColumn.Width=new GridLength(0);
            CheckVoucherGutterColumn.Width=new GridLength(0);
            CheckVoucherEntryPane.Visibility=Visibility.Collapsed;
            CheckVoucherRegisterPane.Visibility=Visibility.Visible;
            StatusText.Text="Check Voucher register expanded. Double-click a transaction to view its details.";
        }
        else
        {
            CheckVoucherEntryColumn.Width=new GridLength(3,GridUnitType.Star);
            CheckVoucherGutterColumn.Width=new GridLength(16);
            CheckVoucherRegisterColumn.Width=new GridLength(2,GridUnitType.Star);
            CheckVoucherEntryPane.Visibility=Visibility.Visible;
            CheckVoucherRegisterPane.Visibility=Visibility.Visible;
            StatusText.Text="Check Voucher entry mode. The encoding workspace has been widened.";
        }
        UpdateWorkspaceViewToggle();
    }

    private async void EditRegisterTransaction_Click(object sender,RoutedEventArgs e){try{if(ReceiptTransactionGrid.SelectedItem is not TransactionRegisterItem item)throw new InvalidOperationException("Select a recorded transaction first.");if(item.Kind==Domain.TransactionKind.Reversal||item.Status!="Posted")throw new InvalidOperationException("A reversed transaction cannot be edited.");var window=new TransactionEntryWindow(_financial,_user,item,_organization){Owner=this};if(window.ShowDialog()==true){_hasUnbackedChanges=true;await RefreshTransactionRegisterAsync();RestoreReceiptSelection(window.SavedReceiptNumber??item.ReceiptNumber,item.Id);}else RestoreReceiptSelection(item.ReceiptNumber,item.Id);}catch(Exception ex){ShowError(ex);}}
    private async void ReceiptTransactionGrid_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e)=>await EditSelectedRegisterTransactionAsync();
    private async Task EditSelectedRegisterTransactionAsync(){try{if(ReceiptTransactionGrid.SelectedItem is not TransactionRegisterItem item)throw new InvalidOperationException("Select a recorded transaction first.");if(item.Kind==Domain.TransactionKind.Reversal||item.Status!="Posted")throw new InvalidOperationException("A reversed transaction cannot be edited.");if(!await _financial.CanModifyTransactionAsync(item.Id,_user))throw new UnauthorizedAccessException("This financial entry is outside the secretary's same-day editing period or was recorded by another user.");var window=new TransactionEntryWindow(_financial,_user,item,_organization){Owner=this};if(window.ShowDialog()==true){_hasUnbackedChanges=true;await RefreshTransactionRegisterAsync();RestoreReceiptSelection(window.SavedReceiptNumber??item.ReceiptNumber,item.Id);}else RestoreReceiptSelection(item.ReceiptNumber,item.Id);}catch(Exception ex){ShowError(ex);}}
    private void RestoreReceiptSelection(string? receiptNumber,Guid fallbackId)
    {
        if(ReceiptTransactionGrid.ItemsSource is not IEnumerable<TransactionRegisterItem> rows)return;
        var match=rows.FirstOrDefault(x=>!string.IsNullOrWhiteSpace(receiptNumber)&&string.Equals(x.ReceiptNumber,receiptNumber,StringComparison.OrdinalIgnoreCase))??rows.FirstOrDefault(x=>x.Id==fallbackId);
        if(match is null)return;ReceiptTransactionGrid.SelectedItem=match;ReceiptTransactionGrid.UpdateLayout();ReceiptTransactionGrid.ScrollIntoView(match);
    }
    private async void DeleteRegisterTransaction_Click(object sender,RoutedEventArgs e){try{if(ReceiptTransactionGrid.SelectedItem is not TransactionRegisterItem item)throw new InvalidOperationException("Select a posted transaction first.");if(item.Kind==Domain.TransactionKind.Reversal||item.Status!="Posted")throw new InvalidOperationException("Only a posted transaction may be deleted.");var prompt=new TextPromptWindow("Delete Receipt","Reason for deleting this receipt"){Owner=this};if(prompt.ShowDialog()!=true)return;if(MessageBox.Show($"Delete receipt {item.ReceiptNumber} for {item.AmountDisplay}?\n\nAll breakdown lines and generated journals will be removed. The audit log remains, and the AR number can be reused.","Confirm receipt deletion",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;await _financial.DeleteTransactionAsync(item.Id,prompt.Value,_user);_hasUnbackedChanges=true;await RefreshTransactionRegisterAsync();await RefreshDashboardAsync();}catch(Exception ex){ShowError(ex);}}
    private async void ReprintDonationReceipt_Click(object sender,RoutedEventArgs e){try{if(ReceiptTransactionGrid.SelectedItem is not TransactionRegisterItem item)throw new InvalidOperationException("Select a posted receipt first.");if(!await _financial.CanModifyTransactionAsync(item.Id,_user))throw new UnauthorizedAccessException("This receipt is outside the secretary's same-day reprint period or was recorded by another user.");AcknowledgementReceiptPrinter.Print(item,_organization??throw new InvalidOperationException("Organization information is unavailable."));}catch(Exception ex){ShowError(ex);}}
    private async void ManageInterments_Click(object sender,RoutedEventArgs e){var window=new IntermentRecordsWindow(_records,_user,InurnmentRecordSearchBox.Text){Owner=this};window.ShowDialog();if(window.RecordsChanged){_hasUnbackedChanges=true;await RefreshScheduleAsync();await RefreshInurnmentRecordsAsync();await RefreshDashboardAsync();await RefreshNichesAsync();}}
    private async void EditDeposit_Click(object sender,RoutedEventArgs e){try{if(DepositGrid.SelectedItem is not DepositEntry item)throw new InvalidOperationException("Select a deposit voucher first.");if(new VoucherEditWindow(_vouchers,_user,item,_organization){Owner=this}.ShowDialog()==true){_hasUnbackedChanges=true;await RefreshVouchersAsync();}}catch(Exception ex){ShowError(ex);}}
    private async void EditCashVoucher_Click(object sender,RoutedEventArgs e){try{if(VoucherGrid.SelectedItem is not CashVoucherEntry item)throw new InvalidOperationException("Select a check voucher first.");if(new VoucherEditWindow(_vouchers,_user,item,_organization){Owner=this}.ShowDialog()==true){_hasUnbackedChanges=true;await RefreshVouchersAsync();}}catch(Exception ex){ShowError(ex);}}

    private async void RefreshVoucherRegisters_Click(object sender,RoutedEventArgs e){try{await RefreshVouchersAsync();}catch(Exception ex){ShowError(ex);}}
    private async void SearchDepositVoucher_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var term=_depositVoucherSearchBox.Text.Trim();if(string.IsNullOrWhiteSpace(term)){await RefreshVouchersAsync();return;}
            var rows=await _vouchers.GetDepositsAsync();
            DepositGrid.ItemsSource=rows.Where(x=>new[]{x.DocumentNumber,x.DepositType,x.Destination,x.ProofReference,x.Remarks}.Any(v=>v?.Contains(term,StringComparison.OrdinalIgnoreCase)==true)).OrderByDescending(x=>x.Date).ThenBy(x=>x.DocumentNumber).ToList();
            StatusText.Text=$"Deposit Voucher search across all dates: {term}";
        }catch(Exception ex){ShowError(ex);}
    }
    private async void SearchCheckVoucher_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var term=VoucherRegisterSearch.Text.Trim();if(string.IsNullOrWhiteSpace(term)){await RefreshVouchersAsync();return;}
            var rows=await _vouchers.GetCashVouchersAsync();
            VoucherGrid.ItemsSource=rows.Where(x=>new[]{x.DocumentNumber,x.Payee,x.Particulars,x.AccountDisplay,x.CheckNumber}.Any(v=>v?.Contains(term,StringComparison.OrdinalIgnoreCase)==true)).OrderByDescending(x=>x.Date).ThenBy(x=>VoucherSequence(x.DocumentNumber)).ToList();
            StatusText.Text=$"Check Voucher search across all dates: {term}";
        }catch(Exception ex){ShowError(ex);}
    }
    private async void DepositGrid_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e){if(DepositGrid.SelectedItem is not DepositEntry item)return;if(new VoucherDetailWindow(_vouchers,_user,item,_organization){Owner=this}.ShowDialog()==true){_hasUnbackedChanges=true;await RefreshVouchersAsync();AccountingDataChanged.Notify();}}
    private async void VoucherGrid_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e){if(VoucherGrid.SelectedItem is not CashVoucherEntry item)return;if(new VoucherDetailWindow(_vouchers,_user,item,_organization){Owner=this}.ShowDialog()==true){_hasUnbackedChanges=true;await RefreshVouchersAsync();AccountingDataChanged.Notify();}}
    private void PrintDepositRegister_Click(object sender,RoutedEventArgs e)
    {
        try{if(DepositGrid.ItemsSource is not IEnumerable<DepositEntry> source||_organization is null)return;var rows=source.ToList();var begin=DateOnly.FromDateTime(DepositRegisterBeginning.SelectedDate??DateTime.Today);var end=DateOnly.FromDateTime(DepositRegisterEnding.SelectedDate??DateTime.Today);PrintVoucherRegister(VoucherRegisterDocument.Deposits(rows,begin,end,_organization),"Deposit Voucher Register");}catch(Exception ex){ShowError(ex);}
    }
    private void PrintCashVoucherRegister_Click(object sender,RoutedEventArgs e)
    {
        try{if(VoucherGrid.ItemsSource is not IEnumerable<CashVoucherEntry> source||_organization is null)return;var rows=source.OrderBy(x=>VoucherSequence(x.DocumentNumber)).ThenBy(x=>x.Date).ToList();var begin=DateOnly.FromDateTime(VoucherRegisterBeginning.SelectedDate??DateTime.Today);var end=DateOnly.FromDateTime(VoucherRegisterEnding.SelectedDate??DateTime.Today);PrintVoucherRegister(VoucherRegisterDocument.Cash(rows,begin,end,_organization,_disbursementSundries,_showDisbursementCheckNumber.IsChecked==true),"Disbursement Register");}catch(Exception ex){ShowError(ex);}
    }
    private void PrintVoucherRegister(FlowDocument document,string title)
    {
        try{new PrintPreviewWindow(document,title,landscape:true){Owner=this}.ShowDialog();}catch(Exception ex){MessageBox.Show(ex.Message,"Unable to preview document",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }

    private async void SaveDeposit_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var date=DepositDatePicker.SelectedDate is {} d?DateOnly.FromDateTime(d):throw new InvalidOperationException("Deposit date is required.");
            if(!decimal.TryParse(DepositAmountBox.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var amount))throw new InvalidOperationException("Enter a valid amount.");
            var number=await _vouchers.SaveDepositAsync(_depositVoucherNumberBox.Text,date,DepositTypeBox.Text,DepositDestinationBox.Text,DepositProofBox.Text,amount,DepositRemarksBox.Text,_user);_hasUnbackedChanges=true;
            DepositTypeBox.Clear();DepositDestinationBox.Clear();DepositProofBox.Clear();DepositAmountBox.Clear();DepositRemarksBox.Clear();_depositVoucherNumberBox.Clear();DepositDatePicker.SelectedDate=DateTime.Today;await RefreshVouchersAsync();
            if(sender is FrameworkElement{Tag:"print"})
            {
                var saved=(await _vouchers.GetDepositsAsync(date,date)).First(x=>x.DocumentNumber==number);PrintDepositVoucher(saved);
            }
            else MessageBox.Show($"Deposit Voucher {number} saved. The next voucher number will continue automatically.","Voucher saved",MessageBoxButton.OK,MessageBoxImage.Information);
        }catch(Exception ex){ShowError(ex);}
    }

    private void PrintDepositVoucher(DepositEntry item)
    {
        if(_organization is null)throw new InvalidOperationException("Organization information is unavailable.");PrintVoucherRegister(DepositVoucherDocument.Create(item,_organization),$"Deposit Voucher {item.DocumentNumber}");
    }

    private async void SaveVoucher_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var date=VoucherDatePicker.SelectedDate is {} d?DateOnly.FromDateTime(d):throw new InvalidOperationException("Voucher date is required.");
            var enteredLines=_additionalVoucherLines.Where(x=>x.Amount>0||!string.IsNullOrWhiteSpace(x.AccountCode)||!string.IsNullOrWhiteSpace(x.Description)).ToList();
            if(enteredLines.Count==0)throw new InvalidOperationException("Add at least one debit breakdown line.");
            if(enteredLines.Any(x=>x.Amount<=0||string.IsNullOrWhiteSpace(x.AccountCode)||string.IsNullOrWhiteSpace(x.Description)))throw new InvalidOperationException("Complete the account, description, and positive amount for every expense line.");
            var options=(_additionalVoucherAccountColumn.ItemsSource as IEnumerable<AccountCodeOption>)?.ToList()??[];
            IReadOnlyList<CheckVoucherExpenseLine> printedLines=enteredLines.Select(x=>new CheckVoucherExpenseLine(x.AccountCode!,options.FirstOrDefault(a=>a.Code==x.AccountCode)?.Name??x.AccountCode!,x.Description!,x.Amount)).ToList();
            var savedPayee=VoucherPayeeBox.Text;
            var number=await _vouchers.SaveItemizedCashVoucherAsync(_cashVoucherNumberBox.Text,date,savedPayee,VoucherCheckBox.Text,VoucherBankBox.Text,printedLines,_user);_hasUnbackedChanges=true;
            VoucherPayeeBox.Clear();VoucherParticularsBox.Clear();VoucherCheckBox.Clear();VoucherBankBox.Clear();VoucherAmountBox.Clear();_additionalVoucherLines.Clear();AddBlankVoucherExpenseLines(3);UpdateVoucherBreakdownTotal();_cashVoucherNumberBox.Clear();VoucherDatePicker.SelectedDate=DateTime.Today;await RefreshVouchersAsync();
            if(sender is FrameworkElement{Tag:"print"})
            {
                var saved=(await _vouchers.GetCashVouchersAsync(date,date,savedPayee)).First(x=>x.DocumentNumber==number) with{ExpenseLines=printedLines};PrintCashVoucher(saved);
            }
            else MessageBox.Show($"Check Voucher {number} saved. Printed approval and receipt signatures will be added on paper.","Voucher saved",MessageBoxButton.OK,MessageBoxImage.Information);
        }catch(Exception ex){ShowError(ex);}
    }

    private void PrintSelectedVoucher_Click(object sender,RoutedEventArgs e)
    {
        try{if(VoucherGrid.SelectedItem is not CashVoucherEntry item)throw new InvalidOperationException("Select a check voucher first.");PrintCashVoucher(item);}catch(Exception ex){ShowError(ex);}
    }
    private void PrintCashVoucher(CashVoucherEntry item)
    {
        if(_organization is null)throw new InvalidOperationException("Organization information is unavailable.");
        if(!CashVoucherDesignerPrinter.Preview(item,_organization,this))
            PrintVoucherRegister(CashVoucherDocument.Create(item,_organization),$"Check Voucher {item.DocumentNumber}");
        if(MessageBox.Show("Would you like to preview and print the check now?","Print check",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)
        {
            var dateDialog=new CheckDateWindow(item.Date,item.Payee){Owner=this};if(dateDialog.ShowDialog()==true)CheckPrinter.Preview(item with{Payee=dateDialog.PayeeName},dateDialog.PaymentDate,this);
        }
    }

    private async void NicheBox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: NicheListItem item }) return;
        if (item.Status == Domain.NicheStatus.Available)
        {
            ShowPage("Customers");
            await RefreshNicheChoicesAsync();
            AvailableNicheCombo.Text = item.NicheCode;
            CustomerNameBox.Focus();
            StatusText.Text = $"Register a donor for available niche {item.NicheCode}.";
            return;
        }
        if (item.Status == Domain.NicheStatus.NonAssignable)
        {
            MessageBox.Show("This position is structurally Non-Assignable. An administrator may restore it through the right-click menu.",
                item.NicheCode, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var profile = await _records.GetNicheProfileAsync(item.NicheCode);
        var window = new NicheProfileWindow(profile, _records, _financial, _user) { Owner = this };
        if (window.ShowDialog() == true && window.RequestedIntermentNiche is { } niche)
        {
            ShowPage("Interments"); await RefreshNicheChoicesAsync(); SetAssignedNiche(niche); InterredNameBox.Focus();
        }
    }

    private async void StructuralStatus_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: NicheListItem item }) return;
        var mark = item.Status == Domain.NicheStatus.Available;
        var verb = mark ? "mark this position Non-Assignable" : "restore this position to Available";
        if (MessageBox.Show($"Do you want to {verb}?", item.NicheCode, MessageBoxButton.YesNo,
            MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            await _records.SetStructuralAvailabilityAsync(item.NicheCode, mark, _user);
            _hasUnbackedChanges = true; await RefreshDashboardAsync(); await RefreshNichesAsync(); await RefreshNicheChoicesAsync();
            StatusText.Text = $"{item.NicheCode} is now {(mark ? "Non-Assignable" : "Available")}.";
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private async void RemoveNicheAssignment_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: NicheListItem item }) return;
        var prompt = new TextPromptWindow(
            "Remove Erroneous Niche Assignment",
            $"Explain why {item.CustomerName} was assigned to {item.NicheCode} by mistake:")
        {
            Owner = this
        };
        if (prompt.ShowDialog() != true) return;
        if (MessageBox.Show(
                $"Remove the assignment of {item.CustomerName} from {item.NicheCode}?\n\n" +
                "The donor profile will be retained without a niche, and the niche will become Available.",
                "Confirm niche assignment removal",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            await _records.RemoveNicheAssignmentAsync(item.NicheCode, prompt.Value, _user);
            _hasUnbackedChanges = true;
            await RefreshDashboardAsync();
            await RefreshNichesAsync();
            await RefreshNicheChoicesAsync();
            await RefreshCustomersAsync();
            StatusText.Text = $"{item.NicheCode} is now Available. The donor profile was retained without a niche assignment.";
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private async void DeleteEmptyNiche_Click(object sender,RoutedEventArgs e)
    {
        if(sender is not MenuItem{Tag:NicheListItem item})return;
        if(MessageBox.Show(
               $"Permanently delete the empty niche {item.NicheCode}?\n\n" +
               "The niche box itself will be removed from the block. This cannot be undone except by adding the niche again.",
               "Confirm permanent niche deletion",
               MessageBoxButton.YesNo,
               MessageBoxImage.Warning,
               MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try
        {
            await _records.DeleteNicheAsync(item.NicheCode,_user);
            _hasUnbackedChanges=true;
            await RefreshDashboardAsync();
            await RefreshNichesAsync();
            await RefreshNicheChoicesAsync();
            StatusText.Text=$"{item.NicheCode} was permanently deleted from the block.";
        }
        catch(Exception exception){ShowError(exception);}
    }

    private async void NicheFilter_Changed(object sender, EventArgs e)
    {
        if (IsLoaded) await RefreshNichesAsync();
    }

    private async void CustomerSearch_Changed(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) await RefreshCustomersAsync();
    }

    private async void RefreshNiches_Click(object sender, RoutedEventArgs e) => await RefreshNichesAsync();
    private async void RefreshCustomers_Click(object sender, RoutedEventArgs e) => await RefreshCustomersAsync();

    private async void SaveCustomer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var nicheCode = AvailableNicheCombo.Text.Trim().ToUpperInvariant();
            var acquired = AcquiredDatePicker.SelectedDate is { } date
                ? DateOnly.FromDateTime(date) : throw new InvalidOperationException("Date acquired is required.");
            await _records.CreateCustomerAndAssignAsync(new NewCustomerRequest(
                CustomerNameBox.Text, CustomerContactBox.Text, CustomerEmailBox.Text,
                CustomerAddressBox.Text, nicheCode, acquired, CustomerRemarksBox.Text), _user);
            _hasUnbackedChanges = true;
            ClearCustomerForm();
            await RefreshAllAsync();
            StatusText.Text = $"Donor saved and niche {nicheCode} assigned.";
            MessageBox.Show("Donor and niche assignment saved successfully.", "Record saved",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private async void SaveInterment_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var nicheCode = (await ResolveAssignedNicheAsync()).Trim().ToUpperInvariant();
            DateOnly? scheduled = ScheduledDatePicker.SelectedDate is { } scheduledDate ? DateOnly.FromDateTime(scheduledDate) : null;
            TimeOnly? scheduledTime=ParseScheduledTime(ScheduledTimeBox.Text,scheduled);
            DateOnly? actual = IntermentDatePicker.SelectedDate is { } actualDate ? DateOnly.FromDateTime(actualDate) : null;
            await _records.RecordIntermentAsync(new NewIntermentRequest(
                nicheCode, InterredNameBox.Text, scheduled,scheduledTime,actual,IntermentRemarksBox.Text), _user);
            _hasUnbackedChanges = true;
            InterredNameBox.Clear(); ScheduledDatePicker.SelectedDate = null;ScheduledTimeBox.Clear();
            IntermentDatePicker.SelectedDate = null; IntermentRemarksBox.Clear();
            await RefreshAllAsync();
            StatusText.Text = $"Inurnment record saved for {nicheCode}.";
            MessageBox.Show("Inurnment record saved successfully.", "Record saved",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private async void CompleteScheduledInterment_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ScheduleGrid.SelectedItem is not ScheduledIntermentItem scheduled)
                throw new InvalidOperationException("Select a scheduled inurnment first.");
            var actualDate = CompletionDatePicker.SelectedDate is { } date
                ? DateOnly.FromDateTime(date) : DateOnly.FromDateTime(DateTime.Today);
            if (MessageBox.Show(
                $"Confirm that {scheduled.InterredName} was successfully inurned in {scheduled.NicheCode} on {actualDate:MMMM d, yyyy}?",
                "Complete scheduled inurnment", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await _records.CompleteScheduledIntermentAsync(scheduled.Id, actualDate, _user);
            _hasUnbackedChanges = true;
            CompletionDatePicker.SelectedDate = null;
            await RefreshAllAsync();
            StatusText.Text = $"{scheduled.InterredName} marked successfully inurned; schedule notification removed.";
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void ClearCustomerForm()
    {
        CustomerNameBox.Clear(); CustomerContactBox.Clear(); CustomerEmailBox.Clear();
        CustomerAddressBox.Clear(); CustomerRemarksBox.Clear(); AvailableNicheCombo.Text = string.Empty;
        AcquiredDatePicker.SelectedDate = DateTime.Today;
    }

    private async Task GenerateReportAsync()
    {
        var type=(ReportTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString()??"Cash Position Report";
        var begin=DateOnly.FromDateTime(ReportBeginningDate.SelectedDate??DateTime.Today);
        var end=DateOnly.FromDateTime(ReportEndingDate.SelectedDate??DateTime.Today);
        _currentReport=await _reports.GenerateAsync(type,begin,end);
        ReportGrid.Columns.Clear();
        for(var i=0;i<_currentReport.Headers.Count;i++)ReportGrid.Columns.Add(new DataGridTextColumn{Header=_currentReport.Headers[i],Binding=new System.Windows.Data.Binding($"Column{i+1}"),Width=i is 3?new DataGridLength(1,DataGridLengthUnitType.Star):new DataGridLength(130)});
        ReportGrid.ItemsSource=_currentReport.Rows;
        ReportSummaryText.Text=$"{_currentReport.Title} • {_currentReport.Rows.Count:N0} row(s) • Debit/Inflow {_currentReport.TotalDebitDisplay} • Credit/Outflow {_currentReport.TotalCreditDisplay}";
        if(type=="Budget and Variance Report"){ReportSummaryText.Inlines.Add(new LineBreak());ReportSummaryText.Inlines.Add(new Run("Legend: F = Favorable; U = Unfavorable. Income variance is Actual minus Budget. Expense variance is Budget minus Actual."){FontSize=10,FontWeight=FontWeights.Normal});}
    }
    private void ConfigureBudgetReport()
    {
        if(ReportTypeCombo.Parent is not WrapPanel actions)return;_setBudgetButton.Click+=SetBudget_Click;actions.Children.Add(_setBudgetButton);ReportTypeCombo.SelectionChanged+=(_,_)=>_setBudgetButton.Visibility=(ReportTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString()=="Budget and Variance Report"?Visibility.Visible:Visibility.Collapsed;
    }
    private async void SetBudget_Click(object sender,RoutedEventArgs e)
    {
        try{if(_user.Role!=Domain.UserRole.Administrator)throw new UnauthorizedAccessException("Only an administrator may set or revise the approved budget.");var begin=DateOnly.FromDateTime(ReportBeginningDate.SelectedDate??DateTime.Today);var end=DateOnly.FromDateTime(ReportEndingDate.SelectedDate??DateTime.Today);if(new BudgetSetupWindow(_reports,_user,begin,end){Owner=this}.ShowDialog()==true){_hasUnbackedChanges=true;ReportTypeCombo.SelectedItem=ReportTypeCombo.Items.OfType<ComboBoxItem>().First(x=>Equals(x.Content,"Budget and Variance Report"));await GenerateReportAsync();}}catch(Exception ex){ShowError(ex);}
    }
    private async void GenerateReport_Click(object sender,RoutedEventArgs e){try{await GenerateReportAsync();}catch(Exception ex){ShowError(ex);}}
    private async void ReportGrid_DoubleClick(object sender,System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            if(_currentReport is null||ReportGrid.SelectedItem is not ReportRow row)return;
            var accounting=new AccountingService(_databasePath);
            await accounting.EnsureReadyAsync();
            var begin=_currentReport.Title=="Statement of Assets, Liabilities, and Fund Equity"
                ?new DateOnly(1900,1,1):_currentReport.BeginningDate;
            var end=_currentReport.EndingDate;
            string? code=_currentReport.Title switch
            {
                "Statement of Receipts and Disbursements"=>row.Column2,
                "Cash Position Report"=>(await accounting.GetAccountsAsync(true))
                    .FirstOrDefault(x=>string.Equals(x.Name,row.Column1,StringComparison.OrdinalIgnoreCase))?.Code,
                "Trial Balance" or "Statement of Assets, Liabilities, and Fund Equity" or "Budget and Variance Report"=>row.Column1,
                _=>null
            };
            IReadOnlyList<JournalTransactionLine> details=[];
            if(!string.IsNullOrWhiteSpace(code))
                details=(await accounting.GetAllJournalTransactionsAsync(begin,end))
                    .Where(x=>string.Equals(x.AccountCode,code,StringComparison.OrdinalIgnoreCase)).ToList();
            var selected=string.Join("  •  ",new[]{row.Column1,row.Column2,row.Column3,row.Column4,row.Column5,row.Column6}.Where(x=>!string.IsNullOrWhiteSpace(x)&&x!="-"));
            var context=code is null
                ?$"{selected}\n\nThis is a summary or operational row and is not tied to one accounting account."
                :$"Account {code} • {begin:MMMM d, yyyy} to {end:MMMM d, yyyy} • {details.Count} posted supporting line(s)\n{selected}";
            new ReportTransactionDetailWindow($"{_currentReport.Title} — Details",context,details){Owner=this}.ShowDialog();
        }
        catch(Exception ex){ShowError(ex);}
    }
    private void PrintReport_Click(object sender,RoutedEventArgs e){try{if(_currentReport is null||_organization is null)throw new InvalidOperationException("Generate a report first.");new PrintPreviewWindow(ReportDocument.Create(_currentReport,_organization,_user.DisplayName),_currentReport.Title){Owner=this}.ShowDialog();}catch(Exception ex){ShowError(ex);}}
    private void ExportReport_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(_currentReport is null)throw new InvalidOperationException("Generate a report first.");var dialog=new SaveFileDialog{Filter="Excel-compatible CSV (*.csv)|*.csv",FileName=$"{_currentReport.Title.Replace(' ','_')}_{_currentReport.EndingDate:yyyyMMdd}.csv"};if(dialog.ShowDialog()!=true)return;
            static string Csv(string value)=>$"\"{value.Replace("\"","\"\"")}\"";var lines=new List<string>{string.Join(",",_currentReport.Headers.Select(Csv))};lines.AddRange(_currentReport.Rows.Select(x=>string.Join(",",new[]{x.Column1,x.Column2,x.Column3,x.Column4,x.Column5,x.Column6}.Select(Csv))));lines.Add(string.Join(",",new[]{"TOTAL","","","",_currentReport.TotalDebitDisplay,_currentReport.TotalCreditDisplay}.Select(Csv)));File.WriteAllLines(dialog.FileName,lines,new UTF8Encoding(true));StatusText.Text=$"Exported {_currentReport.Title} for Excel.";
        }
        catch(Exception ex){ShowError(ex);}
    }

    private async void CreateBackup_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var dialog=new OpenFolderDialog{Title="Select USB drive or backup folder",Multiselect=false};if(dialog.ShowDialog()!=true)return;
            var receipt=await _backups.CreateVerifiedBackupAsync(dialog.FolderName,_user.UserId);_hasUnbackedChanges=false;BackupResultText.Text=$"Verified backup created:\n{receipt.FilePath}\nSHA-256: {receipt.Sha256}\nCreated: {receipt.CreatedAt:MMMM d, yyyy h:mm:ss tt}";StatusText.Text="All current records are included in a verified backup.";
        }
        catch(Exception ex){ShowError(ex);}
    }

    private async void RestoreBackup_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var dialog=new OpenFileDialog{Title="Choose a Columbary backup to restore",Filter="Columbary backup (*.cmbak)|*.cmbak",CheckFileExists=true,Multiselect=false};
            if(dialog.ShowDialog()!=true)return;
            var answer=MessageBox.Show("Restore this backup?\n\nThe current records will be replaced by the records contained in:\n"+dialog.FileName+"\n\nA safety copy of the current database will be retained. The app will restart after restoration.","Confirm backup restoration",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No);
            if(answer!=MessageBoxResult.Yes)return;
            var receipt=await _backups.RestoreVerifiedBackupAsync(dialog.FileName);
            _hasUnbackedChanges=false;
            RestoreResultText.Text=$"Restored backup created {receipt.BackupCreatedAt:MMMM d, yyyy h:mm:ss tt} on {receipt.SourceComputer}. Safety copy: {receipt.SafetyCopyPath}";
            MessageBox.Show("The verified backup was restored successfully. The app will now restart.","Restore complete",MessageBoxButton.OK,MessageBoxImage.Information);
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,WorkingDirectory=AppContext.BaseDirectory});
            System.Windows.Application.Current.Shutdown();
        }
        catch(Exception ex){ShowError(ex);}
    }

    private static TimeOnly? ParseScheduledTime(string? text,DateOnly? scheduledDate)
    {
        if(scheduledDate is null)return null;
        if(string.IsNullOrWhiteSpace(text))return null;
        if(TimeOnly.TryParse(text,CultureInfo.CurrentCulture,DateTimeStyles.AllowWhiteSpaces,out var time)||TimeOnly.TryParse(text,CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out time))return time;
        throw new InvalidOperationException("Enter the scheduled time in a format such as 9:30 AM or 14:30.");
    }

    private static void ShowError(Exception exception) => MessageBox.Show(exception.Message,
        "Unable to save record", MessageBoxButton.OK, MessageBoxImage.Warning);

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_hasUnbackedChanges) return;
        var answer = MessageBox.Show(
            "This database has changes that are not included in a verified backup.\n\n" +
            "Choose Cancel to return to the program and use Backup & Continuity. Choose OK only if you intentionally want to close without creating a backup.",
            "Backup required before closing", MessageBoxButton.OKCancel, MessageBoxImage.Warning,
            MessageBoxResult.Cancel);
        if (answer == MessageBoxResult.Cancel) e.Cancel = true;
    }
}
