using System.Windows;
using System.Windows.Controls;
using Columbary.Domain;

namespace Columbary.Desktop;

public partial class TransactionEntryWindow
{
    private bool _detailModeApplied;

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        RemoveReceiptHint();
        if (_detailModeApplied || _editing is null) return;
        _detailModeApplied = true;
        TitleText.Text = "Transaction Details";
        StatementButton.Visibility = _editing.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance
            && _organization is not null ? Visibility.Visible : Visibility.Collapsed;
        EditButton.Visibility = Visibility.Visible;
        CancelDocumentButton.Visibility = _user.Role == UserRole.Administrator && _editing.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance
            ? Visibility.Visible : Visibility.Collapsed;
        DeleteDocumentButton.Visibility = _user.Role == UserRole.Administrator && _editing.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance
            ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.Visibility = Visibility.Collapsed;
        SavePrintButton.Visibility = Visibility.Collapsed;
        if (_receiptBreakdownActions is not null) _receiptBreakdownActions.Visibility = Visibility.Collapsed;
        SetTransactionInputsEnabled(false);
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        SetTransactionInputsEnabled(true);
        EditButton.Visibility = Visibility.Collapsed;
        SaveButton.Visibility = Visibility.Visible;
        if (_receiptBreakdownActions is not null) _receiptBreakdownActions.Visibility = Visibility.Visible;
        SavePrintButton.Visibility = _editing?.Kind is TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance
            && _organization is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void CancelDocument_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_editing is null) return;
            var prompt = new TextPromptWindow("Cancel Receipt", $"Reason for cancelling {_editing.ReceiptNumber}") { Owner = this };
            if (prompt.ShowDialog() != true) return;
            if (MessageBox.Show($"Mark {_editing.ReceiptNumber} as CANCELLED?\n\nIt will remain in the register with zero effective value, and its number cannot be reused.", "Confirm cancellation", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await _financial.CancelReceiptAsync(_editing.Id, prompt.Value, _user);
            AccountingDataChanged.Notify();
            DialogResult = true;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Unable to cancel receipt", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void DeleteDocument_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_editing is null) return;
            var prompt = new TextPromptWindow("Delete Receipt", $"Reason for deleting {_editing.ReceiptNumber}") { Owner = this };
            if (prompt.ShowDialog() != true) return;
            if (MessageBox.Show($"Permanently delete {_editing.ReceiptNumber}?\n\nIts receipt lines and linked journals will be removed. The AR number will then be available for reuse.", "Confirm permanent deletion", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await _financial.DeleteTransactionAsync(_editing.Id, prompt.Value, _user);
            AccountingDataChanged.Notify();
            DialogResult = true;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Unable to delete receipt", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void SetTransactionInputsEnabled(bool enabled)
    {
        DatePicker.IsEnabled = enabled;
        AccountCodeCombo.IsEnabled = enabled;
        AmountBox.IsEnabled = enabled;
        ReceiptBox.IsEnabled = enabled;
        DescriptionBox.IsEnabled = enabled;
        TrustSplitCheck.IsEnabled = enabled;
        RecoveryAccountCombo.IsEnabled = enabled;
        RecoveryAmountBox.IsEnabled = enabled;
        TrustAccountCombo.IsEnabled = enabled;
        TrustAmountBox.IsEnabled = enabled;
        if (_receiptBreakdownPanel is not null) _receiptBreakdownPanel.IsEnabled = enabled;
    }
}
