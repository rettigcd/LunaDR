using LunaDR.Core.Ripping;

namespace LunaDR.Core.Bluray;

/// <summary>One Blu-ray title (a playlist) as listed to the user, like a row in MakeMKV's title list.</summary>
public sealed record BdTitle(
	int Playlist,                      // playlist number: 800 for 00800.mpls (also the number used to rip it)
	long DurationNs,
	int Chapters,
	long SizeBytes,                    // estimated: each play item's share of its clip file
	string Video,                      // e.g. "H.264 1080p 23.976"
	IReadOnlyList<string> Audio,       // e.g. "TrueHD multi-channel eng"
	IReadOnlyList<string> Subtitles,   // languages of the PGS tracks
	IReadOnlyList<string> Clips,       // clip names in play order, e.g. "00113"
	int Angles) {
	/// <summary>Set when this playlist plays the same clips with the same in/out times as an earlier one.</summary>
	public int? DuplicateOf { get; init; }
}

public sealed record BdDiscSummary(string Root, string VolumeName, IReadOnlyList<BdTitle> Titles) {
	/// <summary>True if the disc has BD+ copy protection (see <see cref="BdScanner.HasBdPlus"/>).</summary>
	public bool HasBdPlus { get; init; }

	/// <summary>Which playlists play which parts of which clips (the Blu-ray version of the DVD cell map); rows longest playlist first.</summary>
	public CellMap? Segments { get; init; }
}

/// <summary>Reads a Blu-ray disc's playlists into a title list (plan step BR2).</summary>
public static class BdScanner {
	/// <summary>True if <paramref name="root"/> (a drive root or a folder) holds a Blu-ray disc structure (BDMV/index.bdmv).</summary>
	public static bool IsBluray(string root) => File.Exists(Path.Combine(root, "BDMV", "index.bdmv"));

