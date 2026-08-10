namespace Columbary.Desktop;

internal static class AccountingDataChanged
{
    public static event EventHandler? Changed;
    public static void Notify()=>Changed?.Invoke(null,EventArgs.Empty);
}
