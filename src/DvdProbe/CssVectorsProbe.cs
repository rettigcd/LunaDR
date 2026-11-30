using System.Text;
using LunaDR.Core.Css;

namespace DvdProbe;

/// <summary>
/// Writes the known-answer vectors for the clean-room CSS spec tests (docs/clean-css/plan.md), by running the current CSS code on fixed inputs.
/// The inputs come from a fixed pseudo-random sequence, so the files are the same every time they are written.
/// </summary>
internal static class CssVectorsProbe {
	public const int ChallengesPerVariant = 2;

	public static void Write(string folder) {
		Directory.CreateDirectory(folder);
		var rng = new Lcg(0x4C554E41);   // "LUNA"
		File.WriteAllText(Path.Combine(folder, "cryptkey.txt"), CryptKeyVectors(rng));
		File.WriteAllText(Path.Combine(folder, "unscramble.txt"), UnscrambleVectors(rng));
		File.WriteAllText(Path.Combine(folder, "attackpattern.txt"), AttackPatternVectors(rng));
	}

	/// <summary>One made-up AttackPattern case: what the clear bytes 0x60..0x7F hold, and what the plaintext from 0x80 on holds.</summary>
	private sealed record AttackCase(string Note, int Period, int PatternStart, bool Continues, bool ExpectKey);

	private static string AttackPatternVectors(Lcg rng) {
		var sb = new StringBuilder();
		sb.AppendLine("# Known-answer vectors for Css.AttackPattern(sector), on made-up scrambled sectors (no disc data).");
		sb.AppendLine("# One vector per line: <scrambled sector, 2048 bytes hex> <expected result: key, 5 bytes hex, or \"none\"> <note, rest of line>.");
		sb.AppendLine("# Each sector was made by choosing a plaintext and a key, then finding the scrambled bytes that descramble to that plaintext.");
		sb.AppendLine("# In the cases with a key, the clear bytes just before 0x80 repeat with some period and the plaintext from 0x80 on continues the pattern,");
		sb.AppendLine("# and the expected key is the key the sector was made with. Written by: DvdProbe cssvectors.");
		AttackCase[] cases = [
			new("stuffing: 0xFF repeated", 1, 0x40, true, true),
			new("period 2", 2, 0x50, true, true),
			new("period 3", 3, 0x50, true, true),
			new("period 7", 7, 0x48, true, true),
			new("period 16", 16, 0x40, true, true),
			new("period 40", 40, 0x20, true, true),
			new("period 40 with exactly two repeats before 0x80 (one byte short)", 40, 0x30, true, false),
			new("no repeating pattern before 0x80", 0, 0x80, false, false),
			new("period 16 but only one full repeat before 0x80", 16, 0x68, true, false),
			new("period 5 in the clear part, but the plaintext from 0x80 on does not continue it", 5, 0x50, false, false),
		];
		foreach (var c in cases) {
			var k = rng.Bytes(5);
			var key = new CssKey(k[0], k[1], k[2], k[3], k[4]);
			var plain = AttackPlaintext(rng, c);
			var scrambled = ScrambleFor(key, plain);

			var check = (byte[])scrambled.Clone();
			Css.Unscramble(key, check);
			if (!check.AsSpan().SequenceEqual(plain))
				throw new InvalidOperationException($"Made-up sector for \"{c.Note}\" does not descramble to its plaintext.");

			var found = Css.AttackPattern(scrambled);
			if (c.ExpectKey ? found != key : found is not null)
				throw new InvalidOperationException($"\"{c.Note}\": AttackPattern gave {found?.ToString() ?? "none"}, expected {(c.ExpectKey ? key.ToString() : "none")}.");
			string expected = found is { } f ? Convert.ToHexString([f.K0, f.K1, f.K2, f.K3, f.K4]) : "none";
			sb.AppendLine($"{Convert.ToHexString(scrambled)} {expected} {c.Note}");
		}
		return sb.ToString();
	}

	/// <summary>
	/// A plaintext pack with scrambling bits 0 (as descrambling leaves them): pack and PES headers, random bytes,
	/// and from <see cref="AttackCase.PatternStart"/> a pattern of the given period that, if <see cref="AttackCase.Continues"/>, runs on through 0x80..0x8F.
	/// </summary>
	private static byte[] AttackPlaintext(Lcg rng, AttackCase c) {
		var p = rng.Bytes(Css.SectorSize);
		p[0] = 0; p[1] = 0; p[2] = 1; p[3] = 0xBA;
		p[0x0E] = 0; p[0x0F] = 0; p[0x10] = 1; p[0x11] = 0xE0;
		p[0x14] = 0x80;
		if (c.Period > 0) {
			var unit = c.Period == 1 ? [(byte)0xFF] : rng.Bytes(c.Period);
			int end = c.Continues ? 0x90 : 0x80;
			for (int i = c.PatternStart; i < end; i++) p[i] = unit[(i - c.PatternStart) % unit.Length];
			if (!c.Continues) p[0x80] = (byte)~p[0x80 - c.Period];   // make sure the first scrambled byte breaks the pattern
		}
		return p;
	}

