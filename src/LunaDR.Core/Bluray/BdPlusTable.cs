using System.Security.Cryptography;

namespace LunaDR.Core.Bluray;

/// <summary>
/// A BD+ conversion table: the list of patches (5 bytes each) that repair the parts of a disc's streams that BD+ deliberately damaged.
/// The table is supplied by the owner as a file named <c>&lt;media key, 32 hex digits&gt;.bin</c> (the libbdplus cache format; LunaDR never downloads it).
/// The owner found the archives of tables (<c>yyyy-MM-dd_bdplus_tables*.7z</c>, re-packed as .zip) through this Doom9 thread:
/// https://forum.doom9.org/showthread.php?p=1886086
/// Two file layouts exist, both read here as libbdplus reads them:
/// a full table (big-endian: 16-bit table count; per table a 32-bit ID, a 16-bit segment count and the segments' file offsets;
/// per segment a 32-bit entry count, the entries' 32-bit packet indexes, then 16 bytes per entry),
/// and a "SEGK" segment-key file (a key and a mask per segment) whose patches are found in descriptors inside the stream itself.
/// A table's ID is the number of the .m2ts clip it patches.
/// Patches are applied to the stream after AACS decryption, at byte offsets counted in 192-byte source packets.
/// </summary>
public sealed class BdPlusTable {
	private const int PatchSize = 5;

	/// <summary>The full-table layout: clip number to its patches, sorted by offset.</summary>
	private readonly Dictionary<uint, Patch[]> _patches = [];

	/// <summary>The "SEGK" layout: clip number to its segments' key (XOR mask over a descriptor) and forensic-mark mask.</summary>
	private readonly Dictionary<uint, SegmentKey?[]> _segmentKeys = [];

	public string Path { get; private init; } = "";

	/// <summary>Number of clips the table has data for.</summary>
	public int ClipCount => _patches.Count + _segmentKeys.Count;

	private readonly record struct Patch(long Offset, byte[] Bytes);

	private sealed record SegmentKey(byte[] Key, byte[] Mask);

	private sealed class Entry {
		public byte Flags;
		public uint Index;
		public int Adjust0, Adjust1, BufferOffset0, BufferOffset1;
		public byte[] Patch0 = [], Patch1 = [];

		public long Offset0 => ((long)Index + Adjust0) * BdPlusPatcher.PacketSize + BufferOffset0;
		public long Offset1 => ((long)Index + Adjust0 + Adjust1) * BdPlusPatcher.PacketSize + BufferOffset1;
	}

