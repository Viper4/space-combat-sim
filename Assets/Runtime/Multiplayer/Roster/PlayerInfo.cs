using System;
using System.Globalization;

[Serializable]
public struct PlayerInfo
{
    public const int UsernameLength = 32;

    public int ClientId;
    public string Username;
    public int Kills;
    public int Deaths;

    public static PlayerInfo Default(int clientId) => new()
    {
        ClientId = clientId,
        Username = $"Player {clientId}"
    };

    internal static bool TryNormalizeUsername(string value, int clientId, out string username)
    {
        username = Default(clientId).Username;
        if (value == null)
        {
            return true;
        }

        if (value.Length > UsernameLength)
        {
            return false;
        }

        value = value.Trim();
        for (int i = 0; i < value.Length; i++)
        {
            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(value, i);
            if (value[i] is '<' or '>' ||
                category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                return false;
            }

            if (char.IsSurrogatePair(value, i))
            {
                i++;
            }
        }

        if (value.Length != 0)
        {
            username = value;
        }

        return true;
    }
}
