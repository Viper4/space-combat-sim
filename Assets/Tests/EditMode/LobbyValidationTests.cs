using System;
using System.Text;
using NUnit.Framework;

public sealed class LobbyValidationTests
{
    private const int _clientId = 17;

    [TestCase(null, "Player 17")]
    [TestCase("", "Player 17")]
    [TestCase(" \t ", "Player 17")]
    [TestCase("  Lyra Prime  ", "Lyra Prime")]
    [TestCase("  Léa 🛰  ", "Léa 🛰")]
    public void UsernameNormalizesValidInput(string input, string expected)
    {
        // Act
        bool accepted = PlayerInfo.TryNormalizeUsername(input, _clientId, out string username);

        // Assert
        Assert.That(accepted, Is.True);
        Assert.That(username, Is.EqualTo(expected));
    }

    [TestCase("<b>Lyra</b>")]
    [TestCase("Lyra>")]
    [TestCase("Lyr\ta")]
    [TestCase("Lyra\u202EPrime")]
    [TestCase("Lyra\u2028Prime")]
    public void UsernameRejectsMarkupAndInvisibleControlCharacters(string input)
    {
        // Act
        bool accepted = PlayerInfo.TryNormalizeUsername(input, _clientId, out string username);

        // Assert
        Assert.That(accepted, Is.False);
        Assert.That(username, Is.EqualTo("Player 17"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void UsernameChecksMaximumLengthBeforeTrimming(bool appendWhitespace)
    {
        // Arrange
        string maximum = new('A', PlayerInfo.UsernameLength);
        string input = appendWhitespace ? maximum + " " : maximum;

        // Act
        bool accepted = PlayerInfo.TryNormalizeUsername(input, _clientId, out string username);

        // Assert
        Assert.That(accepted, Is.EqualTo(!appendWhitespace));
        Assert.That(username, Is.EqualTo(appendWhitespace ? "Player 17" : maximum));
    }

    [Test]
    public void InviteEncoderOmitsBase64Padding()
    {
        // Act
        string invite = LobbyManager.GenerateInviteCode("127.0.0.1", 7771);

        // Assert
        Assert.That(invite, Does.Not.EndWith("="));
    }

    [TestCase("127.0.0.1:7771", "127.0.0.1", 7771)]
    [TestCase("2001:db8::1:1", "2001:db8::1", 1)]
    [TestCase("lobby.example.test:65535", "lobby.example.test", 65535)]
    public void InviteDecoderAcceptsSurroundingWhitespace(string endpoint, string expectedAddress, int expectedPort)
    {
        // Arrange
        string code = EncodeInvite(endpoint).TrimEnd('=');

        // Act
        bool decoded = LobbyManager.TryDecodeInviteCode($" \t{code}\r\n", out string address, out ushort port);

        // Assert
        Assert.That(decoded, Is.True);
        Assert.That(address, Is.EqualTo(expectedAddress));
        Assert.That(port, Is.EqualTo(expectedPort));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("not base64!")]
    [TestCaseSource(nameof(OversizedCodes))]
    public void InviteRejectsEmptyUndecodableOrOversizedCodes(string code)
    {
        // Act
        bool decoded = LobbyManager.TryDecodeInviteCode(code, out string address, out ushort port);

        // Assert
        Assert.That(decoded, Is.False);
        Assert.That(address, Is.Null);
        Assert.That(port, Is.Zero);
    }

    [TestCase("localhost")]
    [TestCase(":7771")]
    [TestCase("invalid host:7771")]
    [TestCase("localhost:")]
    [TestCase("localhost:0")]
    [TestCase("localhost:-1")]
    [TestCase("localhost:65536")]
    public void InviteRejectsInvalidDecodedEndpoints(string endpoint)
    {
        // Arrange
        string code = EncodeInvite(endpoint);

        // Act
        bool decoded = LobbyManager.TryDecodeInviteCode(code, out string address, out ushort port);

        // Assert
        Assert.That(decoded, Is.False);
        Assert.That(address, Is.Null);
        Assert.That(port, Is.Zero);
    }

    private static readonly string[] OversizedCodes = { new string('A', 516) };

    private static string EncodeInvite(string endpoint) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(endpoint));
}