	/// <summary>Folders searched for the table (libbdplus's places): next to the program, then %APPDATA%\bdplus\convtab and %LOCALAPPDATA%\bdplus\convtab.</summary>
	public static IEnumerable<string> SearchFolders() {
		yield return System.IO.Path.Combine(AppContext.BaseDirectory, "convtab");
		foreach (var folder in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData }) {
			string dir = Environment.GetFolderPath(folder);
			if (dir.Length > 0) yield return System.IO.Path.Combine(dir, "bdplus", "convtab");
		}
	}

	/// <summary>The folder LunaDR tells the owner to put tables in.</summary>
	public static string PreferredFolder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "bdplus", "convtab");

	/// <summary>Where tables come from (LunaDR never downloads them) and what to do with what was found there.</summary>
	public const string HowToGetTable =
		"WHERE TO GET IT: BD+ tables are shared by the BD+ community; the owner found archives of them in this Doom9 thread: " +
		"https://forum.doom9.org/showthread.php?p=1886086 (the archives there are .7z: unpack them and re-pack the .bin files as .zip, " +
		"or just copy the one .bin file, because LunaDR reads .bin and .zip but not .7z). LunaDR never downloads tables or keys.";

	/// <summary>What happens to a BD+ disc ripped without its table (the first half of every BD+ message).</summary>
	public const string WithoutTable = "Without the table the video will have artifacts (and some audio may be damaged) through the feature.";

	/// <summary>
	/// One line for the user about a BD+ disc: that its table is in use, or what is missing and how to fix that.
	/// Used when the disc is scanned and when it is ripped.
	/// </summary>
	public static string Status(string root) {
		var table = ForDisc(root, out string note);
		return table is null ? "BD+ copy protection. " + WithoutTable + " " + note : note;
	}

	/// <summary>The table file for a media key: the file in the search folders whose name starts with the key's 32 hex digits and ends with .bin; null if none.</summary>
	public static string? Find(byte[] mediaKey) => Find(mediaKey, SearchFolders());

	/// <summary>
	/// In each folder: a loose table file first; failing that, the .zip archives of tables (newest name first, as later updates come later),
	/// from which the table is copied into the folder as a loose file, so that later rips find it at once.
	/// </summary>
	public static string? Find(byte[] mediaKey, IEnumerable<string> folders) {
		string hex = Convert.ToHexString(mediaKey);
		bool Matches(string name) => name.StartsWith(hex, StringComparison.OrdinalIgnoreCase) && name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
		foreach (var folder in folders) {
			if (!Directory.Exists(folder)) continue;
			foreach (var file in Directory.EnumerateFiles(folder, "*.bin")) {
				if (Matches(System.IO.Path.GetFileName(file))) return file;
			}
			foreach (var zip in Directory.EnumerateFiles(folder, "*.zip").OrderByDescending(System.IO.Path.GetFileName, StringComparer.OrdinalIgnoreCase)) {
				try {
					using var archive = System.IO.Compression.ZipFile.OpenRead(zip);
					if (archive.Entries.FirstOrDefault(e => Matches(e.Name)) is not { } entry) continue;
					string target = System.IO.Path.Combine(folder, entry.Name);
					System.IO.Compression.ZipFileExtensions.ExtractToFile(entry, target, overwrite: true);
					return target;
				} catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) {
					// an archive that can't be read or a folder that can't be written to: go on with the next
				}
			}
		}
		return null;
	}

	/// <summary>
	/// The conversion table for a BD+ disc folder, or null with a <paramref name="note"/> that says what is missing:
	/// the key file, the disc's media key in it (the "M" field of its line), or the table file.
	/// </summary>
	public static BdPlusTable? ForDisc(string root, out string note) {
		string ukf = System.IO.Path.Combine(root, "AACS", "Unit_Key_RO.inf");
		if (!File.Exists(ukf)) {
			note = "This disc has no AACS folder, so its BD+ conversion table cannot be looked up.";
			return null;
		}
		string discId = Convert.ToHexString(SHA1.HashData(File.ReadAllBytes(ukf)));
		string? keyFile = KeyDb.Find();
		var entry = keyFile is not null ? KeyDb.Lookup(keyFile, discId) : null;
		if (entry?.MediaKey is not { } mediaKey) {
			string why = keyFile is null ? "No key file (KEYDB.cfg) was found"
				: entry is null ? $"The key file {keyFile} has no line for this disc"
				: $"The key file {keyFile} has a line for this disc but it has no media key";
			note = $"BD+ conversion table needed, but it can't be looked up: {why}. " +
				$"WHAT IS NEEDED: a KEYDB.cfg (libaacs format) whose line for this disc (disc ID {discId}) includes the media key, " +
				"the \"M\" field: 0x" + discId + " = <title> | D | <date> | M | 0x<32 hex digits> | ... (not every key list carries the M field). " +
				$"WHERE: in one of: {string.Join(", ", KeyDb.SearchPaths())}. " +
				"With the media key known, the table itself is then also needed. " + HowToGetTable;
			return null;
		}
		string? file = Find(mediaKey);
		if (file is null) {
			string hex = Convert.ToHexString(mediaKey);
			note = $"BD+ conversion table needed but not found. " +
				$"WHAT IS NEEDED: the table of this disc, a file named {hex}.bin (the media key from the key file, 32 hex digits; " +
				$"it may carry a title after the key, like {hex}_SOME_TITLE.bin), " +
				"in the libbdplus table format (the .bin files of the BD+ table collections are in it). " +
				$"A .zip archive that contains such files also works (LunaDR copies the file out of it on first use). " +
				$"WHERE TO PUT IT: {PreferredFolder} (the other folders searched are {string.Join(", ", SearchFolders().Where(f => f != PreferredFolder))}). " + HowToGetTable;
			return null;
		}
		try {
			var table = Load(file);
			note = $"BD+ conversion table {file} ({table.ClipCount} clip(s)) used.";
			return table;
		} catch (InvalidDataException ex) {
			note = $"The BD+ conversion table {file} is not usable: {ex.Message}";
			return null;
		}
	}

	/// <summary>Reads a table file; throws <see cref="InvalidDataException"/> if it is damaged (or encrypted, which a full table's sanity checks catch).</summary>
	public static BdPlusTable Load(string path) {
		var data = File.ReadAllBytes(path);
		if (data.Length < 2 || data.Length > 0x400000) throw new InvalidDataException("not a conversion table (wrong size).");
		var table = new BdPlusTable { Path = path };
		if (data.Length > 8 && data.AsSpan(0, 5).SequenceEqual("SEGK0"u8)) table.ReadSegmentKeys(data);
		else table.ReadFull(data);
		return table;
	}

	private static uint U32(byte[] d, int p) => (uint)(d[p] << 24 | d[p + 1] << 16 | d[p + 2] << 8 | d[p + 3]);

	private static int U16(byte[] d, int p) => d[p] << 8 | d[p + 1];

	private void ReadFull(byte[] data) {
		int len = data.Length, ptr = 0, offset = 0;
		int tables = U16(data, ptr);
		ptr += 2;
		for (int t = 0; t < tables; t++) {
			if (len < 6 || ptr > len - 6) throw new InvalidDataException("the table is cut short.");
			uint id = U32(data, ptr);
			int segments = U16(data, ptr + 4);
			ptr += 6;
			if (segments == 0) continue;
			var patches = new List<Patch>();
			var previous = (Entry?)null;
			for (int s = 0; s < segments; s++) {
				if (ptr + s * 4 > len - 4) throw new InvalidDataException("the table is cut short.");
				offset = (int)U32(data, ptr + s * 4);
				if (offset < 0 || offset > len - 4) throw new InvalidDataException("a segment offset lies outside the file.");
				uint count = U32(data, offset);
				offset += 4;
				if (count == 0) continue;
				if (count > (uint)len) throw new InvalidDataException("a segment has too many entries.");
				var entries = new Entry[count];
				for (int e = 0; e < entries.Length; e++) {
					if (offset > len - 4) throw new InvalidDataException("the table is cut short.");
					entries[e] = new Entry { Index = U32(data, offset) };
					offset += 4;
				}
				previous = null;
				foreach (var entry in entries) {
					if (len < 16 || offset > len - 16) throw new InvalidDataException("the table is cut short.");
					entry.Flags = data[offset];
					entry.Adjust0 = data[offset + 1] << 4 | data[offset + 2] >> 4;
					entry.Adjust1 = (data[offset + 2] & 0x0F) << 8 | data[offset + 3];
					entry.BufferOffset0 = data[offset + 4];
					entry.BufferOffset1 = data[offset + 5];
					entry.Patch0 = data.AsSpan(offset + 6, PatchSize).ToArray();
					entry.Patch1 = data.AsSpan(offset + 11, PatchSize).ToArray();
					offset += 16;
					if (IsInvalid(entry, previous)) throw new InvalidDataException("an entry fails the sanity checks (a wrong or encrypted table).");
					previous = entry;
					patches.Add(new Patch(entry.Offset0, entry.Patch0));
					patches.Add(new Patch(entry.Offset1, entry.Patch1));
				}
			}
			ptr = offset;   // the next table follows the last entry
			_patches[id] = [.. patches.OrderBy(p => p.Offset)];
		}
	}

	/// <summary>libbdplus's checks for a table that is random or still encrypted (only entries that are always applied are checked).</summary>
	private static bool IsInvalid(Entry e, Entry? previous) {
		if (e.Flags >> 6 == 3) return true;
		if (e.Flags >> 6 != 1) return false;
		if (e.BufferOffset0 is < 8 or > 187 || e.BufferOffset1 is < 8 or > 187) return true;
		return e.Offset0 >= e.Offset1 || (previous is not null && previous.Flags >> 6 == 1 && e.Offset0 < previous.Offset1);
	}

	private void ReadSegmentKeys(byte[] data) {
		int recordSize = 16, ptr = 8;
		if (data.AsSpan(0, 8).SequenceEqual("SEGK0200"u8)) recordSize += 8;
		else if (!data.AsSpan(0, 8).SequenceEqual("SEGK0100"u8)) throw new InvalidDataException("unsupported segment-key file version.");
		while (ptr + 4 + 2 + recordSize <= data.Length) {
			uint id = U32(data, ptr);
			int segment = U16(data, ptr + 4);
			ptr += 6;
			if (!_segmentKeys.TryGetValue(id, out var keys)) keys = [];
			if (keys.Length <= segment) Array.Resize(ref keys, segment + 1);
			var key = data.AsSpan(ptr, 16).ToArray();
			ptr += 16;
			byte[] mask = recordSize >= 24 ? data.AsSpan(ptr, 8).ToArray() : Enumerable.Repeat((byte)0xFF, 8).ToArray();
			if (recordSize >= 24) ptr += 8;
			keys[segment] = new SegmentKey(key, mask);
			_segmentKeys[id] = keys;
		}
	}

	/// <summary>The patcher for one clip (its number is its file name, 00001.m2ts = 1), or null if the table has nothing for it.</summary>
	public BdPlusPatcher? ForClip(int clipNumber) {
		if (_patches.TryGetValue((uint)clipNumber, out var patches)) return patches.Length == 0 ? null : new BdPlusPatcher(patches.Select(p => (p.Offset, p.Bytes)).ToArray());
		if (_segmentKeys.TryGetValue((uint)clipNumber, out var keys)) return new BdPlusPatcher(keys.Select(k => k is null ? ((byte[], byte[])?)null : (k.Key, k.Mask)).ToArray());
		return null;
	}

	/// <summary>The patch list of a full table, for tests.</summary>
	internal IReadOnlyList<(long Offset, byte[] Bytes)> PatchesOf(int clipNumber) =>
		_patches.TryGetValue((uint)clipNumber, out var p) ? p.Select(x => (x.Offset, x.Bytes)).ToList() : [];
}

