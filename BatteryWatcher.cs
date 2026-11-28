using Windows.Devices.Enumeration;

namespace GameModeTray;

/// <summary>
/// Watches the battery level that the headphones report to Windows (over HFP, with
/// AT+BIEV or AT+IPHONEACCEV): the Bluetooth stack stores it in DEVPKEY_Bluetooth_Battery
/// on one of the device's nodes, usually the Hands-Free one. It is a single value,
/// not one per earbud.
/// </summary>
sealed class BatteryWatcher : IDisposable
{
    const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";

    readonly DeviceWatcher _watcher;
    readonly Dictionary<string, int> _levels = new(StringComparer.OrdinalIgnoreCase);
    bool _disposed;

    /// <summary>Raised on a thread-pool thread when <see cref="Level"/> may have changed.</summary>
    public event Action? Changed;

    public BatteryWatcher(ulong address)
    {
        // Every device node of the headphones has the address in its instance ID
        string aqs = $"System.Devices.DeviceInstanceId:~~\"{address:X12}\"";
        _watcher = DeviceInformation.CreateWatcher(aqs, [BatteryKey], DeviceInformationKind.Device);
        _watcher.Added += (_, info) => Set(info.Id, info.Properties);
        _watcher.Updated += (_, update) => Set(update.Id, update.Properties);
        _watcher.Removed += (_, update) => Remove(update.Id);
        _watcher.Start();
    }

    /// <summary>Battery percentage, or null when Windows has none for these headphones.</summary>
    public int? Level
    {
        get
        {
            lock (_levels) return _levels.Count > 0 ? _levels.Values.Min() : null;
        }
    }

    void Set(string id, IReadOnlyDictionary<string, object> properties)
    {
        // An update may list only the properties that changed
        if (!properties.TryGetValue(BatteryKey, out var value)) return;
        lock (_levels)
        {
            if (value is null) _levels.Remove(id);
            else _levels[id] = Math.Clamp(Convert.ToInt32(value), 0, 100);
        }
        Raise();
    }

    void Remove(string id)
    {
        bool removed;
        lock (_levels) removed = _levels.Remove(id);
        if (removed) Raise();
    }

    void Raise()
    {
        if (!_disposed) Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Changed = null;
        if (_watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            _watcher.Stop();
    }
}
