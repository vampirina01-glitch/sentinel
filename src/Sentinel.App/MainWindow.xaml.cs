using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sentinel.App.ViewModels;

namespace Sentinel.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private DiskHealthView? _diskHealth;
    private ProcessView? _processes;
    private readonly Stack<string> _back = new();
    private readonly Stack<string> _forward = new();
    private string _section = "home";

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        UpdateNavigation();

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

    private async void Reserve_Click(object sender, RoutedEventArgs e) => await _viewModel.CreateReserveAsync();

    private void Folder_Click(object sender, RoutedEventArgs e) => _viewModel.OpenDataFolder();

    private void Dashboard_Click(object sender, RoutedEventArgs e) => Navigate("home");
    private void DiskHealth_Click(object sender, RoutedEventArgs e) => Navigate("health");
    private void Processes_Click(object sender, RoutedEventArgs e) => Navigate("processes");
    private void DismissFeedback_Click(object sender, RoutedEventArgs e) => _viewModel.ClearActionFeedback();

    private void Navigate(string section)
    {
        if (section == _section) return;
        _back.Push(_section);
        _forward.Clear();
        ShowSection(section);
    }

    private void Back_Click(object sender, RoutedEventArgs e) => GoBack();
    private void Forward_Click(object sender, RoutedEventArgs e) => GoForward();

    private void GoBack()
    {
        if (!_back.TryPop(out var previous)) return;
        _forward.Push(_section);
        ShowSection(previous);
    }

    private void GoForward()
    {
        if (!_forward.TryPop(out var next)) return;
        _back.Push(_section);
        ShowSection(next);
    }

    private void ShowSection(string section)
    {
        _section = section;
        SectionContent.Content = section switch
        {
            "health" => _diskHealth ??= new DiskHealthView(),
            "processes" => _processes ??= new ProcessView(),
            _ => null
        };
        Dashboard.Visibility = section == "home" ? Visibility.Visible : Visibility.Collapsed;
        SectionViewport.Visibility = section == "home" ? Visibility.Collapsed : Visibility.Visible;
        UpdateNavigation();
        // Évite de laisser le focus sur un contrôle de la page masquée.
        (section switch { "health" => HealthNav, "processes" => ProcessesNav, _ => HomeNav }).Focus();
    }

    private void UpdateNavigation()
    {
        BackButton.IsEnabled = _back.Count > 0;
        ForwardButton.IsEnabled = _forward.Count > 0;
        SectionLabel.Text = _section switch
        {
            "health" => "Santé des disques",
            "processes" => "Processus",
            _ => "Vue d'ensemble"
        };
        Title = $"Sentinel — {SectionLabel.Text}";
        foreach (var (button, section) in new[] { (HomeNav, "home"), (HealthNav, "health"), (ProcessesNav, "processes") })
        {
            button.Background = section == _section ? new SolidColorBrush(Color.FromRgb(227, 223, 213)) : Brushes.Transparent;
            button.FontWeight = section == _section ? FontWeights.SemiBold : FontWeights.Normal;
            System.Windows.Automation.AutomationProperties.SetItemStatus(button,
                section == _section ? "Page active" : "");
        }
    }

    private void Navigation_KeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers == ModifierKeys.Alt && key == Key.Left)
        {
            GoBack(); e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && key == Key.Right)
        {
            GoForward(); e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && key == Key.Home)
        {
            Navigate("home"); e.Handled = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _diskHealth?.Close();
        var errors = _processes?.Close();
        if (errors is { Count: > 0 })
            MessageBox.Show(string.Join(Environment.NewLine, errors), "Priorités non restaurées");
        _ = _viewModel.DisposeAsync();
        base.OnClosed(e);
    }
}
