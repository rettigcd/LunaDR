namespace LunaDR.CssSpecTests;

/// <summary>
/// CssAuthentication.Unlock's handling of drive errors, with a fake drive.
/// The successful handshake is checked against recorded drive exchanges (plan step 4).
/// </summary>
public class UnlockTests {
	/// <summary>A drive whose commands fail as configured, and which records the sessions ended.</summary>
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
		var drive = new FakeDrive { RefuseChallenge = true };
		Assert.Throws<IOException>(() => CssAuthentication.Unlock(drive));
		Assert.Equal([2], drive.Ended);
	}

	[Fact]
	public void NoFreeAgid_EndsSessionsAndRetries() {
		// A drive left with hung sessions has no AGID free; ending sessions 0..3 frees one.
		var drive = new FakeDrive { FreeAgidAfterEnds = 2, RefuseChallenge = true };
		Assert.Throws<IOException>(() => CssAuthentication.Unlock(drive));
		Assert.Equal(1, drive.Started);
		Assert.Equal([0, 1, 2], drive.Ended);   // AGIDs 0 and 1 to free one, then the new session (AGID 2) after the refusal
	}

	[Fact]
	public void NoAgidEverFree_ThrowsIOException() {
		var drive = new FakeDrive { FreeAgidAfterEnds = int.MaxValue };
		Assert.Throws<IOException>(() => CssAuthentication.Unlock(drive));
		Assert.Equal([0, 1, 2, 3], drive.Ended);
		Assert.Equal(0, drive.Started);
	}
}
