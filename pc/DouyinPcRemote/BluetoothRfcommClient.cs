using System.Text;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace DouyinPcRemote;

public sealed record PairedPhone(ulong Address, string Name)
{
    public string AddressHex => Address.ToString("X12");

    public string FormattedAddress
    {
        get
        {
            string hex = AddressHex;
            return string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
        }
    }

    public string DisplayLine => $"{Name}    ·    {FormattedAddress}";
}

public sealed record PhoneConnectResult(bool Success, string Message, PairedPhone? Phone)
{
    public static PhoneConnectResult Ok(PairedPhone phone) => new(true, "已连接", phone);
    public static PhoneConnectResult Fail(string message) => new(false, message, null);
}

/// <summary>
/// Windows-side Bluetooth Classic SPP client. The Android app listens as the RFCOMM
/// server; Windows discovers its SPP record through SDP and connects as the client.
/// The application protocol is unchanged: PC sends WELCOME 1 and the phone sends commands.
/// </summary>
public sealed class BluetoothRfcommClient : IDisposable
{
    public static readonly Guid ServiceUuid =
        Guid.Parse("00001101-0000-1000-8000-00805F9B34FB");

    private readonly Func<string, Task<CommandOutcome>> _execute;
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    private StreamSocket? _clientSocket;
    private RfcommDeviceService? _service;
    private DataReader? _reader;
    private DataWriter? _writer;
    private bool _disposed;

    public BluetoothRfcommClient(Func<string, Task<CommandOutcome>> execute)
    {
        _execute = execute;
    }

    public bool HasClient => _clientSocket != null;

    /// <summary>(connected, phone name or status) — raised on connection and disconnection.</summary>
    public event Action<bool, string>? ConnectionChanged;

    public event Action<CommandOutcome, string>? CommandCompleted;
    public event Action<string>? Diagnostic;

