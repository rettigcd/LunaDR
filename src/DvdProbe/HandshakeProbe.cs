using System.Runtime.Versioning;
using LunaDR.Core.Bluray;
using LunaDR.Core.Css;
using LunaDR.Core.Dvd;

namespace DvdProbe;

/// <summary>
/// Records one CSS handshake (<see cref="CssAuthentication.Unlock"/>) with a real drive: every <see cref="ICssDrive"/> call and its bytes,
/// in the format the replay test in tests/LunaDR.Css.SpecTests/RecordedHandshakeTests.cs reads.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class HandshakeProbe {
	/// <summary>
	/// A drive that passes every call to a real one and writes a line per call: the call, the AGID, then "&lt;" and the bytes sent,
	/// or "&gt;" and the bytes returned (wire order, hex), or "! IOException" if the drive refused.
	/// The disc key block is recorded by length only: it is specific to the disc and not needed to replay the handshake.
	/// </summary>
	private sealed class RecordingDrive(ICssDrive inner) : ICssDrive {
		public readonly List<string> Lines = [];

		private T Record<T>(string call, Func<T> action, Func<T, string> reply) {
			try {
				T result = action();
				string text = reply(result);
				Lines.Add(text.Length == 0 ? call : $"{call} > {text}");
				return result;
			} catch (IOException) {
				Lines.Add($"{call} ! IOException");
				throw;
			}
		}

		private void Record(string call, Action action) => Record(call, () => { action(); return 0; }, _ => "");

		public int StartSession() => Record("StartSession", inner.StartSession, agid => agid.ToString());
		public void EndSession(int agid) => Record($"EndSession {agid}", () => inner.EndSession(agid));
		public void SendChallenge(int agid, ReadOnlySpan<byte> challenge) {
			byte[] sent = challenge.ToArray();
			Record($"SendChallenge {agid} < {Convert.ToHexString(sent)}", () => inner.SendChallenge(agid, sent));
		}
		public byte[] ReadKey1(int agid) => Record($"ReadKey1 {agid}", () => inner.ReadKey1(agid), Convert.ToHexString);
		public byte[] ReadChallenge(int agid) => Record($"ReadChallenge {agid}", () => inner.ReadChallenge(agid), Convert.ToHexString);
		public void SendKey2(int agid, ReadOnlySpan<byte> key) {
			byte[] sent = key.ToArray();
			Record($"SendKey2 {agid} < {Convert.ToHexString(sent)}", () => inner.SendKey2(agid, sent));
		}
		public byte[] ReadDiscKey(int agid) => Record($"ReadDiscKey {agid}", () => inner.ReadDiscKey(agid), b => $"{b.Length} bytes");
		public void Dispose() => inner.Dispose();
	}

	public static int Run(string driveArg, string? outFile) {
		string videoTs = IfoProbe.ResolveVideoTs(driveArg);
		string letter = Path.GetPathRoot(Path.GetFullPath(videoTs))![..1];

		string model;
		using (var scsi = new WindowsScsiDrive(letter)) {
			var (vendor, product, revision) = scsi.Inquiry();
			model = $"{vendor} {product}, firmware {revision}";
		}
		Console.WriteLine($"Drive {letter}: {model}");
		Console.WriteLine($"Disc: {new DriveInfo(letter).VolumeLabel}, {(DriveUnlocker.IsCssProtected(videoTs) == true ? "CSS-protected" : "not CSS-protected")}");

		string before = TryReadScrambled(videoTs);
		Console.WriteLine($"Reading VTS 1 before the unlock: {before}");

		var recorder = new RecordingDrive(new WindowsCssDrive(letter));
		byte[]? busKey = null;
		string result;
		try {
			busKey = CssAuthentication.Unlock(recorder);
			result = $"BusKey {Convert.ToHexString(busKey)}";
		} catch (IOException ex) {
			result = $"Failed {ex.Message}";
		} finally {
			recorder.Dispose();
		}
		foreach (var line in recorder.Lines) Console.WriteLine($"  {line}");
		Console.WriteLine($"  {result}");

		string after = TryReadScrambled(videoTs);
		Console.WriteLine($"Reading VTS 1 after the unlock: {after}");

		if (outFile is not null) {
			var file = new List<string> {
				$"# CSS handshake recorded with DvdProbe csshandshake on {DateTime.Now:yyyy-MM-dd}.",
				$"# Drive: {model}.",
				$"# Reading VTS 1 before the unlock: {before}; after: {after}.",
				"# One line per ICssDrive call: call, AGID, then '<' bytes sent or '>' reply (hex, wire order), or '! IOException'.",
				"# Last line: the bus key Unlock returned (host order).",
			};
			file.AddRange(recorder.Lines);
			file.Add(result);
			File.WriteAllText(outFile, string.Join("\r\n", file) + "\r\n");
			Console.WriteLine($"Written to {outFile}");
		}
		return busKey is null ? 1 : 0;
	}

	/// <summary>Reads the first 256 sectors of title set 1 and says whether that worked and how many of them are scrambled.</summary>
	private static string TryReadScrambled(string videoTs) {
		try {
			using var reader = VobReader.ForTitleSet(videoTs, 1);
			int count = (int)Math.Min(256, reader.SectorCount);
			var buffer = new byte[count * VobReader.SectorSize];
			reader.Read(0, count, buffer);
			int scrambled = Enumerable.Range(0, count).Count(i => Css.IsScrambled(buffer.AsSpan(i * VobReader.SectorSize, VobReader.SectorSize)));
			return $"ok ({count} sectors, {scrambled} scrambled)";
		} catch (IOException ex) {
			return $"failed ({ex.Message.Split(':')[0].Trim()})";
		}
	}
}
