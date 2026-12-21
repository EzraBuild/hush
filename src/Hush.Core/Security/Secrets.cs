using System.Runtime.InteropServices;
using System.Text;

namespace Hush.Core.Security;

/// <summary>
/// Encrypts small secrets (the calendar link, the cached calendar) with Windows DPAPI for the current user:
/// only this Windows account on this PC can read them back. No keys are stored by Hush.
/// </summary>
public static class Secrets
{
    private static readonly byte[] Entropy = "Hush.calendar.v1"u8.ToArray();

    public static byte[] Protect(string text) => Crypt(Encoding.UTF8.GetBytes(text), protect: true)
        ?? throw new InvalidOperationException("Windows couldn't encrypt the data.");

    /// <summary>Null when the data can't be decrypted (another user, another PC, or damaged).</summary>
    public static string? Unprotect(byte[] data)
    {
        var plain = Crypt(data, protect: false);
        return plain is null ? null : Encoding.UTF8.GetString(plain);
    }

    private static byte[]? Crypt(byte[] input, bool protect)
    {
        var inBlob = Blob.From(input);
        var entropy = Blob.From(Entropy);
        try
        {
            var ok = protect
                ? CryptProtectData(ref inBlob, "Hush", ref entropy, IntPtr.Zero, IntPtr.Zero, 0x1 /* UI_FORBIDDEN */, out var outBlob)
                : CryptUnprotectData(ref inBlob, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, 0x1, out outBlob);
            if (!ok)
            {
                return null;
            }

            try
            {
                var result = new byte[outBlob.Size];
                Marshal.Copy(outBlob.Data, result, 0, outBlob.Size);
                return result;
            }
            finally
            {
                LocalFree(outBlob.Data);
            }
        }
        finally
        {
            inBlob.Free();
            entropy.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int Size;
        public IntPtr Data;

        public static Blob From(byte[] bytes)
        {
            var blob = new Blob { Size = bytes.Length, Data = Marshal.AllocHGlobal(Math.Max(1, bytes.Length)) };
            Marshal.Copy(bytes, 0, blob.Data, bytes.Length);
            return blob;
        }

        public readonly void Free() => Marshal.FreeHGlobal(Data);
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref Blob dataIn, string description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref Blob dataIn, IntPtr description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);
}