/// <summary>
/// Applies one clip's BD+ patches to its AACS-decrypted units, which must be given in order (a segment-key table finds its patches in the stream as it goes).
/// </summary>
public sealed class BdPlusPatcher {
	public const int PacketSize = 192, PatchSize = 5;

	private readonly (long Offset, byte[] Bytes)[]? _fixed;   // full table: all patches, sorted by offset
	private readonly (byte[] Key, byte[] Mask)?[]? _segmentKeys;   // segment-key table
	private readonly List<(long Offset, byte[] Bytes)> _pending = [];

	/// <summary>How many patches were written into the stream (a patch cut by a unit's edge counts once for each unit).</summary>
	public int Applied { get; private set; }

	internal BdPlusPatcher((long Offset, byte[] Bytes)[] patches) => _fixed = patches;

	internal BdPlusPatcher((byte[] Key, byte[] Mask)?[] segmentKeys) => _segmentKeys = segmentKeys;

	/// <summary>Patches a decrypted unit (or any run of whole 192-byte packets) that lies at <paramref name="position"/> in the clip file.</summary>
	public void Apply(Span<byte> unit, long position) {
		if (_fixed is not null) {
			Write(unit, position, _fixed, FirstAtOrAfter(_fixed, position - PatchSize + 1));
			return;
		}
		ScanDescriptors(unit, position);
		_pending.RemoveAll(p => p.Offset + PatchSize <= position);
		foreach (var (offset, bytes) in _pending) WriteOne(unit, position, offset, bytes);
	}

