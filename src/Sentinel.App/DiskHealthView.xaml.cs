using System.Windows;
using System.Windows.Controls;
using Sentinel.Core.Smart;

namespace Sentinel.App;

public partial class DiskHealthView : UserControl
{
    private bool _busy;
    private bool _closed;
    private bool _initialized;

    public DiskHealthView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (_initialized) return;
            _initialized = true;
            await LoadDisksAsync();
        };
    }

    public void Close() => _closed = true;

    private async void Rescan_Click(object sender, RoutedEventArgs e) => await LoadDisksAsync();

    private async Task LoadDisksAsync()
    {
        if (_busy || _closed) return;
        int? selected = (Disks.SelectedItem as DiskIdentity)?.Number;
        SetBusy(true);
        Summary.Text = "Inventaire des disques…";
        Identity.Text = "";
        Counters.Text = "";
        Attributes.ItemsSource = null;
        Disks.ItemsSource = null;
        try
        {
            var disks = await Task.Run(DiskInventory.Read);
            if (_closed) return;
            Disks.ItemsSource = disks;
            Summary.Text = disks.Count == 0 ? "Aucun disque accessible." : "Sélectionnez un disque.";
        }
        catch (Exception ex) { Summary.Text = $"Inventaire indisponible : {ex.Message}"; }
        finally { SetBusy(false); }
        if (!_closed && Disks.Items.Count > 0)
            Disks.SelectedItem = Disks.Items.Cast<DiskIdentity>().FirstOrDefault(d => d.Number == selected)
                ?? Disks.Items[0];
    }

    private async void Disk_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_busy) await ReadAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (Disks.SelectedItem is DiskIdentity) await ReadAsync();
        else await LoadDisksAsync();
    }

    private async Task ReadAsync()
    {
        if (_busy || Disks.SelectedItem is not DiskIdentity disk) return;
        SetBusy(true);
        Identity.Text = $"{disk.Model} • N° série : {disk.Serial}\nFirmware : {disk.Firmware} • Interface déclarée par Windows : {disk.Interface}";
        Summary.Text = "Lecture SMART en cours…";
        Counters.Text = "";
        Attributes.ItemsSource = null;
        try
        {
            var report = await Task.Run(() => new SmartReader().Read(disk.Number));
            if (_closed) return;
            Attributes.ItemsSource = report.Attributes;
            if (!report.Available)
            {
                Summary.Text = $"Santé indéterminée — {report.Error}";
                return;
            }
            bool warning = report.ReallocatedSectors > 0 || report.PendingSectors > 0
                || report.UncorrectableSectors > 0 || report.CrcErrors > 0;
            Summary.Text = warning ? "Vigilance : compteurs d'erreurs SMART non nuls."
                : "Attributs lus — aucun défaut dans les compteurs disponibles (diagnostic partiel).";
            string Value(long? value) => value?.ToString("N0") ?? "n/d";
            var temperature = report.Attributes.FirstOrDefault(a => a.Id == 194);
            string temp = temperature is null ? "n/d" : $"{temperature.Raw & 0xFF} °C (ATA, selon fabricant)";
            Counters.Text = $"Température : {temp} • Heures de fonctionnement : {Value(report.PowerOnHours)}\n"
                + $"Secteurs réalloués : {Value(report.ReallocatedSectors)} • En attente : {Value(report.PendingSectors)}\n"
                + $"Incorrigibles : {Value(report.UncorrectableSectors)} • Erreurs CRC : {Value(report.CrcErrors)}\n"
                + $"Dernière lecture : {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) { Summary.Text = $"Lecture indisponible : {ex.Message}"; }
        finally { SetBusy(false); }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        Disks.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
        RescanButton.IsEnabled = !busy;
    }
}
