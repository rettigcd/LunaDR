namespace LunaDR.CssSpecTests;

/// <summary>Builds synthetic DVD sectors (MPEG-2 packs) for the tests.</summary>
internal static class Sectors {
	/// <summary>
	/// A 2048-byte pack: pack header (00 00 01 BA) and a PES packet with the given stream ID at 0x0E..0x11,
	/// PES_scrambling_control set to <paramref name="scrambling"/> (0..3) at byte 0x14, and a byte pattern from 0x15 on.
	/// </summary>
	public static byte[] Pack(byte streamId = 0xE0, int scrambling = 1, int seed = 0) {
		var s = new byte[Css.SectorSize];
		for (int i = 0x15; i < s.Length; i++) s[i] = (byte)(i * 7 + seed);
		s[0] = 0; s[1] = 0; s[2] = 1; s[3] = 0xBA;
		s[0x0E] = 0; s[0x0F] = 0; s[0x10] = 1; s[0x11] = streamId;
		s[0x14] = (byte)(0x80 | (scrambling & 3) << 4);
		return s;
	}
}
