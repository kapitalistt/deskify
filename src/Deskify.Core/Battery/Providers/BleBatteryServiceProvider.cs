using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;

namespace Deskify.Core.Battery.Providers;

public sealed class BleBatteryServiceProvider : IBatteryProvider
{
    private static readonly TimeSpan PerDevice = TimeSpan.FromSeconds(4);

    public string Name => "Bluetooth LE Battery Service";

    public async Task<IReadOnlyList<BatteryDevice>> ReadAsync(CancellationToken ct)
    {
        var selector = GattDeviceService.GetDeviceSelectorFromUuid(GattServiceUuids.Battery);
        var services = await DeviceInformation.FindAllAsync(selector).AsTask(ct);
        var result = new List<BatteryDevice>();
        foreach (var info in services)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(PerDevice);
                var device = await ReadOneAsync(info, timeout.Token);
                if (device is not null) result.Add(device);
            }
            catch (Exception) when (!ct.IsCancellationRequested) {  }
        }
        return result;
    }

    private async Task<BatteryDevice?> ReadOneAsync(DeviceInformation info, CancellationToken ct)
    {
        using var service = await GattDeviceService.FromIdAsync(info.Id).AsTask(ct);
        if (service is null) return null;
        var chars = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached).AsTask(ct);
        if (chars.Status != GattCommunicationStatus.Success || chars.Characteristics.Count == 0) return null;
        var read = await chars.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(ct);
        if (read.Status != GattCommunicationStatus.Success || read.Value.Length < 1) return null;
        var level = Windows.Storage.Streams.DataReader.FromBuffer(read.Value).ReadByte();
        if (level > 100) return null;

        using var le = service.Device;
        var name = le?.Name is { Length: > 0 } n ? n : info.Name;
        var id = le is not null ? "ble:" + le.BluetoothAddress.ToString("X12") : "ble:" + info.Id;
        var connected = le?.ConnectionStatus == BluetoothConnectionStatus.Connected;
        return new BatteryDevice(id, name, DeviceKinds.Guess(name), level, ChargeState.Unknown, connected, Name, DateTime.Now);
    }
}
