using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MChub.Desktop;

/// <summary>系统/进程内存占用：系统物理内存用 GlobalMemoryStatusEx，进程用 WorkingSet64。</summary>
internal static class SystemMemoryInfo
{
    private const long Mb = 1024L * 1024L;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    /// <summary>系统物理内存总量（MB）。</summary>
    public static long TotalPhysicalMemoryMb()
    {
        try
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref status) && status.TotalPhys > 0)
            {
                return (long)(status.TotalPhys / (ulong)Mb);
            }
        }
        catch
        {
            // 退回托管估算
        }

        try
        {
            // 兜底：GC 报告的是可用物理内存上限，精度不如 Win32 API
            return GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / Mb;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>进程内存占用（WorkingSet MB）；进程已退出/不可访问时返回 0。</summary>
    public static long WorkingSetMb(Process? process)
    {
        if (process is null)
        {
            return 0;
        }

        try
        {
            if (process.HasExited)
            {
                return 0;
            }

            process.Refresh();
            return process.WorkingSet64 / Mb;
        }
        catch
        {
            return 0;
        }
    }
}
