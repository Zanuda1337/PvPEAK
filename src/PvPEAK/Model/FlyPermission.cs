namespace PvPEAK.Model;

internal static class FlyPermission
{
    internal static bool IsAllowed(bool isPvPEAK, bool inRoom, bool isMaster, bool localSetting, bool? roomSetting)
    {
        return !isPvPEAK || !inRoom || isMaster ? localSetting : roomSetting == true;
    }
}

internal sealed class FlyToggle
{
    private bool _enabled;

    internal bool IsActive(bool allowed)
    {
        if (!allowed) _enabled = false;
        return _enabled;
    }

    internal bool Toggle(bool allowed)
    {
        if (!allowed) return IsActive(false);
        _enabled = !_enabled;
        return _enabled;
    }

    internal void Reset() => _enabled = false;
}
