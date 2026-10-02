using System.Collections.Generic;

public static class RadarRegistry
{
    private static uint _nextId;

    private static readonly Dictionary<uint, RadarTarget> targets = new();

    public static uint Register(RadarTarget target)
    {
        uint id = _nextId++;
        targets[id] = target;

        return id;
    }

    public static void Unregister(uint id)
    {
        targets.Remove(id);
    }

    public static bool TryGet(uint id, out RadarTarget target)
    {
        return targets.TryGetValue(id, out target);
    }

    public static void Clear()
    {
        targets.Clear();
        _nextId = 0;
    }
}