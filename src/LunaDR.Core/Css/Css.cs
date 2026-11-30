// CSS (Content Scrambling System) descrambling and title-key recovery.
//
// ==== LICENSE NOTE: GPL v2 or later (ported from libdvdcss) ====
// This file is a C# port of libdvdcss src/css.c (dvdcss_unscramble, RecoverTitleKey, AttackPattern),
// Copyright (C) 1999-2001 VideoLAN, licensed under the GNU GPL v2 or later.
// The key-recovery attack is Ethan Hawke's DeCSSPlus attack as modified in libdvdcss.
// Because of this file, the program as a whole must be distributed under the GPL.
// GPL-derived files in this repo (replace all of them to drop the GPL requirement):
//   src/LunaDR.Core/Css/Css.cs        (this file)
//   src/LunaDR.Core/Css/CssTables.cs
//   src/LunaDR.Core/Css/CssAuthentication.cs
// ================================================================
//
// How CSS scrambles a sector:
//   * Each 2048-byte sector is an MPEG-2 pack. If the PES_scrambling_control bits
//     (byte 0x14, mask 0x30) are set, bytes 0x80..0x7FF are scrambled; 0x00..0x7F are clear.
//   * The keystream comes from two LFSRs (17-bit and 25-bit) seeded with
//     (title key XOR the 5 "seed" bytes at 0x54..0x58 of that sector).
//   * Each scrambled byte b becomes Tab1[b] XOR keystream-byte.

using static LunaDR.Core.Css.CssTables;

namespace LunaDR.Core.Css;

// CssKey, SectorSize and IsScrambled are in the clean-room contract files (CssKey.cs, Css.Sector.cs).
public static partial class Css {
	/// <summary>Descramble one sector in place with the title key. Clears the scrambling bits.</summary>
	public static void Unscramble(CssKey key, Span<byte> sector) {
		if ((sector[0x14] & 0x30) == 0) return;

		Span<byte> keystream = stackalloc byte[SectorSize - 0x80];
		CssParts.Keystream(key, sector.Slice(0x54, 5), keystream);
		for (int i = 0x80; i < SectorSize; i++) sector[i] = (byte)(CssParts.Substitute(sector[i]) ^ keystream[i - 0x80]);

		sector[0x14] &= 0xCF;   // mark as no longer scrambled
	}

	/// <summary>
	/// Try to recover the title key from one scrambled sector (libdvdcss "AttackPattern").
	/// MPEG data often ends in a repeating pattern (e.g. stuffing). If the clear bytes just
	/// before 0x80 repeat with some cycle, guess that the first scrambled bytes continue the
	/// pattern; that gives 10 bytes of known plaintext, enough to solve for the key.
	/// </summary>
	public static CssKey? AttackPattern(ReadOnlySpan<byte> sector) {
		if (CssParts.GuessPlaintextStart(sector) is not int plainStart) return null;
		return CssParts.RecoverKey(sector.Slice(0x80, 10), sector.Slice(plainStart, 10), sector.Slice(0x54, 5));
	}
}

/// <summary>
/// The parts that Css and CssAuthentication are built from, public so the clean-room spec tests can check each part on its own
/// (docs/clean-css/plan.md and spec.md). Temporary: after the clean-room swap they become internal and their tests move to LunaDR.Core.Tests.
/// The descrambling parts are in this file, the authentication parts in CssAuthentication.cs.
/// </summary>
public static partial class CssParts {
	/// <summary>The substitution applied to each scrambled byte before the keystream byte is XORed in (spec 2, P).</summary>
	public static byte Substitute(byte b) => Tab1[b];

	/// <summary>
	/// The descrambling keystream for one sector (spec 2, steps 2 and 3): <paramref name="keystream"/>[n] is the byte for sector position 0x80 + n.
	/// <paramref name="seed"/> is the sector's 5 seed bytes (offsets 0x54..0x58).
	/// </summary>
	public static void Keystream(CssKey key, ReadOnlySpan<byte> seed, Span<byte> keystream) {
		uint t1 = (uint)(key[0] ^ seed[0]) | 0x100;
		uint t2 = (uint)(key[1] ^ seed[1]);
		uint t3 = (uint)(key[2] | (key[3] << 8) | (key[4] << 16))
				^ (uint)(seed[2] | (seed[3] << 8) | (seed[4] << 16));
		uint t4 = t3 & 7;
		t3 = t3 * 2 + 8 - t4;
		uint t5 = 0;

		for (int i = 0; i < keystream.Length; i++) {
			// Step LFSR1 (17 bit) one byte.
			t4 = (uint)(Tab2[(int)t2] ^ Tab3[(int)t1]);
			t2 = t1 >> 1;
			t1 = ((t1 & 1) << 8) ^ t4;
			t4 = Tab5[(int)t4];
			// Step LFSR2 (25 bit) one byte.
			uint t6 = (((((((t3 >> 3) ^ t3) >> 1) ^ t3) >> 8) ^ t3) >> 5) & 0xFF;
			t3 = (t3 << 8) | t6;
			t6 = Tab4[(int)t6];
			// Combine the two outputs with carry.
			t5 += t6 + t4;
			keystream[i] = (byte)t5;
			t5 >>= 8;
		}
	}

