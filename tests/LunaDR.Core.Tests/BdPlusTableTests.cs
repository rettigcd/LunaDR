using LunaDR.Core.Bluray;

namespace LunaDR.Core.Tests;

/// <summary>BD+ conversion tables (the libbdplus cache file format) and applying their patches to decrypted units.</summary>
public class BdPlusTableTests {
	private static readonly byte[] Patch0 = [1, 2, 3, 4, 5], Patch1 = [6, 7, 8, 9, 10];

	/// <summary>A full table for clip 1 with one entry: packet index 3, patch 0 at byte 10 of packet 3, patch 1 at byte 20 of packet 4.</summary>
	private static byte[] FullTable(byte flags = 0x40) {
		var t = new List<byte>();
		void U16(int v) => t.AddRange([(byte)(v >> 8), (byte)v]);
		void U32(uint v) => t.AddRange([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
		U16(1);   // tables
		U32(1);   // clip 00001.m2ts
		U16(1);   // segments
		U32(12);   // the segment starts here
		U32(1);   // entries
		U32(3);   // entry's packet index
		t.AddRange([flags, 0x00, 0x00, 0x01, 10, 20]);   // flags, address adjusts 0 and 1, buffer offsets
		t.AddRange(Patch0);
		t.AddRange(Patch1);
		return [.. t];
	}

	private static string Save(byte[] data) {
		string file = Path.Combine(Path.GetTempPath(), "bdplus-table-" + Guid.NewGuid().ToString("N") + ".bin");
		File.WriteAllBytes(file, data);
		return file;
	}

	[Fact]
	public void FullTable_PatchesAreWrittenAtTheirOffsets() {
		string file = Save(FullTable());
		try {
			var patcher = BdPlusTable.Load(file).ForClip(1)!;
			var unit = new byte[6144];
			patcher.Apply(unit, 0);
			Assert.Equal(Patch0, unit[(3 * 192 + 10)..(3 * 192 + 15)]);
			Assert.Equal(Patch1, unit[(4 * 192 + 20)..(4 * 192 + 25)]);
			Assert.Equal(10, unit.Count(b => b != 0));
			Assert.Equal(2, patcher.Applied);
		} finally {
			File.Delete(file);
		}
	}

	[Fact]
	public void FullTable_APatchCutByTheEdgeOfAUnitIsCompletedInTheNext() {
		string file = Save(FullTable());
		try {
			var patcher = BdPlusTable.Load(file).ForClip(1)!;
			var first = new byte[3 * 192 + 12];   // ends 2 bytes into patch 0
			var second = new byte[6144];
			patcher.Apply(first, 0);
			patcher.Apply(second, first.Length);
			Assert.Equal(Patch0[..2], first[^2..]);
			Assert.Equal(Patch0[2..], second[..3]);
		} finally {
			File.Delete(file);
		}
	}

	[Fact]
	public void FullTable_OtherClipsHaveNoPatcher() {
		string file = Save(FullTable());
		try {
			Assert.Null(BdPlusTable.Load(file).ForClip(2));
		} finally {
			File.Delete(file);
		}
	}

	[Fact]
	public void ATableThatFailsTheSanityChecks_IsRejected() {
		string file = Save(FullTable(flags: 0xC0));   // the flag value 3 never occurs in a real table
		try {
			Assert.Throws<InvalidDataException>(() => BdPlusTable.Load(file));
		} finally {
			File.Delete(file);
		}
	}

	[Fact]
	public void SegmentKeyTable_PatchesComeFromMaskedDescriptorsInTheStream() {
		// The table has only a key (mask) per segment; the patch itself sits, XORed with the key, in a descriptor of a stream packet.
		byte[] key = [.. Enumerable.Range(1, 16).Select(i => (byte)(i * 11))];
		var table = new List<byte>("SEGK0100"u8.ToArray());
		table.AddRange([0, 0, 0, 7, 0, 0]);   // clip 7, segment 0
		table.AddRange(key);
		string file = Save([.. table]);
		try {
			var patcher = BdPlusTable.Load(file).ForClip(7)!;
			var unit = new byte[6144];
			for (int p = 0; p < unit.Length; p += 192) unit[p + 4] = 0x47;
			// Packet 2 carries the descriptor: kind 1, patch 0 in packet 2 + 5 at byte 30, patch 1 in the same packet + 1 at byte 40.
			var packet = unit.AsSpan(2 * 192, 192);
			packet[5] = 0x41;
			packet[6] = 0x00;
			packet[7] = 0x10;
			packet[21] = 0x89;
			packet[22] = 0x14;
			packet[23] = 0;
			packet[24] = 0;   // segment 0
							  // Kind 1; the two 12-bit address adjusts are 5 (bytes 0x00 0x5_) and 1 (0x_0 0x01); buffer offsets 30 and 40.
			byte[] plain = [0x40, 0x00, 0x50, 0x01, 30, 40, .. Patch0, .. Patch1];
			// Descriptor bytes d[4..19] = plain XOR key; d starts at packet byte 21, so d[4] is packet byte 25.
			for (int i = 0; i < plain.Length; i++) packet[25 + i] = (byte)(plain[i] ^ key[i]);
			patcher.Apply(unit, 0);
			long offset0 = (2 + 5) * 192 + 30, offset1 = (2 + 5 + 1) * 192 + 40;
			Assert.Equal(Patch0, unit[(int)offset0..((int)offset0 + 5)]);
			Assert.Equal(Patch1, unit[(int)offset1..((int)offset1 + 5)]);
		} finally {
			File.Delete(file);
		}
	}

	[Fact]
	public void ATableInAZipArchive_IsCopiedOutAsALooseFile() {
		string folder = Path.Combine(Path.GetTempPath(), "bdplus-zip-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		try {
			byte[] key = Convert.FromHexString("0123456789ABCDEF0123456789ABCDEF");
			using (var zip = System.IO.Compression.ZipFile.Open(Path.Combine(folder, "2020_update.zip"), System.IO.Compression.ZipArchiveMode.Create)) {
				foreach (var (name, data) in new[] { ("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF_OTHER.bin", new byte[] { 1, 2 }), ("0123456789abcdef0123456789abcdef_SOME_DISC.bin", FullTable()) }) {
					using var s = zip.CreateEntry(name).Open();
					s.Write(data);
				}
			}
			string? found = BdPlusTable.Find(key, [Path.Combine(folder, "missing"), folder]);
			Assert.Equal(Path.Combine(folder, "0123456789abcdef0123456789abcdef_SOME_DISC.bin"), found);
			Assert.NotNull(BdPlusTable.Load(found!).ForClip(1));
			Assert.Equal(found, BdPlusTable.Find(key, [folder]));   // the second time it is a loose file
			Assert.Null(BdPlusTable.Find(Convert.FromHexString("00000000000000000000000000000001"), [folder]));
		} finally {
			Directory.Delete(folder, true);
		}
	}

	[Fact]
	public void TheMessageForAMissingTable_SaysWhatToGetWhereToPutItAndWhereToFindIt() {
		string note = BdPlusTable.HowToGetTable;
		Assert.Contains("forum.doom9.org", note);
		Assert.Contains(".7z", note);
		Assert.Contains(".zip", note);
		Assert.EndsWith(Path.Combine("bdplus", "convtab"), BdPlusTable.PreferredFolder);
	}

	[Fact]
	public void TheKeyFileLine_GivesTheMediaKey() {
		var entry = KeyDb.ParseLine("0x" + new string('A', 40) + " = Some Disc | D | 2012-01-01 | M | 0x" + new string('1', 32) + " | V | 0x" + new string('2', 32))!;
		Assert.Equal(Convert.FromHexString(new string('1', 32)), entry.MediaKey);
		Assert.Equal(Convert.FromHexString(new string('2', 32)), entry.Vuk);
		Assert.Null(KeyDb.ParseLine("0x" + new string('A', 40) + " = No media key | V | 0x" + new string('2', 32))!.MediaKey);
	}
}
