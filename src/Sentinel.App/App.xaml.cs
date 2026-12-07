using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Sentinel.App;

public partial class App : Application
{
    private const string SingleInstanceName = @"Local\Sentinel.Gui.v1";

    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceName, out bool createdNew);
        if (!createdNew)
        {
            ActivateExistingWindow();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Sentinel");
                Directory.CreateDirectory(directory);
                File.AppendAllText(
                    Path.Combine(directory, "ui-crash.log"),
                    $"{DateTime.Now:O} {args.Exception}{Environment.NewLine}");
            }
            catch
            {
                // Journalisation best-effort.
            }

            MessageBox.Show(
                args.Exception.Message,
                "Sentinel — erreur",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        base.OnStartup(e);
    }

    private static void ActivateExistingWindow()
    {
        try
        {
            int currentId = Environment.ProcessId;
            foreach (var process in Process.GetProcessesByName("Sentinel.App"))
            {
                if (process.Id == currentId || process.MainWindowHandle == IntPtr.Zero)
                    continue;

                ShowWindow(process.MainWindowHandle, 9); // SW_RESTORE
                SetForegroundWindow(process.MainWindowHandle);
                return;
            }
        }
        catch
        {
            // Activation best-effort.
        }
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
