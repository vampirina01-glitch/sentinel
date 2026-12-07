using System.IO;
using System.Windows;

namespace Sentinel.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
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
}
