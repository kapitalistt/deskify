using Windows.Devices.Enumeration.Pnp;

namespace Deskify.Core.Battery.Providers;

public sealed class WindowsBluetoothProvider : IBatteryProvider
{
    private const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private const string ContainerKey = "System.Devices.ContainerId";
    private const string InstanceKey = "System.Devices.DeviceInstanceId";
    private const string NameKey = "System.ItemNameDisplay";
    private const string ConnectedKey = "System.Devices.Connected";

    public string Name => "Windows Bluetooth";

    public async Task<IReadOnlyList<BatteryDevice>> ReadAsync(CancellationToken ct)
    {
        var nodes = await FindNodesAsync(ct);
        var byContainer = new Dictionary<string, (int Level, string Name)>();
        foreach (var node in nodes)
        {
            if (!node.Properties.TryGetValue(InstanceKey, out var inst) || inst is not string id || !id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)) continue;
            if (!node.Properties.TryGetValue(BatteryKey, out var raw) || raw is null) continue;
            var level = Convert.ToInt32(raw);
            if (level is < 0 or > 100) continue;
            var container = node.Properties.TryGetValue(ContainerKey, out var c) && c is Guid g ? g.ToString() : id;
            var name = node.Properties.TryGetValue(NameKey, out var n) && n is string s ? s : "Bluetooth device";
            byContainer[container] = (level, name);
        }

        var result = new List<BatteryDevice>();
        foreach (var (container, (level, nodeName)) in byContainer)
        {
            ct.ThrowIfCancellationRequested();
            var name = nodeName;
            var connected = true;
            try
            {
                var box = await PnpObject.CreateFromIdAsync(PnpObjectType.DeviceContainer, "{" + container + "}", [NameKey, ConnectedKey]).AsTask(ct);
                if (box.Properties.TryGetValue(NameKey, out var cn) && cn is string cs && cs.Length > 0) name = cs;
                if (box.Properties.TryGetValue(ConnectedKey, out var cc) && cc is bool b) connected = b;
            }
            catch (Exception) when (!ct.IsCancellationRequested) {  }
            result.Add(new BatteryDevice("bt:" + container, name, DeviceKinds.Guess(name), level, ChargeState.Unknown, connected, Name, DateTime.Now));
        }
        return result;
    }

    private static async Task<IReadOnlyList<PnpObject>> FindNodesAsync(CancellationToken ct)
    {
        string[] props = [BatteryKey, ContainerKey, InstanceKey, NameKey];
        try
        {
            return await PnpObject.FindAllAsync(PnpObjectType.Device, props, "System.Devices.DeviceInstanceId:~<\"BTH\"").AsTask(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return await PnpObject.FindAllAsync(PnpObjectType.Device, props).AsTask(ct);
        }
    }
}
