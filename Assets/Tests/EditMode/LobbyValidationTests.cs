using System;
using System.Text;
using NUnit.Framework;

namespace Redshift.Tests.EditMode
{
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
            bool accepted = PlayerInfo.TryNormalizeUsername(input, _clientId, out string username);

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
            bool accepted = PlayerInfo.TryNormalizeUsername(input, _clientId, out string username);

            Assert.That(accepted, Is.False);
            Assert.That(username, Is.EqualTo("Player 17"));
        }

        [Test]
        public void UsernameEnforcesMaximumLengthBeforeTrimming()
        {
            string maximum = new('A', PlayerInfo.UsernameLength);

            Assert.That(PlayerInfo.TryNormalizeUsername(maximum, _clientId, out string username), Is.True);
            Assert.That(username, Is.EqualTo(maximum));
            Assert.That(PlayerInfo.TryNormalizeUsername(maximum + " ", _clientId, out _), Is.False);
        }

        [TestCase("127.0.0.1", 7771)]
        [TestCase("2001:db8::1", 1)]
        [TestCase("lobby.example.test", 65535)]
        public void InviteRoundTripsEndpointWithSurroundingWhitespace(string address, int expectedPort)
        {
            string invite = LobbyManager.GenerateInviteCode(address, (ushort)expectedPort);

            Assert.That(invite, Does.Not.EndWith("="));
            Assert.That(LobbyManager.TryDecodeInviteCode($" \t{invite}\r\n", out string decodedAddress, out ushort port), Is.True);
            Assert.That(decodedAddress, Is.EqualTo(address));
            Assert.That(port, Is.EqualTo(expectedPort));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("not base64!")]
        public void InviteRejectsEmptyOrUndecodableCodes(string code)
        {
            AssertInvalidInvite(code);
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
            AssertInvalidInvite(Convert.ToBase64String(Encoding.UTF8.GetBytes(endpoint)));
        }

        [Test]
        public void InviteRejectsOversizedCodes() => AssertInvalidInvite(new string('A', 516));

        private static void AssertInvalidInvite(string code)
        {
            Assert.That(LobbyManager.TryDecodeInviteCode(code, out string address, out ushort port), Is.False);
            Assert.That(address, Is.Null);
            Assert.That(port, Is.Zero);
        }
    }
}
