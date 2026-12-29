using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;
using WinPanel.Model;

namespace WinPanel.Panel;

/// <summary>Canale verso il pannello: righe di testo JSON terminate da \n.</summary>
public abstract class LineTransport : IDisposable
{
    readonly Decoder _dec = Encoding.UTF8.GetDecoder();
    readonly StringBuilder _sb = new();
    readonly SemaphoreSlim _tx = new(1, 1);
    int _closed;

    public abstract string Kind { get; }          // usb, wifi, ble
    public abstract string Description { get; }   // COM5, 192.168.1.50, nome BLE
    public event Action<string>? LineReceived;
    public event Action? Closed;

    protected void Feed(byte[] data, int count)
    {
        var chars = new char[_dec.GetCharCount(data, 0, count)];
        _dec.GetChars(data, 0, count, chars, 0);
        foreach (var c in chars)
        {
            if (c == '\n')
            {
                var line = _sb.ToString().TrimEnd('\r');
                _sb.Clear();
                // sulla USB una riga di log del bootloader senza a capo puo' precedere il JSON
                int j = line.IndexOf("{\"t\":", StringComparison.Ordinal);
                if (j > 0) line = line[j..];
                if (line.StartsWith('{')) LineReceived?.Invoke(line);
            }
            else if (_sb.Length < 1_000_000) _sb.Append(c);
        }
    }

    protected void RaiseClosed()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0) Closed?.Invoke();
    }

    public bool IsClosed => _closed != 0;

    public async Task SendAsync(string line)
    {
        var data = Encoding.UTF8.GetBytes(line + "\n");
        await _tx.WaitAsync();
        try { await WriteAsync(data); }
        catch (Exception ex)
        {
            Log.Write(Loc.T($"{Kind}: errore di invio ({ex.Message})", $"{Kind}: send error ({ex.Message})"));
            RaiseClosed();
            throw;
        }
        finally { _tx.Release(); }
    }

    protected abstract Task WriteAsync(byte[] data);
    public abstract void Dispose();
}

// ===================================================================== USB

public sealed class SerialTransport : LineTransport
{
    readonly SerialPort _port;
    readonly CancellationTokenSource _cts = new();
    public override string Kind => "usb";
    public override string Description => _port.PortName;

    SerialTransport(string name)
    {
        _port = new SerialPort(name, 115200)
        {
            // DTR/RTS bassi: con la USB-Serial-JTAG dell'ESP32-S3 certe combinazioni riavviano la scheda
            DtrEnable = false,
            RtsEnable = false,
            ReadTimeout = SerialPort.InfiniteTimeout,
            WriteTimeout = 3000,
        };
    }

    public static SerialTransport Open(string name)
    {
        var t = new SerialTransport(name);
        t._port.Open();
        t._port.DiscardInBuffer();
        _ = t.ReadLoop();
        return t;
    }

    async Task ReadLoop()
    {
        var buf = new byte[4096];
        try
        {
            var s = _port.BaseStream;
            while (!_cts.IsCancellationRequested)
            {
                int n = await s.ReadAsync(buf, 0, buf.Length, _cts.Token);
                if (n <= 0) break;
                Feed(buf, n);
            }
        }
        catch { }
        RaiseClosed();
    }

    protected override async Task WriteAsync(byte[] data)
    {
        // pezzi da 512 byte: il buffer di ricezione del pannello e' di 4 KB
        for (int off = 0; off < data.Length; off += 512)
            await _port.BaseStream.WriteAsync(data, off, Math.Min(512, data.Length - off));
        await _port.BaseStream.FlushAsync();
    }

    /// <summary>Porte COM delle schede Espressif (VID 303A, USB-Serial-JTAG), poi tutte le altre.</summary>
    public static List<string> CandidatePorts()
    {
        var present = SerialPort.GetPortNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var esp = new List<string>();
        try
        {
            using var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
            if (usb != null)
                foreach (var dev in usb.GetSubKeyNames().Where(n => n.StartsWith("VID_303A", StringComparison.OrdinalIgnoreCase)))
                {
                    using var dk = usb.OpenSubKey(dev);
                    if (dk == null) continue;
                    foreach (var inst in dk.GetSubKeyNames())
                    {
                        using var p = dk.OpenSubKey(inst + @"\Device Parameters");
                        if (p?.GetValue("PortName") is string pn && present.Contains(pn) && !esp.Contains(pn)) esp.Add(pn);
                    }
                }
        }
        catch { }
        return esp;
    }

