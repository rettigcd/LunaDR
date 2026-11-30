namespace LunaDR.CssSpecTests;

/// <summary>
/// CssAuthentication.Unlock's handling of drive errors, with a fake drive.
/// The successful handshake is checked against recorded drive exchanges (plan step 3).
/// </summary>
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
		// Given a drive that starts a session (AGID 2) but refuses the host's challenge.
		var drive = new FakeDrive { RefuseChallenge = true };

		// When we try to unlock it.
		var unlock = () => CssAuthentication.Unlock(drive);

		// Then the unlock fails with an IOException, and the session it started is ended.
		Assert.Throws<IOException>(unlock);
		Assert.Equal([2], drive.Ended);
	}

	[Fact]
	public void NoFreeAgid_EndsSessionsAndRetries() {
		// Given a drive left with hung sessions: it has no AGID free until two sessions are ended, and then refuses the challenge.
		var drive = new FakeDrive { FreeAgidAfterEnds = 2, RefuseChallenge = true };

		// When we try to unlock it.
		var unlock = () => CssAuthentication.Unlock(drive);

		// Then sessions 0 and 1 are ended to free an AGID, one new session (AGID 2) is started,
		// and that session is ended again when the drive refuses the challenge.
		Assert.Throws<IOException>(unlock);
		Assert.Equal(1, drive.Started);
		Assert.Equal([0, 1, 2], drive.Ended);
	}

	[Fact]
	public void NoAgidEverFree_ThrowsIOException() {
		// Given a drive that never has an AGID free.
		var drive = new FakeDrive { FreeAgidAfterEnds = int.MaxValue };

		// When we try to unlock it.
		var unlock = () => CssAuthentication.Unlock(drive);

		// Then sessions 0..3 are ended in turn to free one, no session is ever started, and the unlock fails with an IOException.
		Assert.Throws<IOException>(unlock);
		Assert.Equal([0, 1, 2, 3], drive.Ended);
		Assert.Equal(0, drive.Started);
	}
}
