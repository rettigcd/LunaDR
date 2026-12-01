namespace LunaDR.CssSpecTests;

/// <summary>
/// CssAuthentication.Unlock's handling of drive errors, with a fake drive.
/// The successful handshake is checked in HandshakeTests (scripted drive) and RecordedHandshakeTests (exchanges recorded with real drives).
/// </summary>
[Trait(Stage.Name, Stage.UnlockErrors)]
public class UnlockTests {
	/// <summary>A drive whose commands fail as configured, and which records the sessions started and ended.</summary>
	private sealed class FakeDrive : ICssDrive {
		public int FreeAgidAfterEnds = 0;   // StartSession fails until this many EndSession calls were made
		public bool RefuseChallenge;
		public readonly List<int> Ended = [];
		public int Started;

		public int StartSession() {
			if (Ended.Count < FreeAgidAfterEnds) throw new IOException("no free AGID");
			Started++;
			return 2;
		}
		public void EndSession(int agid) => Ended.Add(agid);
		public void SendChallenge(int agid, ReadOnlySpan<byte> challenge) {
			Assert.Equal(10, challenge.Length);
			if (RefuseChallenge) throw new IOException("refused");
		}
		public byte[] ReadKey1(int agid) => throw new IOException("not scripted");
		public byte[] ReadChallenge(int agid) => throw new IOException("not scripted");
		public void SendKey2(int agid, ReadOnlySpan<byte> key) => throw new IOException("not scripted");
		public byte[] ReadDiscKey(int agid) => throw new IOException("not scripted");
		public void Dispose() { }
	}

	[Fact]
	public void DriveRefusesHandshake_ThrowsIOException_AndEndsTheSession() {
		// Given: a drive that starts a session (AGID 2) but refuses the host's challenge.
		var drive = new FakeDrive { RefuseChallenge = true };

		// When: we try to unlock it.
		var unlock = () => CssAuthentication.Unlock(drive);

		// Then: the unlock fails with an IOException.
		Assert.Throws<IOException>(unlock);
		// And: the session it started (AGID 2) is ended.
		Assert.Equal([2], drive.Ended);
	}

	[Fact]
	public void NoFreeAgid_EndsSessionsAndRetries() {
		// Given: a drive left with hung sessions, which has no AGID free until two sessions are ended.
		// And: it refuses the host's challenge, so the unlock stops right after the new session starts.
		var drive = new FakeDrive { FreeAgidAfterEnds = 2, RefuseChallenge = true };

		// When: we try to unlock it.
		var unlock = () => CssAuthentication.Unlock(drive);

		// Then: the unlock fails with an IOException (from the refused challenge).
		Assert.Throws<IOException>(unlock);
		// And: one new session was started once an AGID was free.
		Assert.Equal(1, drive.Started);
		// And: sessions 0 and 1 were ended to free an AGID, then the new session (AGID 2) after the refusal.
		Assert.Equal([0, 1, 2], drive.Ended);
	}

	[Fact]
	public void NoAgidEverFree_ThrowsIOException() {
		// Given: a drive that never has an AGID free.
		var drive = new FakeDrive { FreeAgidAfterEnds = int.MaxValue };

		// When: we try to unlock it.
		var unlock = () => CssAuthentication.Unlock(drive);

		// Then: the unlock fails with an IOException.
		Assert.Throws<IOException>(unlock);
		// And: sessions 0..3 were ended in turn, trying to free an AGID.
		Assert.Equal([0, 1, 2, 3], drive.Ended);
		// And: no session was ever started.
		Assert.Equal(0, drive.Started);
	}
}
