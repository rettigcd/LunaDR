namespace LunaDR.CssSpecTests;

/// <summary>
/// CssAuthentication.Unlock's success path (spec 5), against a fake drive that plays its side of a correct handshake from a script.
/// The scripts were made with a known-good implementation (the one that made the vector files). All bytes in them are as they cross the drive interface (wire order: reversed, spec 5),
/// except the bus key, which Unlock returns in host order.
/// </summary>
[Trait(Stage.Name, Stage.Unlock)]
public class HandshakeTests {
	/// <summary>
	/// A drive that answers from a script and records what the host sends.
	/// It does no cryptography: it returns the scripted key 1 and challenge, and only records the host's challenge and key 2.
	/// </summary>
	private sealed class ScriptedDrive(string key1Wire, string driveChallengeWire, bool refuseKey2 = false) : ICssDrive {
		public readonly List<string> Calls = [];
		public string? ChallengeSent, Key2Sent;
		public readonly List<int> Ended = [];

		public int StartSession() { Calls.Add("StartSession"); return 1; }
		public void EndSession(int agid) { Calls.Add("EndSession"); Ended.Add(agid); }
		public void SendChallenge(int agid, ReadOnlySpan<byte> challenge) { Calls.Add("SendChallenge"); ChallengeSent = Convert.ToHexString(challenge); }
		public byte[] ReadKey1(int agid) { Calls.Add("ReadKey1"); return Convert.FromHexString(key1Wire); }
		public byte[] ReadChallenge(int agid) { Calls.Add("ReadChallenge"); return Convert.FromHexString(driveChallengeWire); }
		public void SendKey2(int agid, ReadOnlySpan<byte> key) {
			Calls.Add("SendKey2");
			Key2Sent = Convert.ToHexString(key);
			if (refuseKey2) throw new IOException("key 2 refused");
		}
		public byte[] ReadDiscKey(int agid) { Calls.Add("ReadDiscKey"); return new byte[2048]; }
		public void Dispose() { }
	}

	/// <summary>The host's fixed challenge 00 01 .. 09 (spec 5, step 2), as it goes to the drive.</summary>
	private const string HostChallengeWire = "09080706050403020100";

	[Theory]
	[InlineData(0, "2A74D414FD", "3A291807F6E5D4C3B2A1", "3628E73D23", "CBDC2C8F07")]
	[InlineData(13, "2C1A723BAD", "968778695A4B3C2D1E0F", "CB8B920EB1", "83FA7078DE")]
	[InlineData(31, "1D14099118", "EEDDCCBBAA9988776655", "DEDF087B74", "ACB1BDF4CA")]
	public void Unlock_FullHandshake(int variant, string key1Wire, string driveChallengeWire, string expectedKey2Wire, string expectedBusKey) {
		// Given: a drive using this CSS variant, scripted with its key 1 for the host's fixed challenge and its own challenge.
		_ = variant;   // the variant is implied by key 1; named here for the test case's name
		var drive = new ScriptedDrive(key1Wire, driveChallengeWire);

		// When: the host unlocks it.
		var busKey = CssAuthentication.Unlock(drive);

		// Then: the drive commands came in the handshake's order, ending with the disc key read, and the session was not ended.
		Assert.Equal(["StartSession", "SendChallenge", "ReadKey1", "ReadChallenge", "SendKey2", "ReadDiscKey"], drive.Calls);
		// And: the host sent its fixed challenge, in wire order.
		Assert.Equal(HostChallengeWire, drive.ChallengeSent);
		// And: the host's key 2 is the right answer to the drive's challenge, in wire order.
		Assert.Equal(expectedKey2Wire, drive.Key2Sent);
		// And: the returned bus key is the one both sides now share, in host order.
		Assert.Equal(expectedBusKey, Convert.ToHexString(busKey));
	}

	[Fact]
	public void Unlock_Key1MatchesNoVariant_ThrowsAndEndsTheSession() {
		// Given: a drive whose key 1 (00 00 00 00 00) is not the answer of any of the 32 variants to the host's challenge.
		var drive = new ScriptedDrive("0000000000", "3A291807F6E5D4C3B2A1");

		// When: the host tries to unlock it.
		var unlock = () => CssAuthentication.Unlock(drive);

		// Then: the unlock fails with an IOException.
		Assert.Throws<IOException>(unlock);
		// And: it stopped before reading the drive's challenge, and ended the session.
		Assert.Equal(["StartSession", "SendChallenge", "ReadKey1", "EndSession"], drive.Calls);
	}

	[Fact]
	public void Unlock_DriveRefusesKey2_ThrowsAndEndsTheSession() {
		// Given: a correctly scripted drive (variant 0) that then refuses the host's key 2.
		var drive = new ScriptedDrive("2A74D414FD", "3A291807F6E5D4C3B2A1", refuseKey2: true);

		// When: the host tries to unlock it.
		var unlock = () => CssAuthentication.Unlock(drive);

		// Then: the unlock fails with an IOException.
		Assert.Throws<IOException>(unlock);
		// And: the disc key was never read, and the session was ended.
		Assert.Equal(["StartSession", "SendChallenge", "ReadKey1", "ReadChallenge", "SendKey2", "EndSession"], drive.Calls);
	}
}
