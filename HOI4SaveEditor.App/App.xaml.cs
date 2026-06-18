using System.Windows;
using System.Windows.Threading;

namespace HOI4SaveEditor.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private static int _fatalErrorAlreadyReported;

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
        e.Handled = true;

        if (Interlocked.Exchange(ref _fatalErrorAlreadyReported, 1) != 0)
        {
            return;
        }

        AppLogger.Error(e.Exception, "Unhandled dispatcher exception");
        ShowFatalErrorMessage(e.Exception);
        Current.Shutdown(1);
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

    private static void ShowFatalErrorMessage(Exception exception)
    {
        var rootException = exception.GetBaseException();
        var message =
            "Возникла критическая ошибка интерфейса. Приложение будет закрыто, чтобы не показывать повторяющиеся окна.\n\n" +
            $"Тип: {rootException.GetType().Name}\n" +
            $"Ошибка: {rootException.Message}\n\n" +
            $"Лог: {AppLogger.LogFilePath}";

        MessageBox.Show(
            message,
            "Критическая ошибка HOI4 Save Editor",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
