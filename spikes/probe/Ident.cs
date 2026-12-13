using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Probe;

internal static class Ident
{
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackageFamilyName(IntPtr hProcess, ref uint len, StringBuilder? name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref uint size);

    public static (string path, string? family) Of(uint pid)
    {
        var h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (h == IntPtr.Zero) return ("(no access)", null);
        try
        {
            var sb = new StringBuilder(1024); uint size = 1024;
            var path = QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : "?";
            uint len = 0;
            string? fam = null;
            if (GetPackageFamilyName(h, ref len, null) == 122) // ERROR_INSUFFICIENT_BUFFER
            {
                var f = new StringBuilder((int)len);
                if (GetPackageFamilyName(h, ref len, f) == 0) fam = f.ToString();
            }
            return (path, fam);
        }
        finally { CloseHandle(h); }
    }

    public static void Print(string nameFilter)
    {
        foreach (var p in Process.GetProcesses().Where(p => p.ProcessName.Contains(nameFilter, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Id))
        {
            var (path, fam) = Of((uint)p.Id);
            Console.WriteLine($"{p.Id,-6} {p.ProcessName,-22} pkg={fam ?? "-",-45} {path}");
        }
    }
}
