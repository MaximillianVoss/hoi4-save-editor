using System.Windows;
using System.Windows.Threading;

namespace HOI4SaveEditor.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppLogger.Info("Application startup", ("Version", typeof(App).Assembly.GetName().Version));

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppLogger.Info("Application exit", ("Code", e.ApplicationExitCode));
        base.OnExit(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLogger.Error(e.Exception, "Unhandled dispatcher exception");
        MessageBox.Show(
            $"Произошла необработанная ошибка. Подробности записаны в лог:\n{AppLogger.LogFilePath}",
            "Ошибка HOI4 Save Editor",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            AppLogger.Error(exception, "Unhandled AppDomain exception", ("IsTerminating", e.IsTerminating));
        }
        else
        {
            AppLogger.Info("Unhandled AppDomain non-exception", ("Value", e.ExceptionObject));
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        AppLogger.Error(e.Exception, "Unobserved task exception");
        e.SetObserved();
    }
}