	/// <summary>Turns "disc:N", "E:" or a path (the disc root, or its BDMV folder) into the disc root, or null if it holds no Blu-ray structure.</summary>
	public static string? ResolveRoot(string disc) {
		if (disc.StartsWith("disc:", StringComparison.OrdinalIgnoreCase)) {
			int n = int.Parse(disc[5..]);
			var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.CDRom).ToList();
			if (n >= drives.Count) return null;
			disc = drives[n].RootDirectory.FullName;
		} else if (OperatingSystem.IsWindows() && disc.Length <= 3 && disc.TrimEnd(':', '\\').Length == 1) {
			disc = disc.TrimEnd(':', '\\') + @":\";
		}
		if (Path.GetFileName(Path.TrimEndingDirectorySeparator(disc)).Equals("BDMV", StringComparison.OrdinalIgnoreCase))
			disc = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(disc))!;
		return IsBluray(disc) ? disc : null;
	}

	/// <summary>The disc's volume label (drive root) or folder name (a copy on disk).</summary>
	public static string VolumeName(string root) {
		try {
			var info = new DriveInfo(root);
			if (info.IsReady && Path.TrimEndingDirectorySeparator(info.RootDirectory.FullName) == Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)))
				return info.VolumeLabel;
		} catch (ArgumentException) {
		}
		return Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));
	}

	public static Mpls LoadPlaylist(string root, int number) {
		string name = $"{number:00000}";
		return Mpls.Parse(File.ReadAllBytes(Path.Combine(root, "BDMV", "PLAYLIST", name + ".mpls")), name);
	}

	public static BdDiscSummary Scan(string root) {
		var clips = new Dictionary<string, (long Bytes, long Ticks)>();
		(long, long) Clip(string id) {
			if (!clips.TryGetValue(id, out var c)) {
				string clpi = Path.Combine(root, "BDMV", "CLIPINF", id + ".clpi");
				string m2ts = Path.Combine(root, "BDMV", "STREAM", id + ".m2ts");
				long bytes = File.Exists(m2ts) ? new FileInfo(m2ts).Length : 0;
				long ticks = File.Exists(clpi) ? Clpi.Parse(File.ReadAllBytes(clpi)).DurationTicks : 0;
				clips[id] = c = (bytes, ticks);
			}
			return c;
		}

		var titles = new List<BdTitle>();
		var seen = new Dictionary<string, int>();
		var playlists = new List<(int, Mpls)>();
		foreach (var file in Directory.GetFiles(Path.Combine(root, "BDMV", "PLAYLIST"), "*.mpls").Order(StringComparer.OrdinalIgnoreCase)) {
			string name = Path.GetFileNameWithoutExtension(file);
			if (!int.TryParse(name, out int number)) continue;
			Mpls mpls;
			try {
				mpls = Mpls.Parse(File.ReadAllBytes(file), name);
			} catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException or IndexOutOfRangeException) {
				continue;   // damaged or deliberately malformed playlist (some discs carry decoys)
			}
			if (mpls.Items.Count == 0) continue;
			var title = Describe(number, mpls, Clip);
			string key = string.Join(";", mpls.Items.Select(i => $"{i.ClipId}:{i.InTime}-{i.OutTime}"));
			if (seen.TryGetValue(key, out int first)) title = title with { DuplicateOf = first };
			else seen[key] = number;
			titles.Add(title);
			playlists.Add((number, mpls));
		}
		var longestFirst = playlists.Zip(titles).OrderByDescending(p => p.Second.DurationNs).Select(p => p.First);
		return new BdDiscSummary(root, VolumeName(root), titles) { Segments = BdSegmentMap.Build(longestFirst), HasBdPlus = HasBdPlus(root) };
	}

	/// <summary>
	/// True if the disc has BD+ copy protection: a BDSVM folder whose files start with "BDSVM_CC" (the BD+ virtual machine's code).
	/// A BD+ disc has parts of its video (and sometimes audio) deliberately damaged, which the BD+ virtual machine repairs while playing.
	/// Decrypting with AACS alone, as LunaDR does, leaves the damage: artifacts through the whole feature.
	/// </summary>
	public static bool HasBdPlus(string root) {
		try {
			string folder = Path.Combine(root, "BDSVM");
			if (!Directory.Exists(folder)) return false;
			var magic = "BDSVM_CC"u8;
			var head = new byte[magic.Length];
			foreach (var file in Directory.EnumerateFiles(folder, "*.svm")) {
				using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
				if (fs.Read(head) == head.Length && head.AsSpan().SequenceEqual(magic)) return true;
			}
		} catch (IOException) {
		} catch (UnauthorizedAccessException) {
		}
		return false;
	}

	/// <summary>The text that says a BD+ disc cannot be ripped cleanly (shown when the disc is scanned and again with the rip's warnings).</summary>
	public const string BdPlusNote = "BD+ copy protection: LunaDR can repair it only with the disc's BD+ conversion table (a <media key>.bin file in %APPDATA%\\bdplus\\convtab, the media key coming from the \"M\" field of the disc's KEYDB.cfg line); without it the video will have artifacts (and some audio may be damaged) through the feature.";

	private static BdTitle Describe(int number, Mpls mpls, Func<string, (long Bytes, long Ticks)> clip) {
		long size = 0;
		foreach (var item in mpls.Items) {
			var (bytes, ticks) = clip(item.ClipId);
			size += ticks <= 0 ? bytes : (long)(bytes * Math.Min(1.0, (double)(item.OutTime - item.InTime) / ticks));
		}
		var first = mpls.Items[0];
		var v = first.Video.FirstOrDefault();
		string video = v is null ? "" : $"{v.CodecName} {v.VideoFormat} {v.FrameRate:0.###}";
		var audio = first.Audio.Select(a => $"{a.CodecName} {a.ChannelLayout} {a.Language}".Replace("  ", " ")).ToList();
		var subtitles = first.Subtitles.Where(s => s.CodingType == 0x90).Select(s => s.Language ?? "und").ToList();
		return new BdTitle(number, mpls.DurationNs, mpls.ChapterStartsNs().Count, size, video, audio, subtitles,
			mpls.Items.Select(i => i.ClipId).ToList(), mpls.Items.Max(i => i.Angles));
	}

	/// <summary>Output file name: "&lt;Disc name&gt; - playlist 00800.mkv" (the number traces the file back to the disc's playlist).</summary>
	public static string FileName(string discName, int playlist) => OutputNaming.Sanitize($"{discName} - playlist {playlist:00000}.mkv");
}
