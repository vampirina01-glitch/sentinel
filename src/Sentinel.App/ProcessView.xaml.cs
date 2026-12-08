using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Sentinel.Core.Processes;

namespace Sentinel.App;

public partial class ProcessView : UserControl
{
    private readonly ProcessMonitor _monitor = new();
    private readonly ProcessPriorityController _controller = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private IReadOnlyList<ProcessSnapshot> _rows = Array.Empty<ProcessSnapshot>();
    private bool _refreshing;
    private bool _closed;

    public ProcessView()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) => { _timer.Start(); await RefreshAsync(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    public IReadOnlyList<string> Close()
    {
        _closed = true;
        _timer.Stop();
        return _controller.RestoreAll();
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        Search.Clear();
        Search.Focus();
    }

    private async Task RefreshAsync()
    {
        if (_refreshing || _closed) return;
        _refreshing = true;
        try
        {
            var rows = await Task.Run(_monitor.Sample);
            if (_closed) return;
            _rows = rows;
            ApplyFilter();
        }
        catch (Exception ex) { Status.Text = $"Lecture impossible : {ex.Message}"; }
        finally { _refreshing = false; }
    }

    private void ApplyFilter()
    {
        if (Processes is null) return;
        var selected = Processes.SelectedItem as ProcessSnapshot;
        var sorting = Processes.Items.SortDescriptions.ToList();
        string filter = Search.Text.Trim();
        var rows = _rows.Where(p => p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || p.Pid.ToString().Contains(filter)).ToList();
        Processes.ItemsSource = rows;
        ListSummary.Text = rows.Count == 0 ? "Aucun processus ne correspond à cette recherche."
            : $"{rows.Count} processus affiché(s) sur {_rows.Count} accessibles.";
        foreach (var sort in sorting)
            Processes.Items.SortDescriptions.Add(sort);
        Processes.SelectedItem = rows.FirstOrDefault(p => p.Pid == selected?.Pid && p.StartTimeUtc == selected.StartTimeUtc);
    }

    private void Search_Changed(object sender, TextChangedEventArgs e) => ApplyFilter();
    private async void Reduce_Click(object sender, RoutedEventArgs e) => await ChangeAsync(true);
    private async void Restore_Click(object sender, RoutedEventArgs e) => await ChangeAsync(false);

    private async Task ChangeAsync(bool reduce)
    {
        if (Processes.SelectedItem is not ProcessSnapshot row)
        {
            Status.Text = "Sélectionnez un processus dans la liste.";
            return;
        }
        try
        {
            if (reduce) _controller.Reduce(row); else _controller.Restore(row);
            Status.Text = $"{row.Name} (PID {row.Pid}) : demande traitée. {_controller.ModifiedCount} priorité(s) modifiée(s).";
            await RefreshAsync();
        }
        catch (Exception ex) { Status.Text = $"Action impossible : {ex.Message}"; }
    }

    private async void RestoreAll_Click(object sender, RoutedEventArgs e)
    {
        var errors = _controller.RestoreAll();
        Status.Text = errors.Count == 0 ? "Toutes les priorités suivies ont été restaurées."
            : string.Join(" • ", errors);
        await RefreshAsync();
    }
}
