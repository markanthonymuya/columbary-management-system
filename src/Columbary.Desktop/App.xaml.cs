using Columbary.Application;
using Columbary.Infrastructure;
using System.IO;
using System.Windows;

namespace Columbary.Desktop;

public partial class App : System.Windows.Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler((sender,_)=>{if(sender is Window window)InurnmentTerminology.Apply(window);}));
        EventManager.RegisterClassHandler(typeof(Window),System.Windows.Input.Keyboard.PreviewKeyDownEvent,
            new System.Windows.Input.KeyEventHandler((sender,args)=>{
                if(args.Key==System.Windows.Input.Key.Escape&&sender is Window{Owner:not null} window)
                {args.Handled=true;window.Close();}
            }));
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            var dataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ColumbaryManagementSystem");
            var databasePath = Path.Combine(dataDirectory, "columbary.db");
            var googleOAuthClientPath = Path.Combine(AppContext.BaseDirectory, "google-oauth-client.json");
            IUserAccountService userAccounts = new LocalUserAccountService(databasePath, googleOAuthClientPath);
            await userAccounts.EnsureReadyAsync();
            var login = new LoginWindow(userAccounts);
            if (login.ShowDialog() != true || login.AuthenticatedUser is null) { Shutdown(); return; }
            var user = login.AuthenticatedUser;
            ICoreRecordsService records = new CoreRecordsService(databasePath);
            IFinancialService financial = new FinancialService(databasePath);
            IAnnualMaintenanceRecordsService annual = new AnnualMaintenanceRecordsService(databasePath);
            IVoucherService vouchers = new VoucherService(databasePath);
            IReportService reports = new ReportService(databasePath);
            IBackupService backups = new BackupService(databasePath,Path.Combine(dataDirectory,"print-templates.json"));
            await new AccountingService(databasePath).EnsureReadyAsync();
            await records.EnsureFirstRunAsync(user);
            var mainWindow = new MainWindow(records, financial, annual, vouchers, reports, backups, userAccounts, user, databasePath);
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWindow.Show();
            mainWindow.WindowState = WindowState.Maximized;
            _ = mainWindow.Dispatcher.BeginInvoke(() => mainWindow.WindowState = WindowState.Maximized,
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            NativeWindowActivation.BringToFront(mainWindow);
            if(user.Role==Columbary.Domain.UserRole.Administrator)
            {
                _=mainWindow.Dispatcher.BeginInvoke(async()=>
                {
                    try
                    {
                        IJournalCorrectionService correctionService=new JournalCorrectionService(databasePath);
                        var proposed=await correctionService.PreviewAsync();
                        if(proposed.Count>0)
                            new JournalCorrectionPreviewWindow(correctionService,user,proposed){Owner=mainWindow}.ShowDialog();
                    }
                    catch(Exception correctionError)
                    {
                        MessageBox.Show(correctionError.Message,"Unable to preview accounting corrections",MessageBoxButton.OK,MessageBoxImage.Warning);
                    }
                },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(exception.Message, "Unable to start Columbary Management System",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