	/// <summary>
	/// The scrambled sector that descrambles, with this key, to <paramref name="plain"/>, found with Css.Unscramble alone:
	/// a byte's keystream depends only on the key, the seed bytes 0x54..0x58 and its position, so descrambling 256 copies of the sector,
	/// copy c holding the value c in every scrambled byte, shows for each position which scrambled value gives the wanted plaintext byte.
	/// </summary>
	private static byte[] ScrambleFor(CssKey key, byte[] plain) {
		var scrambled = (byte[])plain.Clone();
		scrambled[0x14] |= 0x10;   // PES_scrambling_control = 1
		var outputs = new byte[256][];
		for (int c = 0; c < 256; c++) {
			var copy = (byte[])scrambled.Clone();
			copy.AsSpan(0x80).Fill((byte)c);
			Css.Unscramble(key, copy);
			outputs[c] = copy;
		}
		for (int i = 0x80; i < Css.SectorSize; i++) {
			int c = Array.FindIndex(outputs, o => o[i] == plain[i]);
			if (c < 0) throw new InvalidOperationException($"No scrambled value gives plaintext byte {i:X3}.");
			scrambled[i] = (byte)c;
		}
		return scrambled;
	}

	private static string CryptKeyVectors(Lcg rng) {
		var sb = new StringBuilder();
		sb.AppendLine("# Known-answer vectors for CssAuthentication.CryptKey(keyType, variant, challenge, key).");
		sb.AppendLine("# One vector per line: <keyType 0..2> <variant 0..31> <challenge, 10 bytes hex> <key, 5 bytes hex>.");
		sb.AppendLine("# Bytes are listed in index order (challenge[0] first). Written by: DvdProbe cssvectors.");
		var key = new byte[5];
		for (int keyType = 0; keyType < 3; keyType++) {
			for (int variant = 0; variant < 32; variant++) {
				for (int n = 0; n < ChallengesPerVariant; n++) {
					var challenge = rng.Bytes(10);
					CssAuthentication.CryptKey(keyType, variant, challenge, key);
					sb.AppendLine($"{keyType} {variant} {Convert.ToHexString(challenge)} {Convert.ToHexString(key)}");
				}
			}
		}
		return sb.ToString();
	}

	private static string UnscrambleVectors(Lcg rng) {
		var sb = new StringBuilder();
		sb.AppendLine("# Known-answer vectors for Css.Unscramble(key, sector), on made-up sectors (no disc data).");
		sb.AppendLine("# One vector per line: <key, 5 bytes hex> <sector before, 2048 bytes hex> <sector after, 2048 bytes hex>.");
		sb.AppendLine("# Each sector is an MPEG-2 pack header plus one PES packet header with its scrambling bits set; the rest is random bytes.");
		sb.AppendLine("# Key bytes are K0..K4 in order. Written by: DvdProbe cssvectors.");
		byte[][] keys = [[0, 0, 0, 0, 0], [0xFF, 0xFF, 0xFF, 0xFF, 0xFF]];
		byte[] streamIds = [0xE0, 0xC0, 0xBD];
		for (int i = 0; i < 12; i++) {
			var k = i < keys.Length ? keys[i] : rng.Bytes(5);
			var key = new CssKey(k[0], k[1], k[2], k[3], k[4]);
			var sector = rng.Bytes(Css.SectorSize);
			sector[0] = 0; sector[1] = 0; sector[2] = 1; sector[3] = 0xBA;
			sector[0x0E] = 0; sector[0x0F] = 0; sector[0x10] = 1; sector[0x11] = streamIds[i % streamIds.Length];
			sector[0x14] = (byte)(0x80 | (1 + i % 3) << 4);
			var before = Convert.ToHexString(sector);
			Css.Unscramble(key, sector);
			sb.AppendLine($"{Convert.ToHexString(k)} {before} {Convert.ToHexString(sector)}");
		}
		return sb.ToString();
	}

	/// <summary>A fixed linear congruential generator (Knuth's MMIX constants), so the vectors never depend on the runtime's Random.</summary>
	private sealed class Lcg(ulong state) {
		public byte[] Bytes(int count) {
			var b = new byte[count];
			for (int i = 0; i < count; i++) {
				state = state * 6364136223846793005UL + 1442695040888963407UL;
				b[i] = (byte)(state >> 56);
			}
			return b;
		}
	}
}