    public override void Dispose()
    {
        _cts.Cancel();
        try { _port.Close(); } catch { }
        _port.Dispose();
        RaiseClosed();
    }
}

// ===================================================================== WiFi

public sealed record DiscoveredPanel(string Name, string Ip, int Port, string Id, string Fw);

public sealed class TcpTransport : LineTransport
{
    readonly TcpClient _client;
    readonly NetworkStream _stream;
    readonly CancellationTokenSource _cts = new();
    readonly string _host;
    public override string Kind => "wifi";
    public override string Description => _host;

    TcpTransport(TcpClient c, string host)
    {
        _client = c;
        _host = host;
        _stream = c.GetStream();
        _ = ReadLoop();
    }

    public static async Task<TcpTransport> ConnectAsync(string host, int port = 47901)
    {
        var c = new TcpClient { NoDelay = true };
        using var cts = new CancellationTokenSource(4000);
        await c.ConnectAsync(host, port, cts.Token);
        c.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        return new TcpTransport(c, host);
    }

    async Task ReadLoop()
    {
        var buf = new byte[8192];
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                int n = await _stream.ReadAsync(buf, _cts.Token);
                if (n <= 0) break;
                Feed(buf, n);
            }
        }
        catch { }
        RaiseClosed();
    }

    protected override async Task WriteAsync(byte[] data) => await _stream.WriteAsync(data);

    /// <summary>Scoperta: broadcast UDP "WINPANEL?" sulla porta 47900 di tutte le reti.</summary>
    public static async Task<List<DiscoveredPanel>> DiscoverAsync(int timeoutMs = 1500)
    {
        var found = new Dictionary<string, DiscoveredPanel>();
        using var udp = new UdpClient(0) { EnableBroadcast = true };
        var msg = Encoding.ASCII.GetBytes("WINPANEL?");
        var targets = new List<IPAddress> { IPAddress.Broadcast };
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up))
            foreach (var ua in ni.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork))
            {
                var ip = ua.Address.GetAddressBytes();
                var mask = ua.IPv4Mask.GetAddressBytes();
                var b = new byte[4];
                for (int i = 0; i < 4; i++) b[i] = (byte)(ip[i] | ~mask[i]);
                targets.Add(new IPAddress(b));
            }
        foreach (var t in targets.Distinct())
            try { await udp.SendAsync(msg, msg.Length, new IPEndPoint(t, 47900)); } catch { }

        var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < end)
        {
            var left = end - DateTime.UtcNow;
            var recv = udp.ReceiveAsync();
            if (await Task.WhenAny(recv, Task.Delay(left)) != recv) break;
            try
            {
                var r = recv.Result;
                using var doc = JsonDocument.Parse(r.Buffer);
                var root = doc.RootElement;
                if (root.GetProperty("t").GetString() != "here") continue;
                var p = new DiscoveredPanel(
                    root.GetProperty("name").GetString() ?? "",
                    r.RemoteEndPoint.Address.ToString(),
                    root.TryGetProperty("port", out var po) ? po.GetInt32() : 47901,
                    root.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
                    root.TryGetProperty("fw", out var fw) ? fw.GetString() ?? "" : "");
                found[p.Ip] = p;
            }
            catch { }
        }
        return found.Values.ToList();
    }

    public override void Dispose()
    {
        _cts.Cancel();
        try { _client.Close(); } catch { }
        RaiseClosed();
    }
}

// ===================================================================== Bluetooth LE

public sealed record BlePanel(string Name, ulong Address, short Rssi);

