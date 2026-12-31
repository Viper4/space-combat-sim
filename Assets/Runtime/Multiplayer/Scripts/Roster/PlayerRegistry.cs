using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

public static class PlayerRegistry
{
    private static readonly IReadOnlyDictionary<int, PlayerInfo> EmptyPlayers =
        new ReadOnlyDictionary<int, PlayerInfo>(new Dictionary<int, PlayerInfo>());

    public static IReadOnlyDictionary<int, PlayerInfo> Players =>
        PlayerInfoRelay.Instance != null ? PlayerInfoRelay.Instance.Players : EmptyPlayers;

    public static event Action Changed;

    public static bool TryGetPlayer(int clientId, out PlayerInfo info)
    {
        return Players.TryGetValue(clientId, out info);
    }

    internal static void NotifyChanged() => Changed?.Invoke();
}
