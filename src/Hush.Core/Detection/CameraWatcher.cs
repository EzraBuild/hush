using System.Runtime.InteropServices;
using Hush.Core.Audio;
using Hush.Core.Diagnostics;
using Hush.Core.Interop;

namespace Hush.Core.Detection;

/// <summary>
/// Reports which apps are streaming a camera, using Media Foundation's sensor activity monitor
/// (event-driven). Only streaming counts: browsers briefly open cameras to list them.
/// </summary>
internal sealed class CameraWatcher : IMFSensorActivitiesReportCallback, IDisposable
{
    private readonly AudioThread _thread;
    private readonly AppNamer _namer;
    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private IMFSensorActivityMonitor? _monitor;
    private bool _mfStarted;

    public CameraWatcher(AudioThread thread, AppNamer namer)
    {
        _thread = thread;
        _namer = namer;
    }

    /// <summary>The full list of apps streaming a camera. Raised on the audio thread.</summary>
    public event Action<IReadOnlyList<CameraUse>>? Changed;

    /// <summary>False when this Windows can't report camera use (camera state then shows as unknown).</summary>
    public bool Available { get; private set; }

    /// <summary>Call on the audio thread.</summary>
    public void Start()
    {
        try
        {
            Marshal.ThrowExceptionForHR(SensorActivity.MFStartup(SensorActivity.MfVersion, 0));
            _mfStarted = true;
            Marshal.ThrowExceptionForHR(SensorActivity.MFCreateSensorActivityMonitor(this, out var monitor));
            _monitor = monitor;
            Marshal.ThrowExceptionForHR(_monitor.Start());
            Available = true;
            Log.Info("Camera monitor started");
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException)
        {
            Available = false;
            Log.Warn($"Camera detection is unavailable on this PC: {ex.Message}");
        }
    }

    public int OnActivitiesReport(IMFSensorActivitiesReport report)
    {
        // The report is only valid during this call: copy what we need, then hand off.
        var raw = new List<(uint Pid, string Device)>();
        try
        {
            if (report.GetCount(out var count) == 0)
            {
                for (uint i = 0; i < count; i++)
                {
                    if (report.GetActivityReport(i, out var device) != 0)
                    {
                        continue;
                    }

                    var name = SensorActivity.ReadString((buffer, chars) => device.GetFriendlyName(buffer, chars, out _));
                    if (device.GetProcessCount(out var processes) == 0)
                    {
                        for (uint j = 0; j < processes; j++)
                        {
                            if (device.GetProcessActivity(j, out var activity) == 0
                                && activity.GetStreamingState(out var streaming) == 0 && streaming
                                && activity.GetProcessId(out var pid) == 0 && pid != _ownProcessId)
                            {
                                raw.Add((pid, string.IsNullOrEmpty(name) ? "Camera" : name));
                            }
                        }
                    }
                }
            }
        }
        catch (COMException ex)
        {
            Log.Warn($"Couldn't read a camera report ({ex.HResult:X8})");
            return 0;
        }

        _thread.Post(() =>
        {
            var uses = raw.Select(r =>
            {
                var who = _namer.Identify(r.Pid);
                return new CameraUse(who.Name, who.ExeName, r.Device);
            }).ToList();
            Changed?.Invoke(uses);
        });
        return 0;
    }

    /// <summary>Call on the audio thread.</summary>
    public void Dispose()
    {
        try
        {
            _monitor?.Stop();
        }
        catch (COMException)
        {
        }

        CoreAudio.Release(_monitor);
        _monitor = null;
        if (_mfStarted)
        {
            SensorActivity.MFShutdown();
            _mfStarted = false;
        }
    }
}
