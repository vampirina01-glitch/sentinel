using System.Windows;
using Sentinel.App.ViewModels;

namespace Sentinel.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private DiskHealthWindow? _diskHealth;
    private ProcessWindow? _processes;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;

        // Adapte la fenêtre à la zone de travail réelle (écrans 1366x768, 150 %, etc.).
        var work = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(Width, work.Width - 24));
        Height = Math.Max(MinHeight, Math.Min(Height, work.Height - 24));
        Left = work.Left + (work.Width - Width) / 2;
        Top = work.Top + (work.Height - Height) / 2;

        Loaded += async (_, _) =>
        {
            Activate();
            Topmost = true;
            Topmost = false;
            await _viewModel.StartAsync();
        };
    }

    private async void Start_Click(object sender, RoutedEventArgs e) => await _viewModel.StartAsync();

    private async void Stop_Click(object sender, RoutedEventArgs e) => await _viewModel.StopAsync();

    private void Report_Click(object sender, RoutedEventArgs e) => _viewModel.GenerateReport();

    private void Reserve_Click(object sender, RoutedEventArgs e) => _viewModel.CreateReserve();

    private void Folder_Click(object sender, RoutedEventArgs e) => _viewModel.OpenDataFolder();

    private void DiskHealth_Click(object sender, RoutedEventArgs e)
    {
        if (_diskHealth is not null) { _diskHealth.Activate(); return; }
        _diskHealth = new DiskHealthWindow { Owner = this };
        _diskHealth.Closed += (_, _) => _diskHealth = null;
        _diskHealth.Show();
    }

    private void Processes_Click(object sender, RoutedEventArgs e)
    {
        if (_processes is not null) { _processes.Activate(); return; }
        _processes = new ProcessWindow { Owner = this };
        _processes.Closed += (_, _) => _processes = null;
        _processes.Show();
    }

    protected override void OnClosed(EventArgs e)
    {
        _ = _viewModel.DisposeAsync();
        base.OnClosed(e);
    }
}
