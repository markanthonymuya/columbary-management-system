using System.Windows;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class NicheProfileWindow : Window
{
    private readonly IFinancialService _financial;
    private readonly ICoreRecordsService _records;
    private readonly AuthenticatedUser _user;
    private NicheProfile _profile;
    public string? RequestedIntermentNiche { get; private set; }

    public NicheProfileWindow(NicheProfile profile, ICoreRecordsService records, IFinancialService financial, AuthenticatedUser user)
    {
        _records = records;
        _financial = financial;
        _user = user;
        _profile = profile;
        InitializeComponent();
        EditProfileButton.IsEnabled = profile.CustomerId is not null;
        EditProfileButton.ToolTip = EditProfileButton.IsEnabled ? "Update existing donor profile data." : "No donor is assigned to this niche.";
        Populate(profile);
        Loaded+=async(_,_)=>VerifyAcquisitionButton.Visibility=await _financial.NeedsAcquisitionVerificationAsync(_profile.NicheCode)?Visibility.Visible:Visibility.Collapsed;
    }

    private void Populate(NicheProfile profile)
    {
        var location=$"{profile.BlockName} {NicheCode.DescribeLocation(profile.NicheCode)}";
        Title=$"Donor Profile - {location}";
        NicheCodeText.Text = location;
        NicheStatusText.Text = profile.Status.ToString();
        CustomerNameText.Text = profile.CustomerName ?? "No active donor assignment";
        ContactText.Text = profile.ContactNumber ?? "—";
        EmailText.Text = profile.Email ?? "—";
        AddressText.Text = profile.Address ?? "—";
        AcquiredText.Text = profile.AcquiredDate?.ToString("MMMM d, yyyy") ?? "—";
        CapacityText.Text = profile.Capacity.ToString();
        InterredText.Text = $"{profile.InterredCount} (available: {Math.Max(0, profile.Capacity-profile.InterredCount)})";
        RemarksText.Text = profile.CustomerRemarks ?? "—";
        IntermentSummaryText.Text = $"Interred persons ({profile.InterredCount})";
        InterredNamesList.ItemsSource = profile.CompletedInterments.Count == 0
            ? new[] { "No completed interments recorded." }
            : profile.CompletedInterments.Select((item, index) => $"{index + 1}. {item.Display}").ToList();
        ScheduleSummaryText.Text = $"Scheduled interments ({profile.ScheduledInterments.Count})";
        ScheduledIntermentsList.ItemsSource = profile.ScheduledInterments.Count == 0
            ? new[] { "No pending interments scheduled." }
            : profile.ScheduledInterments.Select(x => x.Display).ToList();
    }

    private async void EditProfile_Click(object sender, RoutedEventArgs e)
    {
        var edit = new CustomerEditWindow(_records, _user, _profile) { Owner = this };
        if (edit.ShowDialog() != true) return;
        _profile = await _records.GetNicheProfileAsync(_profile.NicheCode);
        Populate(_profile);
    }

    private async void FutureTransaction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string action }) return;
        if (action == "statement")
        {
            var organization=await _records.GetOrganizationAsync();
            new AccountWindow(_financial, _user, _profile.NicheCode,organization) { Owner = this }.ShowDialog();
            return;
        }
        if(action=="history")
        {
            var organization=await _records.GetOrganizationAsync();
            new TransactionHistoryWindow(_financial,_user,_profile.NicheCode,organization){Owner=this}.ShowDialog();
            return;
        }
        var kind = action switch
        {
            "charge" => TransactionKind.Charge,
            "payment" => TransactionKind.Payment,
            "donation" => TransactionKind.Donation,
            _ => throw new InvalidOperationException("Unknown transaction option.")
        };
        var receiptOrganization=await _records.GetOrganizationAsync();
        new TransactionEntryWindow(_financial, _user, _profile.NicheCode, kind,receiptOrganization) { Owner = this }.ShowDialog();
    }

    private void Interment_Click(object sender, RoutedEventArgs e)
    {
        RequestedIntermentNiche = _profile.NicheCode;
        DialogResult = true;
    }

    private async void VerifyAcquisition_Click(object sender,RoutedEventArgs e)
    {
        var dialog=new AcquisitionVerificationWindow(_financial,_user,_profile.NicheCode){Owner=this};if(dialog.ShowDialog()!=true)return;VerifyAcquisitionButton.Visibility=Visibility.Collapsed;MessageBox.Show("The acquisition payment was verified. Any verified outstanding balance was recorded as an opening acquisition receivable.","Verification completed",MessageBoxButton.OK,MessageBoxImage.Information);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
