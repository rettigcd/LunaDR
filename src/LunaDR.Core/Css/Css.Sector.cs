// Clean-room CSS (docs/clean-css/plan.md): part of the contract handed to the clean side; written new, not derived from libdvdcss.
// The rest of the Css class (descrambling and key recovery) is in Css.cs.

namespace LunaDR.Core.Css;

public static partial class Css {
	/// <summary>Size of a DVD sector, in bytes; each one holds one MPEG-2 program stream pack.</summary>
	public const int SectorSize = 2048;

	/// <summary>
	/// True if the sector is an MPEG-2 pack whose first PES packet is marked scrambled (PES_scrambling_control, byte 0x14, bits 0x30, not zero).
	/// A sector that does not start with a pack header (00 00 01 BA) is never scrambled.
	/// Neither are packets that CSS leaves in the clear: the system header (stream ID 0xBB), padding (0xBE) and private stream 2 (0xBF, navigation).
	/// </summary>
	public static bool IsScrambled(ReadOnlySpan<byte> sector) {
		bool packHeader = sector[0] == 0 && sector[1] == 0 && sector[2] == 1 && sector[3] == 0xBA;
		if (!packHeader) return false;
		if (sector[0x11] is 0xBB or 0xBE or 0xBF) return false;
		return (sector[0x14] & 0x30) != 0;
	}
}