    /// <summary>Lists paired Bluetooth devices from Windows so the user can pick a phone.</summary>
    public static async Task<List<PairedPhone>> GetPairedPhonesAsync(ulong preferredAddress = 0)
    {
        Dictionary<ulong, PairedPhone> byAddress = new();
        try
        {
            string selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
            DeviceInformationCollection devices = await DeviceInformation.FindAllAsync(selector);
            foreach (DeviceInformation info in devices)
            {
                try
                {
                    BluetoothDevice? device = await BluetoothDevice.FromIdAsync(info.Id);
                    if (device == null || device.BluetoothAddress == 0) continue;
                    string name = string.IsNullOrWhiteSpace(device.Name) ? info.Name : device.Name;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    PairedPhone phone = new(device.BluetoothAddress, name.Trim());
                    // The same phone can have several association endpoints (classic + LE).
                    // Keep one entry per Bluetooth address, preferring the friendliest name.
                    if (!byAddress.TryGetValue(phone.Address, out PairedPhone? existing)
                        || phone.Name.Length > existing.Name.Length)
                    {
                        byAddress[phone.Address] = phone;
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Write("读取已配对设备条目失败（已跳过）：" + ex.Message);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("枚举已配对蓝牙设备失败：" + ex);
        }

        return byAddress.Values
            .OrderByDescending(p => p.Address == preferredAddress)
            .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Attempts to discover the phone's SPP service and open one RFCOMM session.</summary>
    public async Task<PhoneConnectResult> ConnectAsync(PairedPhone phone)
    {
        if (phone.Address == 0) return PhoneConnectResult.Fail("手机蓝牙地址无效。");
        await _connectGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_clientSocket != null) return PhoneConnectResult.Ok(phone);

            AppLog.Write($"准备连接手机：{phone.Name} / {phone.FormattedAddress}");
            Diagnostic?.Invoke($"正在查询 {phone.Name} 的蓝牙串口服务…");
            BluetoothDevice? device = await BluetoothDevice.FromBluetoothAddressAsync(phone.Address);
            if (device == null)
            {
                return PhoneConnectResult.Fail(
                    "Windows 找不到这台已配对的手机，请在系统蓝牙里重新配对。");
            }

            RfcommDeviceServicesResult found =
                await device.GetRfcommServicesForIdAsync(RfcommServiceId.SerialPort,
                    BluetoothCacheMode.Uncached);
            AppLog.Write($"SDP 查询 {phone.Name}：Error={found.Error}，Services={found.Services.Count}");
            if (found.Error != BluetoothError.Success)
            {
                return PhoneConnectResult.Fail(
                    $"读取手机蓝牙服务失败（{found.Error}）。请打开手机蓝牙，确认「抖控」停留在“等待电脑连接…”，再重试。");
            }
            if (found.Services.Count == 0)
            {
                return PhoneConnectResult.Fail(
                    "没有在手机上发现串口服务。请先在手机「抖控」点“开启等待连接”，看到“等待电脑连接…”后再重试。");
            }

            RfcommDeviceService service = found.Services[0];
            StreamSocket socket = new();
            try
            {
                Diagnostic?.Invoke("找到手机串口服务，正在建立蓝牙连接…");
                AppLog.Write("SPP 服务发现成功，开始 StreamSocket.ConnectAsync");
                await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
                    SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);
                AppLog.Write("StreamSocket 已连接：" + phone.Name);
            }
            catch (Exception ex)
            {
                AppLog.Write("连接手机失败：" + ex);
                socket.Dispose();
                try
                {
                    service.Dispose();
                }
                catch
                {
                    // Ignore service cleanup failure after a failed connect.
                }
                return PhoneConnectResult.Fail(
                    "连接手机失败：" + ShortMessage(ex)
                    + "。请确认手机仍停在“等待电脑连接…”，手机蓝牙已打开，并且电脑和手机已在系统里配对。");
            }

            try
            {
                DataReader reader = new(socket.InputStream)
                {
                    InputStreamOptions = InputStreamOptions.Partial,
                    UnicodeEncoding = Windows.Storage.Streams.UnicodeEncoding.Utf8,
                };
                DataWriter writer = new(socket.OutputStream)
                {
                    UnicodeEncoding = Windows.Storage.Streams.UnicodeEncoding.Utf8,
                };
                _clientSocket = socket;
                _service = service;
                _reader = reader;
                _writer = writer;
                await WriteLineAsync(Protocol.Welcome()).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AppLog.Write("发送 WELCOME 失败：" + ex);
                _clientSocket = null;
                _service = null;
                _writer = null;
                _reader = null;
                try
                {
                    socket.Dispose();
                }
                catch
                {
                    // Ignore cleanup after a failed handshake.
                }
                try
                {
                    service.Dispose();
                }
                catch
                {
                    // Ignore cleanup after a failed handshake.
                }
                return PhoneConnectResult.Fail("已经找到手机，但发送握手消息失败：" + ShortMessage(ex));
            }

            AppLog.Write("手机握手成功，等待手机指令：" + phone.Name);
            ConnectionChanged?.Invoke(true, phone.Name);
            _ = Task.Run(() => ReadLoopAsync(socket));
            return PhoneConnectResult.Ok(phone);
        }
        catch (Exception ex)
        {
            AppLog.Write("连接手机时出现异常：" + ex);
            return PhoneConnectResult.Fail(
                "连接手机失败：" + ShortMessage(ex)
                + "。请确认手机「抖控」正在显示“等待电脑连接…”，然后重试。");
        }
        finally
        {
            _connectGate.Release();
        }
    }

    private async Task ReadLoopAsync(StreamSocket socket)
    {
        DataReader? reader = _reader;
        string lostReason = "手机已断开连接";
        try
        {
            if (reader == null) return;
            StringBuilder pending = new();
            while (!_disposed && ReferenceEquals(_clientSocket, socket))
            {
                uint loaded = await reader.LoadAsync(1024);
                if (loaded == 0) break;
                pending.Append(reader.ReadString(loaded));
                if (pending.Length > 4096)
                {
                    AppLog.Write("收到超长无换行数据，关闭手机连接");
                    break;
                }
                while (true)
                {
                    string buffered = pending.ToString();
                    int newline = buffered.IndexOf('\n');
                    if (newline < 0) break;
                    string line = buffered[..newline].TrimEnd('\r');
                    pending.Remove(0, newline + 1);
                    if (line.Trim().Length > 0)
                    {
                        await ProcessLineAsync(line).ConfigureAwait(false);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            lostReason = "蓝牙连接已中断";
            if (!_disposed) AppLog.Write("手机连接读取结束：" + ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_clientSocket, socket))
            {
                _clientSocket = null;
                DataReader? oldReader = _reader;
                DataWriter? oldWriter = _writer;
                RfcommDeviceService? oldService = _service;
                _reader = null;
                _writer = null;
                _service = null;
                try
                {
                    oldWriter?.DetachStream();
                    oldWriter?.Dispose();
                }
                catch
                {
                    // Stream may already be gone.
                }
                try
                {
                    oldReader?.DetachStream();
                    oldReader?.Dispose();
                }
                catch
                {
                    // Stream may already be gone.
                }
                try
                {
                    socket.Dispose();
                }
                catch
                {
                    // Ignore cleanup failures.
                }
                try
                {
                    oldService?.Dispose();
                }
                catch
                {
                    // Ignore cleanup failures.
                }
                AppLog.Write(lostReason);
                ConnectionChanged?.Invoke(false, lostReason);
            }
        }
    }

    private async Task ProcessLineAsync(string line)
    {
        string trimmed = line.Trim();
        string token = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries)[0];
        if (!Protocol.TryNormalize(trimmed, out RemoteCommand command))
        {
            CommandOutcome unknown = CommandOutcome.Fail("未知指令", "未知指令");
            CommandCompleted?.Invoke(unknown, token);
            await WriteLineAsync(Protocol.Error(token, unknown.Message)).ConfigureAwait(false);
            return;
        }
        if (command.WireName == "PING")
        {
            await WriteLineAsync(Protocol.Ok("PING")).ConfigureAwait(false);
            return;
        }

        CommandOutcome outcome;
        try
        {
            string wire = command.Argument != null
                ? command.WireName + " " + command.Argument
                : command.WireName;
            outcome = await _execute(wire).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AppLog.Write($"执行 {command.WireName} 出错：{ex}");
            outcome = CommandOutcome.Fail(command.DisplayName, "电脑端执行失败");
        }
        // High-rate, fire-and-forget streams: no ack traffic and no UI/log spam.
        if (command.WireName is "MOUSE_MOVE" or "MOUSE_WHEEL")
        {
            return;
        }
        CommandCompleted?.Invoke(outcome, command.WireName);
        string? detail = outcome.Success && outcome.Message != "OK" ? outcome.Message : null;
        await WriteLineAsync(outcome.Success
            ? Protocol.Ok(command.WireName, detail)
            : Protocol.Error(command.WireName, outcome.Message)).ConfigureAwait(false);
    }

    private async Task WriteLineAsync(string text)
    {
        DataWriter? writer = _writer;
        if (writer == null) return;
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            writer.WriteString(text);
            await writer.StoreAsync();
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public void Disconnect()
    {
        StreamSocket? socket = _clientSocket;
        if (socket == null) return;
        try
        {
            socket.Dispose();
        }
        catch
        {
            // Reader loop will report the disconnection.
        }
    }

    private static string ShortMessage(Exception ex)
    {
        string message = (ex.Message ?? string.Empty)
            .Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (message.Length > 180) message = message[..180] + "…";
        return message;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Disconnect();
        _connectGate.Dispose();
        _writeGate.Dispose();
    }
}
