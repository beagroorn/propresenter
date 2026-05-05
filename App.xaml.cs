namespace PropresenterNext;

public partial class App : System.Windows.Application
{
    protected override async void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose;
        var progressWindow = new Windows.OperationProgressWindow("Starting Propresenter Next");
        progressWindow.UpdateProgress("Preparing application...", 5);
        progressWindow.Show();

        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);

        var mainWindow = new MainWindow((message, percent) =>
        {
            progressWindow.UpdateProgress(message, percent);
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        });

        progressWindow.UpdateProgress("Opening workspace...", 100);
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);

        MainWindow = mainWindow;
        mainWindow.Show();
        progressWindow.Close();
    }
}
