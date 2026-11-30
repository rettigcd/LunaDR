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
