using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace WinDisplay.Services;

public sealed record PcStats(int Cpu, int Ram, int Gpu, int Disk, double Up, double Down, int RamUsedMb, int RamTotalMb, long Uptime);

/// <summary>Uso di CPU, RAM, GPU, disco e rete (da chiamare a intervalli regolari, es. ogni 2 s).</summary>
public sealed class StatsCollector
{
    [StructLayout(LayoutKind.Sequential)]
    struct FILETIME { public uint Low, High; public ulong Value => ((ulong)High << 32) | Low; }

    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    ulong _idle, _kernel, _user;
    long _rx, _tx;
    DateTime _netAt;
    List<PerformanceCounter>? _gpu;
    DateTime _gpuAt;
    bool _gpuFailed;

    public PcStats Sample()
    {
        // CPU
        int cpu = 0;
        if (GetSystemTimes(out var i, out var k, out var u))
        {
            ulong di = i.Value - _idle, dk = k.Value - _kernel, du = u.Value - _user;
            if (_idle != 0 && dk + du > 0) cpu = (int)Math.Round(100.0 * (dk + du - di) / (dk + du));
            _idle = i.Value; _kernel = k.Value; _user = u.Value;
        }

        // RAM
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        GlobalMemoryStatusEx(ref m);
        int totalMb = (int)(m.ullTotalPhys / 1048576), usedMb = (int)((m.ullTotalPhys - m.ullAvailPhys) / 1048576);

        // disco di sistema
        int disk = -1;
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            disk = (int)Math.Round(100.0 * (d.TotalSize - d.TotalFreeSpace) / d.TotalSize);
        }
        catch { }

        // rete
        double up = 0, down = 0;
        try
        {
            long rx = 0, tx = 0;
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var s = ni.GetIPStatistics();
                rx += s.BytesReceived;
                tx += s.BytesSent;
            }
            var now = DateTime.UtcNow;
            if (_netAt != default)
            {
                double secs = (now - _netAt).TotalSeconds;
                if (secs > 0)
                {
                    down = Math.Max(0, (rx - _rx) / secs);
                    up = Math.Max(0, (tx - _tx) / secs);
                }
            }
            _rx = rx; _tx = tx; _netAt = now;
        }
        catch { }

        return new PcStats(Math.Clamp(cpu, 0, 100), (int)m.dwMemoryLoad, Gpu(), disk, up, down, usedMb, totalMb,
            Environment.TickCount64 / 1000);
    }

    /// <summary>GPU: somma dei motori "3D" dai contatori "GPU Engine" (Windows 10 1709+).</summary>
    int Gpu()
    {
        if (_gpuFailed) return -1;
        try
        {
            if (_gpu == null || (DateTime.UtcNow - _gpuAt).TotalSeconds > 20)
            {
                _gpu?.ForEach(c => c.Dispose());
                var cat = new PerformanceCounterCategory("GPU Engine");
                _gpu = cat.GetInstanceNames().Where(n => n.EndsWith("engtype_3D"))
                    .Select(n => new PerformanceCounter("GPU Engine", "Utilization Percentage", n, true)).ToList();
                _gpu.ForEach(c => c.NextValue());
                _gpuAt = DateTime.UtcNow;
                return 0;
            }
            float sum = 0;
            foreach (var c in _gpu)
                try { sum += c.NextValue(); } catch { }
            return (int)Math.Clamp(Math.Round(sum), 0, 100);
        }
        catch
        {
            _gpuFailed = true;
            return -1;
        }
    }
}
