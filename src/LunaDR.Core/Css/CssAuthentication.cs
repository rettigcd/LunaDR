// Clean-room CSS (docs/clean-css/plan.md): written by the clean side from docs/clean-css/spec.md alone, not derived from libdvdcss.
// Its history is in the css-lib repo (final commit 6542e82); "spec N" below means section N of that spec.

namespace LunaDR.Core.Css;

public static class CssAuthentication {
	/// <summary>
	/// Runs the CSS handshake with a drive, then reads the disc key, which makes the drive allow reading scrambled sectors (spec 5).
	/// Returns the 5-byte bus key. Throws <see cref="IOException"/> if the drive refuses.
	/// </summary>
	public static byte[] Unlock(ICssDrive drive) {
		int agid = StartSession(drive);
		try {
			// Step 2: the host's challenge, sent in wire order (reversed).
			byte[] hostChallenge = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
			drive.SendChallenge(agid, Reversed(hostChallenge));
			byte[] key1 = Reversed(Checked(drive.ReadKey1(agid), 5, "key 1"));

			// Step 3: the variant is the first one whose key 1 for our challenge is the drive's.
			Span<byte> candidate = stackalloc byte[5];
			int variant = -1;
			for (int v = 0; v < 32 && variant < 0; v++) {
				CryptKey(0, v, hostChallenge, candidate);
				if (candidate.SequenceEqual(key1)) variant = v;
			}
			if (variant < 0) throw new IOException("The drive's key 1 matches no CSS variant.");

			// Step 4: answer the drive's challenge with key 2.
			byte[] driveChallenge = Reversed(Checked(drive.ReadChallenge(agid), 10, "challenge"));
			var key2 = new byte[5];
			CryptKey(1, variant, driveChallenge, key2);
			drive.SendKey2(agid, Reversed(key2));

			// Step 5: the bus key, from key 1 followed by key 2.
			var busKey = new byte[5];
			CryptKey(2, variant, [.. key1, .. key2], busKey);

			// Step 6: reading the disc key block is what unlocks the drive; its content is not used.
			drive.ReadDiscKey(agid);

			// Step 7: the session is left open.
			return busKey;
		} catch {
			try {
				drive.EndSession(agid);
			} catch (IOException) {
			}
			throw;
		}
	}

	/// <summary>
	/// The authentication cipher (spec 4): turns a 10-byte <paramref name="challenge"/> into a 5-byte key, written to <paramref name="key"/>.
	/// <paramref name="keyType"/>: 0 = key 1, 1 = key 2, 2 = bus key. <paramref name="variant"/>: 0..31.
	/// </summary>
	public static void CryptKey(int keyType, int variant, ReadOnlySpan<byte> challenge, Span<byte> key) {
		ReadOnlySpan<byte> order = keyType switch {
			0 => Key1Order,
			1 => Key2Order,
			2 => BusKeyOrder,
			_ => throw new ArgumentOutOfRangeException(nameof(keyType)),
		};
		Span<byte> shuffled = stackalloc byte[10];
		for (int i = 0; i < 10; i++) shuffled[i] = challenge[order[i]];
		CssParts.CryptKeyFromShuffled(keyType, variant, shuffled, key);
	}

	// Spec 4.1: the challenge orders, s[i] = challenge[order[i]].
	// Each was found by trying all 10! orderings against that key type's 64 CryptKey vectors; exactly one fits each (see css-lib's docs/log.md).
	private static ReadOnlySpan<byte> Key1Order => [1, 3, 0, 7, 5, 2, 9, 6, 4, 8];
	private static ReadOnlySpan<byte> Key2Order => [6, 1, 9, 3, 8, 5, 7, 4, 0, 2];
	private static ReadOnlySpan<byte> BusKeyOrder => [4, 0, 3, 5, 7, 2, 8, 6, 1, 9];

	/// <summary>
	/// Spec 5, step 1: starts a session.
	/// If no AGID is free, ends sessions 0..3 in turn, retrying after each, and rethrows the first failure if none frees one.
	/// </summary>
	private static int StartSession(ICssDrive drive) {
		try {
			return drive.StartSession();
		} catch (IOException) {
			for (int agid = 0; agid < 4; agid++) {
				try {
					drive.EndSession(agid);
				} catch (IOException) {
				}
				try {
					return drive.StartSession();
				} catch (IOException) {
				}
			}
			throw;   // the original IOException from the first StartSession
		}
	}

	/// <summary>The drive's reply, if it has the expected length; otherwise an <see cref="IOException"/>.</summary>
	private static byte[] Checked(byte[] reply, int length, string what) =>
		reply.Length == length ? reply : throw new IOException($"The drive sent a {what} of {reply.Length} bytes, not {length}.");

	/// <summary>A copy of <paramref name="bytes"/> in reverse order (host order to wire order and back, spec 5).</summary>
	private static byte[] Reversed(ReadOnlySpan<byte> bytes) {
		var copy = bytes.ToArray();
		Array.Reverse(copy);
		return copy;
	}
}
