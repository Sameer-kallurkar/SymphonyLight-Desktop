using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace SymphonyLight.App
{
    public static class BleUuid
    {
        public static readonly Guid Service    = Guid.Parse("0000FFF0-0000-1000-8000-00805F9B34FB");
        public static readonly Guid WriteChar  = Guid.Parse("0000FFF3-0000-1000-8000-00805F9B34FB");
        public static readonly Guid NotifyChar = Guid.Parse("0000FFF4-0000-1000-8000-00805F9B34FB");
    }

    public static class Cmd
    {
        public const byte Start = 0xBC;
        public const byte End   = 0x55;

        public const byte Power            = 0x01;
        public const byte HsvColor         = 0x04;
        public const byte Brightness       = 0x05;
        public const byte ModeIndex        = 0x06;
        public const byte MicReactive      = 0x09;
        public const byte QueryTimer       = 0x0C;
        public const byte SetTimer         = 0x0D;
        public const byte MicSource        = 0x0F;
        public const byte MicOnOff         = 0x10;
        public const byte MicMode          = 0x11;
        public const byte MicSensitivity   = 0x12;
        public const byte WarmColdRing     = 0x13;
        public const byte PostConnectInit  = 0x50;
    }

    public static class Frame
    {
        public static byte[] Build(params byte[] payload)
        {
            var frame = new byte[payload.Length + 2];
            frame[0] = Cmd.Start;
            System.Buffer.BlockCopy(payload, 0, frame, 1, payload.Length);
            frame[frame.Length - 1] = Cmd.End;
            return frame;
        }

        public static byte[] Power(bool on) => Build(Cmd.Power, 0x01, on ? (byte)0x00 : (byte)0x01);

        public static byte[] HsvColor(int hue, int sat) =>
            Build(Cmd.HsvColor, 0x06,
                (byte)(hue >> 8), (byte)(hue & 0xFF),
                (byte)(sat >> 8), (byte)(sat & 0xFF),
                0x00, 0x00);

        public static byte[] Brightness(int value) =>
            Build(Cmd.Brightness, 0x06,
                (byte)(value >> 8), (byte)(value & 0xFF),
                0x00, 0x00, 0x00, 0x00);

        public static byte[] ModeIndex(int index) =>
            Build(Cmd.ModeIndex, 0x02,
                (byte)(index >> 8), (byte)(index & 0xFF));

        /// <summary>Colour streamed while the light is in app-driven microphone mode.</summary>
        public static byte[] MicReactive(int hue, int sat) =>
            Build(Cmd.MicReactive, 0x06,
                (byte)(hue >> 8), (byte)(hue & 0xFF),
                (byte)(sat >> 8), (byte)(sat & 0xFF),
                0x00, 0x00);

        /// <summary>
        /// Warm/cool ring colour. The stock app sends the ring angle (0x13) and
        /// then this HSV frame with a 0xFF 0xFF trailer.
        /// </summary>
        public static byte[] WarmColdColor(int hue, int sat) =>
            Build(Cmd.MicSensitivity, 0x06,
                (byte)(hue >> 8), (byte)(hue & 0xFF),
                (byte)(sat >> 8), (byte)(sat & 0xFF),
                0xFF, 0xFF);

        public static byte[] QueryTimer() => Build(Cmd.QueryTimer, 0x01, 0x01);

        public static byte[] SetTimer(byte onOff, byte enable, byte weekMask, byte hour, byte minute) =>
            Build(Cmd.SetTimer, 0x06, 0x01, onOff, enable, weekMask, hour, minute);

        public static byte[] MicSource(byte src) => Build(Cmd.MicSource, 0x01, src);
        public static byte[] MicOnOff(byte mode) => Build(Cmd.MicOnOff, 0x01, mode);
        public static byte[] MicMode(byte mode) => Build(Cmd.MicMode, 0x01, mode);
        public static byte[] MicSensitivity(byte value) => Build(Cmd.MicSensitivity, 0x01, value);
        public static byte[] WarmColdRing(int theta) => Build(Cmd.WarmColdRing, 0x02, (byte)(theta >> 8), (byte)(theta & 0xFF));
        public static byte[] PostConnectInit() => Build(Cmd.PostConnectInit, 0x01, 0x01);

        public static string ToHex(byte[] data) => BitConverter.ToString(data).Replace("-", " ");
    }

    /// <summary>Lightweight view of a discovered BLE device.</summary>
    public sealed class BleDeviceInfo
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public string Address { get; init; } = "";
        public ulong AddressValue { get; init; }
        public short Rssi { get; init; }
        public bool IsConnectable { get; init; } = true;
        public string Source { get; init; } = "Live advertisement";
    }

    public sealed class BleService : IDisposable
    {
        private BluetoothLEDevice? _device;
        private GattDeviceService? _service;
        private GattCharacteristic? _writeChar;
        private GattCharacteristic? _notifyChar;
        private GattWriteOption _writeOption = GattWriteOption.WriteWithResponse;
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private BluetoothLEAdvertisementWatcher? _advWatcher;
        private readonly ConcurrentDictionary<ulong, BleDeviceInfo> _seen = new();
        private readonly List<string> _logHistory = new();
        private int _scanGeneration;

        public event Action<string>? Log;
        public event Action<byte[]>? NotificationReceived;
        /// <summary>Raised when the link state changes: (connected, deviceName).</summary>
        public event Action<bool, string>? ConnectionChanged;
        /// <summary>Raised only when an established link drops on its own (not on a requested disconnect).</summary>
        public event Action<string>? LinkLost;

        public bool IsConnected =>
            _device != null &&
            _device.ConnectionStatus == BluetoothConnectionStatus.Connected &&
            _writeChar != null;

        public bool IsScanning =>
            _advWatcher != null &&
            _advWatcher.Status == BluetoothLEAdvertisementWatcherStatus.Started;

        public string ConnectedName => _device?.Name ?? "";
        public string? ConnectedId => _device?.DeviceId;

        /// <summary>Rolling log so a panel created after auto-connect can catch up.</summary>
        public IReadOnlyList<string> LogHistory
        {
            get { lock (_logHistory) return _logHistory.ToArray(); }
        }

        private void LogMsg(string msg)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            lock (_logHistory)
            {
                _logHistory.Add(line);
                if (_logHistory.Count > 400) _logHistory.RemoveAt(0);
            }
            Log?.Invoke(line);
        }

        // ---------------------------------------------------------------- scan

        /// <summary>
        /// Starts a true live BLE advertisement scan. Unlike a DeviceInformation
        /// enumeration (which lists Windows' cached/paired devices), this only
        /// reports radios that are advertising right now. Active mode asks for
        /// scan responses so names arrive; no service-UUID filter is applied.
        /// </summary>
        public void StartScan(Action<BleDeviceInfo> onFound, Action? onCompleted = null)
        {
            StopScan();
            _seen.Clear();
            int generation = ++_scanGeneration;

            var watcher = new BluetoothLEAdvertisementWatcher
            {
                ScanningMode = BluetoothLEScanningMode.Active,
                AllowExtendedAdvertisements = true
            };

            watcher.Received += (_, args) =>
            {
                if (generation != _scanGeneration) return;

                _seen.TryGetValue(args.BluetoothAddress, out var cached);
                bool firstSight = cached == null;

                var info = ToInfo(args, cached);
                _seen[args.BluetoothAddress] = info;

                bool nameChanged = cached != null &&
                                   !string.IsNullOrWhiteSpace(args.Advertisement?.LocalName) &&
                                   !string.Equals(cached.Name, info.Name, StringComparison.Ordinal);

                if (firstSight || nameChanged)
                    LogAdvertisement(args, info);

                onFound(info);
            };

            watcher.Stopped += (_, args) =>
            {
                if (generation != _scanGeneration) return;
                if (args.Error != BluetoothError.Success)
                    LogMsg($"Advertisement watcher stopped: {args.Error}.");
                onCompleted?.Invoke();
            };

            _advWatcher = watcher;
            try
            {
                watcher.Start();
                LogMsg("Scanning live BLE advertisements (active, extended, no filter)...");
            }
            catch (Exception ex)
            {
                LogMsg($"Advertisement scan failed: {ex.Message}");
                _advWatcher = null;
                onCompleted?.Invoke();
            }
        }

        public void StopScan()
        {
            _scanGeneration++;

            var watcher = _advWatcher;
            _advWatcher = null;
            if (watcher == null) return;

            try
            {
                if (watcher.Status is BluetoothLEAdvertisementWatcherStatus.Started
                    or BluetoothLEAdvertisementWatcherStatus.Created)
                {
                    watcher.Stop();
                }
            }
            catch { /* already stopped */ }
        }

        private static BleDeviceInfo ToInfo(
            BluetoothLEAdvertisementReceivedEventArgs args,
            BleDeviceInfo? cached)
        {
            string formatted = FormatBluetoothAddress(args.BluetoothAddress);
            string advertisedName = args.Advertisement?.LocalName ?? "";

            string name = !string.IsNullOrWhiteSpace(advertisedName)
                ? advertisedName
                : (!string.IsNullOrWhiteSpace(cached?.Name) ? cached!.Name : formatted);

            return new BleDeviceInfo
            {
                Id = "",
                Name = name,
                Address = formatted,
                AddressValue = args.BluetoothAddress,
                Rssi = args.RawSignalStrengthInDBm,
                IsConnectable = args.IsConnectable,
                Source = "Live advertisement"
            };
        }

        private void LogAdvertisement(
            BluetoothLEAdvertisementReceivedEventArgs args,
            BleDeviceInfo info)
        {
            string advertisedName = args.Advertisement?.LocalName ?? "";
            LogMsg(
                $"ADV {info.Address}  {args.RawSignalStrengthInDBm} dBm  {args.AdvertisementType}" +
                (args.IsConnectable ? "  connectable" : "") +
                (string.IsNullOrWhiteSpace(advertisedName) ? "" : $"  name='{advertisedName}'"));
        }

        /// <summary>
        /// Logs whether this PC has a usable BLE radio: adapter present, radio
        /// state, LowEnergy support and Central (initiator) role support.
        /// </summary>
        public async Task LogRadioAsync()
        {
            try
            {
                var adapter = await BluetoothAdapter.GetDefaultAsync();
                if (adapter == null)
                {
                    LogMsg("Radio check: no Bluetooth adapter — the radio may be off or the PC has no Bluetooth.");
                    return;
                }

                string state = "unknown";
                string radioName = "";
                try
                {
                    var radio = await adapter.GetRadioAsync();
                    if (radio != null)
                    {
                        state = radio.State.ToString();
                        radioName = radio.Name;
                    }
                }
                catch { /* radio state is optional */ }

                string label = string.IsNullOrWhiteSpace(radioName) ? adapter.DeviceId : radioName;
                LogMsg(
                    $"Radio check: '{label}' — state {state}, " +
                    $"LowEnergy={adapter.IsLowEnergySupported}, " +
                    $"Central={adapter.IsCentralRoleSupported}, " +
                    $"Peripheral={adapter.IsPeripheralRoleSupported}.");
            }
            catch (Exception ex)
            {
                LogMsg($"Radio check failed: {ex.Message}");
            }
        }

        // ------------------------------------------------------------- connect

        /// <summary>
        /// Parses a Bluetooth MAC address in any common form
        /// (<c>FF:FF:10:F7:49:75</c>, <c>FF-FF-10-F7-49-75</c>,
        /// <c>FFFF10F74975</c>) into the 48-bit value WinRT expects.
        /// </summary>
        public static bool TryParseBluetoothAddress(string? text, out ulong address, out string normalized)
        {
            address = 0;
            normalized = "";
            if (string.IsNullOrWhiteSpace(text)) return false;

            var hex = new StringBuilder(12);
            foreach (char c in text)
            {
                if (c is ':' or '-' or '.' or ' ') continue;
                if (!Uri.IsHexDigit(c)) return false;
                hex.Append(c);
            }

            if (hex.Length != 12) return false;
            if (!ulong.TryParse(hex.ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address))
                return false;

            normalized = FormatBluetoothAddress(address);
            return true;
        }

        /// <summary>Formats a 48-bit Bluetooth address as <c>AA:BB:CC:DD:EE:FF</c>.</summary>
        public static string FormatBluetoothAddress(ulong address)
        {
            var text = new StringBuilder(17);
            for (int shift = 40; shift >= 0; shift -= 8)
            {
                if (text.Length > 0) text.Append(':');
                text.Append(((byte)(address >> shift)).ToString("X2", CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        public async Task<bool> ConnectAsync(string deviceId)
        {
            await DisconnectAsync();

            LogMsg($"Connecting to {deviceId}...");
            BluetoothLEDevice? device;
            try
            {
                device = await BluetoothLEDevice.FromIdAsync(deviceId);
            }
            catch (Exception ex)
            {
                LogMsg($"FromIdAsync failed: {ex.Message}");
                return false;
            }

            return await CompleteConnectAsync(device);
        }

        /// <summary>
        /// Connects straight to a known MAC address without a manual scan, using
        /// <see cref="BluetoothLEDevice.FromBluetoothAddressAsync(ulong)"/>.
        /// If Windows has no cached record yet (typical on a cold launch), the
        /// app listens for that specific advertisement for a few seconds and
        /// retries, so auto-connect still works with no user interaction.
        /// </summary>
        public async Task<bool> ConnectByAddressAsync(ulong address)
        {
            await DisconnectAsync();

            string formatted = FormatBluetoothAddress(address);
            LogMsg($"Connecting directly to {formatted}...");

            BluetoothLEDevice? device = await OpenByAddressAsync(address, formatted);
            if (device == null)
            {
                LogMsg($"No cached record for {formatted}; listening for its advertisement for up to 8 s...");
                bool heard = await WaitForAdvertisementAsync(address, TimeSpan.FromSeconds(8));
                if (!heard)
                {
                    LogMsg($"Did not hear {formatted}. Check the MAC and that the light is powered on.");
                    return false;
                }

                LogMsg($"Heard {formatted}; opening the device.");
                device = await OpenByAddressAsync(address, formatted);
            }

            if (device == null)
                LogMsg("Windows still has no device record for that address.");

            return await CompleteConnectAsync(device);
        }

        private async Task<BluetoothLEDevice?> OpenByAddressAsync(ulong address, string formatted)
        {
            try
            {
                return await BluetoothLEDevice.FromBluetoothAddressAsync(address);
            }
            catch (Exception ex)
            {
                LogMsg($"FromBluetoothAddressAsync failed for {formatted}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Listens for one specific MAC for up to <paramref name="timeout"/>.
        /// No service-UUID filter is applied, so any advertising device is heard.
        /// </summary>
        private static Task<bool> WaitForAdvertisementAsync(ulong address, TimeSpan timeout)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var watcher = new BluetoothLEAdvertisementWatcher
            {
                ScanningMode = BluetoothLEScanningMode.Active,
                AllowExtendedAdvertisements = true
            };

            void Finish(bool found)
            {
                try { watcher.Stop(); } catch { /* already stopped */ }
                tcs.TrySetResult(found);
            }

            watcher.Received += (_, args) =>
            {
                if (args.BluetoothAddress == address) Finish(true);
            };
            watcher.Stopped += (_, __) => tcs.TrySetResult(false);

            try
            {
                watcher.Start();
            }
            catch
            {
                return Task.FromResult(false);
            }

            _ = Task.Delay(timeout).ContinueWith(_ => Finish(false), TaskScheduler.Default);
            return tcs.Task;
        }

        private async Task<bool> CompleteConnectAsync(BluetoothLEDevice? device)
        {
            _device = device;

            if (_device == null)
            {
                LogMsg("Could not open the selected device.");
                return false;
            }

            _device.ConnectionStatusChanged += OnConnectionStatusChanged;

            var svcResult = await _device.GetGattServicesForUuidAsync(BleUuid.Service, BluetoothCacheMode.Uncached);
            if (svcResult.Status != GattCommunicationStatus.Success || svcResult.Services.Count == 0)
            {
                LogMsg($"Service FFF0 not found on '{_device.Name}' ({svcResult.Status}).");
                await DisconnectAsync();
                return false;
            }

            _service = svcResult.Services[0];

            var charResult = await _service.GetCharacteristicsForUuidAsync(BleUuid.WriteChar, BluetoothCacheMode.Uncached);
            if (charResult.Status != GattCommunicationStatus.Success || charResult.Characteristics.Count == 0)
            {
                LogMsg($"Write characteristic FFF3 not found ({charResult.Status}).");
                await DisconnectAsync();
                return false;
            }
            _writeChar = charResult.Characteristics[0];
            _writeOption = _writeChar.CharacteristicProperties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse)
                ? GattWriteOption.WriteWithoutResponse
                : GattWriteOption.WriteWithResponse;

            charResult = await _service.GetCharacteristicsForUuidAsync(BleUuid.NotifyChar, BluetoothCacheMode.Uncached);
            if (charResult.Status != GattCommunicationStatus.Success || charResult.Characteristics.Count == 0)
            {
                LogMsg($"Notify characteristic FFF4 not found ({charResult.Status}).");
                await DisconnectAsync();
                return false;
            }
            _notifyChar = charResult.Characteristics[0];

            var cccdResult = await _notifyChar.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify);
            if (cccdResult != GattCommunicationStatus.Success)
            {
                LogMsg($"Failed to enable notifications ({cccdResult}).");
                await DisconnectAsync();
                return false;
            }

            _notifyChar.ValueChanged += OnNotifyValueChanged;

            // Give the controller a moment to settle after discovery and the
            // CCCD write before the first frame, otherwise the light can drop
            // or misread the post-connect init and the state replay.
            await Task.Delay(250);

            LogMsg($"Connected to {_device.Name}. Sending post-connect init.");
            await SendAsync(Frame.PostConnectInit(), "restore init");
            ConnectionChanged?.Invoke(true, _device.Name ?? "device");
            return true;
        }

        public Task DisconnectAsync()
        {
            var device = _device;
            _device = null;

            if (_notifyChar != null)
            {
                try { _notifyChar.ValueChanged -= OnNotifyValueChanged; } catch { }
                _notifyChar = null;
            }

            _writeChar = null;

            try { _service?.Dispose(); } catch { }
            _service = null;

            if (device != null)
            {
                try { device.ConnectionStatusChanged -= OnConnectionStatusChanged; } catch { }
                try { device.Dispose(); } catch { }
            }

            ConnectionChanged?.Invoke(false, "");
            return Task.CompletedTask;
        }

        private void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
        {
            bool connected = sender.ConnectionStatus == BluetoothConnectionStatus.Connected;
            LogMsg(connected ? "Link connected." : "Link disconnected.");

            // A link-up event can arrive before FFF3/FFF4 are discovered. Do not
            // tell the UI to replay state until the write characteristic exists;
            // CompleteConnectAsync raises the ready event itself.
            if (connected)
            {
                if (_writeChar != null)
                    ConnectionChanged?.Invoke(true, sender.Name ?? "");
                return;
            }

            ConnectionChanged?.Invoke(false, sender.Name ?? "");
            LinkLost?.Invoke(sender.Name ?? "");
        }

        // ------------------------------------------------------------------ io

        private void OnNotifyValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
        {
            var reader = DataReader.FromBuffer(args.CharacteristicValue);
            var bytes = new byte[reader.UnconsumedBufferLength];
            reader.ReadBytes(bytes);
            NotificationReceived?.Invoke(bytes);
            LogMsg($"NOTIFY: {Frame.ToHex(bytes)}");
        }

        /// <summary>Send a frame and wait for the write to complete.</summary>
        /// <param name="label">
        /// Optional log prefix, used by the post-connect restore so the exact
        /// bytes of each startup frame can be compared with a manual send.
        /// </param>
        public async Task<bool> SendAsync(byte[] frame, string? label = null)
        {
            if (_writeChar == null) return false;

            await _writeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await WriteCoreAsync(frame, label: label).ConfigureAwait(false);
            }
            finally
            {
                _writeLock.Release();
            }
        }

        /// <summary>
        /// Fire-and-forget send used by the reactive engines. Drops the frame when
        /// a previous write is still in flight instead of building a backlog.
        /// </summary>
        public bool TrySend(byte[] frame)
        {
            if (_writeChar == null) return false;
            if (!_writeLock.Wait(0)) return false;

            _ = Task.Run(async () =>
            {
                try { await WriteCoreAsync(frame, quiet: true).ConfigureAwait(false); }
                finally { _writeLock.Release(); }
            });
            return true;
        }

        private async Task<bool> WriteCoreAsync(byte[] frame, bool quiet = false, string? label = null)
        {
            var characteristic = _writeChar;
            if (characteristic == null) return false;

            string prefix = string.IsNullOrEmpty(label) ? "TX" : $"TX {label}";
            try
            {
                using var writer = new DataWriter();
                writer.WriteBytes(frame);
                var buffer = writer.DetachBuffer();
                var result = await characteristic.WriteValueAsync(buffer, _writeOption);

                // Streaming colour frames arrive up to 25x/s; keep them out of the log.
                if (!quiet)
                    LogMsg(result == GattCommunicationStatus.Success
                        ? $"{prefix}: {Frame.ToHex(frame)}"
                        : $"{prefix} failed ({result}): {Frame.ToHex(frame)}");

                return result == GattCommunicationStatus.Success;
            }
            catch (Exception ex)
            {
                LogMsg($"{prefix} error: {ex.Message}");
                return false;
            }
        }

        public void Dispose()
        {
            StopScan();
            _ = DisconnectAsync();
        }
    }
}
