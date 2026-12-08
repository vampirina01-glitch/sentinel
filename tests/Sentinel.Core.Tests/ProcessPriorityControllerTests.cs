using System.Diagnostics;
using Sentinel.Core.Processes;

namespace Sentinel.Core.Tests;

public sealed class ProcessPriorityControllerTests : IDisposable
{
    private readonly Process _child = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 60 127.0.0.1 > nul")
    {
        UseShellExecute = false,
        CreateNoWindow = true
    })!;

    private ProcessSnapshot Snapshot() => new(_child.Id, _child.ProcessName,
        _child.StartTime.ToUniversalTime(), null, 0, _child.PriorityClass);

    [Fact]
    public void ReduceAndRestore_PreservesOriginalPriorityAcrossRepeatedRequests()
    {
        var controller = new ProcessPriorityController();
        _child.PriorityClass = ProcessPriorityClass.Normal;
        var row = Snapshot();
        controller.Reduce(row);
        controller.Reduce(row);
        _child.Refresh();
        Assert.Equal(ProcessPriorityClass.BelowNormal, _child.PriorityClass);
        Assert.Equal(1, controller.ModifiedCount);

        Assert.Empty(controller.RestoreAll());
        _child.Refresh();
        Assert.Equal(ProcessPriorityClass.Normal, _child.PriorityClass);
        Assert.Equal(0, controller.ModifiedCount);
    }

    [Fact]
    public void MismatchedStartTime_DoesNotModifyProcess()
    {
        var controller = new ProcessPriorityController();
        var row = Snapshot();
        Assert.Throws<InvalidOperationException>(() => controller.Reduce(row with { StartTimeUtc = DateTime.MinValue }));
        _child.Refresh();
        Assert.Equal(row.Priority, _child.PriorityClass);
        Assert.Equal(0, controller.ModifiedCount);
    }

    [Fact]
    public void Restore_RespectsExternalPriorityChange()
    {
        var controller = new ProcessPriorityController();
        _child.PriorityClass = ProcessPriorityClass.Normal;
        controller.Reduce(Snapshot());
        _child.PriorityClass = ProcessPriorityClass.Idle;
        Assert.Empty(controller.RestoreAll());
        _child.Refresh();
        Assert.Equal(ProcessPriorityClass.Idle, _child.PriorityClass);
    }

    [Fact]
    public void IdleProcess_IsNeverRaisedToBelowNormal()
    {
        var controller = new ProcessPriorityController();
        _child.PriorityClass = ProcessPriorityClass.Idle;
        controller.Reduce(Snapshot());
        _child.Refresh();
        Assert.Equal(ProcessPriorityClass.Idle, _child.PriorityClass);
        Assert.Equal(0, controller.ModifiedCount);
    }

    [Fact]
    public void ExitedProcess_CanBeRemovedFromTracking()
    {
        var controller = new ProcessPriorityController();
        _child.PriorityClass = ProcessPriorityClass.Normal;
        controller.Reduce(Snapshot());
        _child.Kill(entireProcessTree: true);
        _child.WaitForExit();
        Assert.Empty(controller.RestoreAll());
        Assert.Equal(0, controller.ModifiedCount);
    }

    public void Dispose()
    {
        if (!_child.HasExited)
        {
            _child.Kill(entireProcessTree: true);
            _child.WaitForExit();
        }
        _child.Dispose();
    }
}