public sealed class BleTransport : LineTransport
{
    public static readonly Guid ServiceUuid = new("6E400001-B5A3-F393-E0A9-E50E24DCCA9E");
    static readonly Guid RxUuid = new("6E400002-B5A3-F393-E0A9-E50E24DCCA9E");
    static readonly Guid TxUuid = new("6E400003-B5A3-F393-E0A9-E50E24DCCA9E");

    BluetoothLEDevice _dev = null!;
    GattDeviceService _svc = null!;
    GattCharacteristic _rx = null!, _tx = null!;
    GattSession? _session;
    string _name = "";
    public override string Kind => "ble";
    public override string Description => _name;

    public static async Task<List<BlePanel>> ScanAsync(int ms = 5000)
    {
        var found = new Dictionary<ulong, BlePanel>();
        var w = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        w.Received += (s, e) =>
        {
            lock (found)
            {
                bool ours = e.Advertisement.ServiceUuids.Contains(ServiceUuid);
                var name = e.Advertisement.LocalName;
                if (ours || (found.ContainsKey(e.BluetoothAddress) && !string.IsNullOrEmpty(name)))
                {
                    var old = found.TryGetValue(e.BluetoothAddress, out var o) ? o : null;
                    found[e.BluetoothAddress] = new BlePanel(string.IsNullOrEmpty(name) ? old?.Name ?? "WinPanel" : name,
                        e.BluetoothAddress, e.RawSignalStrengthInDBm);
                }
            }
        };
        w.Start();
        await Task.Delay(ms);
        w.Stop();
        lock (found) return found.Values.ToList();
    }

    public static async Task<BleTransport> ConnectAsync(ulong address)
    {
        var t = new BleTransport();
        t._dev = await BluetoothLEDevice.FromBluetoothAddressAsync(address)
                 ?? throw new IOException(Loc.T("dispositivo Bluetooth non trovato", "Bluetooth device not found"));
        t._name = t._dev.Name;
        try
        {
            t._session = await GattSession.FromDeviceIdAsync(t._dev.BluetoothDeviceId);
            if (t._session != null) t._session.MaintainConnection = true;
        }
        catch { }
        var sr = await t._dev.GetGattServicesForUuidAsync(ServiceUuid, BluetoothCacheMode.Uncached);
        if (sr.Status != GattCommunicationStatus.Success || sr.Services.Count == 0)
            throw new IOException(Loc.T($"servizio non trovato ({sr.Status})", $"service not found ({sr.Status})"));
        t._svc = sr.Services[0];
        var cr = await t._svc.GetCharacteristicsAsync(BluetoothCacheMode.Uncached);
        if (cr.Status != GattCommunicationStatus.Success) throw new IOException($"caratteristiche: {cr.Status}");
        t._rx = cr.Characteristics.First(c => c.Uuid == RxUuid);
        t._tx = cr.Characteristics.First(c => c.Uuid == TxUuid);
        t._tx.ValueChanged += t.OnValue;
        var st = await t._tx.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
        if (st != GattCommunicationStatus.Success) throw new IOException($"notifiche: {st}");
        t._dev.ConnectionStatusChanged += (d, _) =>
        {
            if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) t.RaiseClosed();
        };
        return t;
    }

    void OnValue(GattCharacteristic c, GattValueChangedEventArgs e)
    {
        var data = e.CharacteristicValue.ToArray();
        Feed(data, data.Length);
    }

    protected override async Task WriteAsync(byte[] data)
    {
        int max = Math.Max(20, (_session?.MaxPduSize ?? 23) - 3);
        for (int off = 0; off < data.Length; off += max)
        {
            int n = Math.Min(max, data.Length - off);
            var r = await _rx.WriteValueWithResultAsync(data.AsBuffer(off, n), GattWriteOption.WriteWithoutResponse);
            if (r.Status != GattCommunicationStatus.Success) throw new IOException($"scrittura BLE: {r.Status}");
        }
    }

    public override void Dispose()
    {
        try { if (_tx != null) _tx.ValueChanged -= OnValue; } catch { }
        try { _svc?.Dispose(); } catch { }
        try { _session?.Dispose(); } catch { }
        try { _dev?.Dispose(); } catch { }
        RaiseClosed();
    }
}