	/// <summary>
	/// The pattern rule of spec 3: the offset of the 10 bytes guessed to be the plaintext of 0x80..0x89, or null if the clear part has no usable pattern.
	/// </summary>
	public static int? GuessPlaintextStart(ReadOnlySpan<byte> sector) {
		int bestLength = 0, bestPeriod = 0;
		for (int period = 2; period < 0x30; period++) {
			for (int j = period + 1; j < 0x80 && sector[0x7F - (j % period)] == sector[0x7F - j]; j++) {
				if (j > bestLength) { bestLength = j; bestPeriod = period; }
			}
		}

		if (bestLength <= 3 || bestLength / bestPeriod < 2) return null;
		return 0x80 - (bestLength / bestPeriod) * bestPeriod;
	}

	/// <summary>
	/// Given 10 scrambled bytes and their guessed plaintext, search the 2^16 possible LFSR1
	/// states, deduce LFSR2, and check the guess against the remaining bytes.
	/// Returns the title key, or null if no state fits. (libdvdcss RecoverTitleKey)
	/// </summary>
	public static CssKey? RecoverKey(ReadOnlySpan<byte> crypted, ReadOnlySpan<byte> plain, ReadOnlySpan<byte> seed) {
		Span<byte> buffer = stackalloc byte[10];
		for (int i = 0; i < 10; i++) buffer[i] = (byte)(Tab1[crypted[i]] ^ plain[i]);

		CssKey? found = null;
		for (uint attempt = 0; attempt < 0x10000; attempt++) {
			uint t1 = (attempt >> 8) | 0x100;
			uint t2 = attempt & 0xFF;
			uint t3 = 0, t4, t5 = 0, t6;
			int i;

			// Run 4 bytes: with LFSR1 known, the output bytes reveal LFSR2's output bytes.
			for (i = 0; i < 4; i++) {
				t4 = (uint)(Tab2[(int)t2] ^ Tab3[(int)t1]);
				t2 = t1 >> 1;
				t1 = ((t1 & 1) << 8) ^ t4;
				t4 = Tab5[(int)t4];
				t6 = buffer[i];
				if (t5 != 0) t6 = (t6 + 0xFF) & 0xFF;
				if (t6 < t4) t6 += 0x100;
				t6 -= t4;
				t5 += t6 + t4;
				t6 = Tab4[(int)t6];
				t3 = (t3 << 8) | t6;
				t5 >>= 8;
			}

			uint candidate = t3;

			// Run 6 more bytes to validate.
			for (; i < 10; i++) {
				t4 = (uint)(Tab2[(int)t2] ^ Tab3[(int)t1]);
				t2 = t1 >> 1;
				t1 = ((t1 & 1) << 8) ^ t4;
				t4 = Tab5[(int)t4];
				t6 = (((((((t3 >> 3) ^ t3) >> 1) ^ t3) >> 8) ^ t3) >> 5) & 0xFF;
				t3 = (t3 << 8) | t6;
				t6 = Tab4[(int)t6];
				t5 += t6 + t4;
				if ((t5 & 0xFF) != buffer[i]) break;
				t5 >>= 8;
			}

			if (i != 10) continue;

			// Step LFSR2 back 4 bytes to its initial state.
			t3 = candidate;
			for (i = 0; i < 4; i++) {
				uint expected = t3 & 0xFF;
				t3 >>= 8;
				for (uint j = 0; j < 256; j++) {
					t3 = (t3 & 0x1FFFF) | (j << 17);
					t6 = (((((((t3 >> 3) ^ t3) >> 1) ^ t3) >> 8) ^ t3) >> 5) & 0xFF;
					if (t6 == expected) break;
				}
			}

			// Undo the "t3 * 2 + 8 - (t3 & 7)" transform applied when the key is loaded.
			t4 = (t3 >> 1) - 4;
			for (t5 = 0; t5 < 8; t5++) {
				uint k = t4 + t5;
				if (k * 2 + 8 - (k & 7) == t3) {
					found = new CssKey(
						(byte)((attempt >> 8) ^ seed[0]),
						(byte)((attempt & 0xFF) ^ seed[1]),
						(byte)((k & 0xFF) ^ seed[2]),
						(byte)(((k >> 8) & 0xFF) ^ seed[3]),
						(byte)(((k >> 16) & 0xFF) ^ seed[4]));
				}
			}
		}
		return found;
	}
}
