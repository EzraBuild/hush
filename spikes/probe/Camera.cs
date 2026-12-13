using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Probe;

// From mfidl.h (Windows SDK). Media Foundation sensor activity: which process streams which camera.
[ComImport, Guid("de5072ee-dbe3-46dc-8a87-b6f631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSensorActivitiesReportCallback
{
    [PreserveSig] int OnActivitiesReport(IMFSensorActivitiesReport report);
}

[ComImport, Guid("d0cef145-b3f4-4340-a2e5-7a5080ca05cb"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSensorActivityMonitor
{
    [PreserveSig] int Start();
    [PreserveSig] int Stop();
}

[ComImport, Guid("683f7a5e-4a19-43cd-b1a9-dbf4ab3f7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSensorActivitiesReport
{
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int GetActivityReport(uint index, out IMFSensorActivityReport report);
    [PreserveSig] int GetActivityReportByDeviceName([MarshalAs(UnmanagedType.LPWStr)] string symbolicName, out IMFSensorActivityReport report);
}

[ComImport, Guid("3e8c4be1-a8c2-4528-90de-2851bde5fead"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSensorActivityReport
{
    [PreserveSig] int GetFriendlyName(IntPtr buffer, uint cch, out uint written);
    [PreserveSig] int GetSymbolicLink(IntPtr buffer, uint cch, out uint written);
    [PreserveSig] int GetProcessCount(out uint count);
    [PreserveSig] int GetProcessActivity(uint index, out IMFSensorProcessActivity activity);
}

[ComImport, Guid("39dc7f4a-b141-4719-813c-a7f46162a2b8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMFSensorProcessActivity
{
    [PreserveSig] int GetProcessId(out uint pid);
    [PreserveSig] int GetStreamingState([MarshalAs(UnmanagedType.Bool)] out bool streaming);
    [PreserveSig] int GetStreamingMode(out int mode);
    [PreserveSig] int GetReportTime(out long fileTime);
}

internal sealed class CameraWatcher : IMFSensorActivitiesReportCallback
{
    [DllImport("mfsensorgroup.dll", ExactSpelling = true)]
    static extern int MFCreateSensorActivityMonitor(IMFSensorActivitiesReportCallback callback, out IMFSensorActivityMonitor monitor);
    [DllImport("mfplat.dll", ExactSpelling = true)]
    static extern int MFStartup(uint version, uint flags);

    readonly Func<string> _t;
    IMFSensorActivityMonitor? _monitor;
    public CameraWatcher(Func<string> t) { _t = t; }

    public void Start()
    {
        Marshal.ThrowExceptionForHR(MFStartup(0x00020070, 0));
        Marshal.ThrowExceptionForHR(MFCreateSensorActivityMonitor(this, out _monitor));
        Marshal.ThrowExceptionForHR(_monitor.Start());
    }

    public void Stop() => _monitor?.Stop();

    static string Str(Func<IntPtr, uint, int> get)
    {
        var buf = Marshal.AllocHGlobal(1024 * 2);
        try { return get(buf, 1024) == 0 ? Marshal.PtrToStringUni(buf) ?? "" : "?"; }
        finally { Marshal.FreeHGlobal(buf); }
    }

    public int OnActivitiesReport(IMFSensorActivitiesReport report)
    {
        report.GetCount(out var n);
        Console.WriteLine($"{_t()} camera report: {n} device(s)");
        for (uint i = 0; i < n; i++)
        {
            report.GetActivityReport(i, out var r);
            var name = Str((b, c) => r.GetFriendlyName(b, c, out _));
            r.GetProcessCount(out var pc);
            Console.WriteLine($"   {name}: {pc} process(es)");
            for (uint j = 0; j < pc; j++)
            {
                r.GetProcessActivity(j, out var a);
                a.GetProcessId(out var pid);
                a.GetStreamingState(out var streaming);
                a.GetStreamingMode(out var mode);
                string pname;
                try { pname = Process.GetProcessById((int)pid).ProcessName; } catch { pname = "?"; }
                Console.WriteLine($"     pid={pid} {pname} streaming={streaming} mode={(mode == 0 ? "controller" : "shared")}");
            }
        }
        return 0;
    }
}