	private static int FirstAtOrAfter((long Offset, byte[] Bytes)[] sorted, long offset) {
		int lo = 0, hi = sorted.Length;
		while (lo < hi) {
			int mid = (lo + hi) / 2;
			if (sorted[mid].Offset < offset) lo = mid + 1; else hi = mid;
		}
		return lo;
	}

	private void Write(Span<byte> unit, long position, (long Offset, byte[] Bytes)[] patches, int from) {
		long end = position + unit.Length;
		for (int i = from; i < patches.Length && patches[i].Offset < end; i++) WriteOne(unit, position, patches[i].Offset, patches[i].Bytes);
	}

	private void WriteOne(Span<byte> unit, long position, long offset, byte[] bytes) {
		long from = Math.Max(offset, position), to = Math.Min(offset + bytes.Length, position + unit.Length);
		if (from >= to) return;
		bytes.AsSpan((int)(from - offset), (int)(to - from)).CopyTo(unit[(int)(from - position)..]);
		Applied++;
	}

	/// <summary>
	/// A segment-key table: packets that carry a patch descriptor (a 0x89 descriptor, 20 bytes) hold an entry masked with the segment's key.
	/// Entries of kind 0 are random filler, kind 2 are forensic marks (used only if the segment's mask enables that mark), kind 1 are always applied.
	/// </summary>
	private void ScanDescriptors(Span<byte> unit, long position) {
		for (int p = 0; p + PacketSize <= unit.Length; p += PacketSize) {
			var pkt = unit.Slice(p, PacketSize);
			if (!(pkt[5] == 0x41 && pkt[6] == 0x00 && (pkt[7] & 0x20) == 0 && pkt[4] == 0x47 && pkt[21] == 0x89 && pkt[22] == 0x14)) continue;
			var d = pkt[21..];
			int segment = d[2] << 8 | d[3];
			if (segment >= _segmentKeys!.Length || _segmentKeys[segment] is not { } sk) continue;
			var m = sk.Key;
			if (m.All(b => b == 0)) continue;   // no key for this segment
			int kind = (d[4] ^ m[0]) >> 6;
			if (kind is 0 or 3) continue;
			if (kind == 2) {
				int bit = (d[4] ^ m[0]) & 0x3F;
				if ((sk.Mask[7 - (bit >> 3)] & 1 << (bit & 7)) == 0) continue;
			}
			long spn = (position + p) / PacketSize;
			int adjust0 = (d[5] ^ m[1]) << 4 | (d[6] ^ m[2]) >> 4;
			int adjust1 = ((d[6] ^ m[2]) & 0x0F) << 8 | (d[7] ^ m[3]);
			int bufferOffset0 = d[8] ^ m[4], bufferOffset1 = d[9] ^ m[5];
			var patch0 = new byte[PatchSize];
			var patch1 = new byte[PatchSize];
			for (int i = 0; i < PatchSize; i++) {
				patch0[i] = (byte)(d[10 + i] ^ m[6 + i]);
				patch1[i] = (byte)(d[15 + i] ^ m[11 + i]);
			}
			_pending.Add(((spn + adjust0) * PacketSize + bufferOffset0, patch0));
			_pending.Add(((spn + adjust0 + adjust1) * PacketSize + bufferOffset1, patch1));
		}
	}
}
