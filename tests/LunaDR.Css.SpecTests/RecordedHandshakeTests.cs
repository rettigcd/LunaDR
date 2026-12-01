namespace LunaDR.CssSpecTests;

/// <summary>
/// CssAuthentication.Unlock against handshakes recorded with real drives (Recordings/*.txt, written by the probe command <c>csshandshake</c>).
/// Each recording lists every drive call of one successful unlock with the bytes that crossed the drive interface (wire order, spec 5).
/// The drive accepted the host's key 2 and allowed reading scrambled sectors afterwards, so the recorded exchange is a correct one.
/// </summary>
[Trait(Stage.Name, Stage.Unlock)]
public class RecordedHandshakeTests {
	/// <summary>
	/// A drive that replays a recording: each call must be the next recorded one, with the same AGID and the same bytes sent;
	/// it then returns the recorded reply, or throws if the real drive refused.
	/// </summary>
	private sealed class ReplayDrive(IEnumerable<string> lines) : ICssDrive {
		private readonly Queue<string> _lines = new(lines);

		public int Remaining => _lines.Count;

		/// <summary>Checks that <paramref name="request"/> is the next recorded call and returns its reply (the text after " > ").</summary>
		private string Next(string request) {
			Assert.True(_lines.Count > 0, $"Unlock made a call not in the recording: {request}");
			string line = _lines.Dequeue();
			int replyAt = line.IndexOfAny(['>', '!']);
			string recorded = replyAt < 0 ? line : line[..replyAt].TrimEnd();
			Assert.Equal(recorded, request);
			if (replyAt < 0) return "";
			if (line[replyAt] == '!') throw new IOException($"the recorded drive refused: {line}");
			return line[(replyAt + 1)..].Trim();
		}

		public int StartSession() => int.Parse(Next("StartSession"));
		public void EndSession(int agid) => Next($"EndSession {agid}");
		public void SendChallenge(int agid, ReadOnlySpan<byte> challenge) => Next($"SendChallenge {agid} < {Convert.ToHexString(challenge)}");
		public byte[] ReadKey1(int agid) => Convert.FromHexString(Next($"ReadKey1 {agid}"));
		public byte[] ReadChallenge(int agid) => Convert.FromHexString(Next($"ReadChallenge {agid}"));
		public void SendKey2(int agid, ReadOnlySpan<byte> key) => Next($"SendKey2 {agid} < {Convert.ToHexString(key)}");
		public byte[] ReadDiscKey(int agid) {
			Assert.Equal("2048 bytes", Next($"ReadDiscKey {agid}"));
			return new byte[2048];
		}
		public void Dispose() { }
	}

	public static TheoryData<string> Recordings() =>
		[.. Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Recordings"), "*.txt").Select(Path.GetFileName).Order()!];

	[Theory]
	[MemberData(nameof(Recordings))]
	public void Unlock_ReplaysRecordedHandshake(string recording) {
		// Given: a drive replaying a handshake recorded with a real drive, which ended with this bus key.
		var lines = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Recordings", recording))
			.Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
		string expectedBusKey = lines[^1].Split(' ')[1];
		Assert.StartsWith("BusKey ", lines[^1]);
		var drive = new ReplayDrive(lines[..^1]);

		// When: the host unlocks it.
		var busKey = CssAuthentication.Unlock(drive);

		// Then: the host made exactly the recorded calls, sending the recorded bytes (checked by the drive on each call).
		Assert.Equal(0, drive.Remaining);
		// And: it returned the recorded bus key.
		Assert.Equal(expectedBusKey, Convert.ToHexString(busKey));
	}
}
