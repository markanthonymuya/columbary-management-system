using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Columbary.Application;

namespace Columbary.Desktop;

public partial class InventoryEditWindow : Window
{
    private readonly IAccountingService _service;
    private readonly AuthenticatedUser _user;
    private readonly InventoryMovementItem _item;

    public InventoryEditWindow(IAccountingService service, AuthenticatedUser user, InventoryMovementItem item)
    {
        _service = service; _user = user; _item = item;
        InitializeComponent();
        DateBox.SelectedDate = item.Date.ToDateTime(TimeOnly.MinValue);
        TypeBox.SelectedItem = TypeBox.Items.OfType<ComboBoxItem>().First(x => x.Content?.ToString() == item.MovementType);
        QuantityBox.Text = item.Quantity.ToString(CultureInfo.CurrentCulture);
        CostBox.Text = item.UnitCost.ToString("N2", CultureInfo.CurrentCulture);
        ReferenceBox.Text = item.Reference ?? "";
        if (item.Posted) { IsEnabled = false; Loaded += (_, _) => { MessageBox.Show("This sale is already included in a posted month-end journal and cannot be edited.", "Inventory", MessageBoxButton.OK, MessageBoxImage.Information); Close(); }; }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var date = DateOnly.FromDateTime(DateBox.SelectedDate ?? throw new InvalidOperationException("Select the movement date."));
            var type = (TypeBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? throw new InvalidOperationException("Select the movement type.");
            if (!int.TryParse(QuantityBox.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var quantity)) throw new InvalidOperationException("Enter a valid whole-number quantity.");
            decimal? cost = decimal.TryParse(CostBox.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsed) ? parsed : null;
            await _service.UpdateInventoryMovementAsync(_item.Id, date, type, quantity, cost, ReferenceBox.Text, _user);
            DialogResult = true;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Edit inventory movement", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
