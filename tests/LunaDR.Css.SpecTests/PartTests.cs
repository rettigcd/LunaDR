namespace LunaDR.CssSpecTests;

/// <summary>
/// Tests of the parts (CssParts) that Unscramble, AttackPattern and CryptKey are built from, so each part can be built and checked on its own.
/// Byte functions are checked at a handful of inputs only (spot values), never over all 256.
/// </summary>
public class PartTests {
	private static byte[] Hex(string s) => Convert.FromHexString(s);

	// ---- Stage 2: descrambling ----

	[Theory]
	[Trait(Stage.Name, Stage.Unscramble)]
	[InlineData(0x00, 0x33)]
	[InlineData(0x01, 0x73)]
	[InlineData(0x02, 0x3B)]
	[InlineData(0x04, 0x63)]
	[InlineData(0x08, 0x3E)]
	[InlineData(0x10, 0xD3)]
	[InlineData(0x20, 0x57)]
	[InlineData(0x40, 0x3D)]
	[InlineData(0x80, 0x53)]
	[InlineData(0x5A, 0xD4)]
	[InlineData(0xA5, 0x27)]
	[InlineData(0xFF, 0xFF)]
	public void Substitute_SpotValues(int input, int expected) {
		// Given: a scrambled byte value.
		var b = (byte)input;

		// When: it goes through the descrambling substitution (spec 2, P).
		byte result = CssParts.Substitute(b);

		// Then: the result is the one P's equations give.
		Assert.Equal((byte)expected, result);
	}

	[Fact]
	[Trait(Stage.Name, Stage.Unscramble)]
	public void Substitute_IsAPermutation() {
		// Given: all 256 byte values.
		var all = Enumerable.Range(0, 256).Select(i => (byte)i);

		// When: each goes through the substitution.
		var results = all.Select(CssParts.Substitute).ToList();

		// Then: no two give the same result, so every scrambled byte value has exactly one plaintext.
		Assert.Equal(256, results.Distinct().Count());
	}

	[Theory]
	[Trait(Stage.Name, Stage.Unscramble)]
	[InlineData("0000000000", "0000000000", "FFB8D359DE1A436CBC904996803B31B7")]
	[InlineData("F971034223", "EADE969CE3", "9820148078FF79680B4943C29DBE5187")]
	public void Keystream_FirstBytes(string keyHex, string seedHex, string expectedHex) {
		// Given: a key and a sector's 5 seed bytes (offsets 0x54..0x58).
		var k = Hex(keyHex);
		var key = new CssKey(k[0], k[1], k[2], k[3], k[4]);
		var seed = Hex(seedHex);

		// When: the first 16 keystream bytes are made (for sector positions 0x80..0x8F).
		var keystream = new byte[16];
		CssParts.Keystream(key, seed, keystream);

		// Then: they are the recorded ones.
		Assert.Equal(expectedHex, Convert.ToHexString(keystream));
	}

	[Fact]
	[Trait(Stage.Name, Stage.Unscramble)]
	public void Keystream_LongerRunStartsTheSame() {
		// Given: a key and seed bytes.
		var key = new CssKey(1, 2, 3, 4, 5);
		byte[] seed = [6, 7, 8, 9, 10];

		// When: 16 bytes and then a full sector's 1920 bytes are made.
		var shortRun = new byte[16];
		var fullRun = new byte[Css.SectorSize - 0x80];
		CssParts.Keystream(key, seed, shortRun);
		CssParts.Keystream(key, seed, fullRun);

		// Then: the full run starts with the same 16 bytes (the keystream depends only on key, seed and position).
		Assert.Equal(shortRun, fullRun[..16]);
	}

	// ---- Stage 3: title-key recovery ----

	/// <summary>A sector whose clear part is 0x00 up to <paramref name="patternStart"/>, then <paramref name="pattern"/> repeated up to 0x7F.</summary>
	private static byte[] ClearPart(int patternStart, string pattern) {
		var s = new byte[Css.SectorSize];
		var unit = Hex(pattern);
		for (int i = patternStart; i < 0x80; i++) s[i] = unit[(i - patternStart) % unit.Length];
		return s;
	}

	[Fact]
	[Trait(Stage.Name, Stage.AttackPattern)]
	public void GuessPlaintextStart_NoPattern_GivesNull() {
		// Given: a sector whose clear bytes 0x00..0x7F are all different (byte i holds i).
		var sector = new byte[Css.SectorSize];
		for (int i = 0; i < 0x80; i++) sector[i] = (byte)i;

		// When: the pattern rule looks for a repeating pattern before 0x80.
		var start = CssParts.GuessPlaintextStart(sector);

		// Then: there is none.
		Assert.Null(start);
	}

	[Fact]
	[Trait(Stage.Name, Stage.AttackPattern)]
	public void GuessPlaintextStart_Period2_UsesTheSmallestPeriod() {
		// Given: a sector whose bytes 0x60..0x7F repeat AB CD (period 2, but equally period 4, 6, ...), with zeros before.
		var sector = ClearPart(0x60, "ABCD");

		// When: the pattern rule runs.
		var start = CssParts.GuessPlaintextStart(sector);

		// Then: it takes period 2, the smallest of the tied periods: run length 31, so 15 whole periods back from 0x80, offset 0x62
		// (period 4 would have given 0x64).
		Assert.Equal(0x62, start);
	}

	[Fact]
	[Trait(Stage.Name, Stage.AttackPattern)]
	public void GuessPlaintextStart_TwoPeriodsPlusOneByte_IsEnough() {
		// Given: a sector whose last 7 clear bytes (0x79..0x7F) are AA BB CC AA BB CC AA: period 3, two periods plus one byte, with zeros before.
		var sector = ClearPart(0x79, "AABBCC");

		// When: the pattern rule runs.
		var start = CssParts.GuessPlaintextStart(sector);

		// Then: it accepts it: run length 6, two whole periods back from 0x80, offset 0x7A.
		Assert.Equal(0x7A, start);
	}

	[Fact]
	[Trait(Stage.Name, Stage.AttackPattern)]
	public void GuessPlaintextStart_ExactlyTwoPeriods_GivesNull() {
		// Given: a sector whose last 6 clear bytes (0x7A..0x7F) are AA BB CC AA BB CC: exactly two periods of 3, with zeros before.
		var sector = ClearPart(0x7A, "AABBCC");

		// When: the pattern rule runs.
		var start = CssParts.GuessPlaintextStart(sector);

		// Then: it gives up: the run length is 5, and 5 / 3 is less than 2.
		Assert.Null(start);
	}

	/// <summary>10 scrambled bytes that descramble, with this key and seed, to <paramref name="plain"/> at positions 0x80..0x89 (built from the stage 2 parts).</summary>
	private static byte[] Scramble10(CssKey key, byte[] seed, byte[] plain) {
		var keystream = new byte[10];
		CssParts.Keystream(key, seed, keystream);
		var scrambled = new byte[10];
		for (int i = 0; i < 10; i++)
			scrambled[i] = (byte)Enumerable.Range(0, 256).First(c => (CssParts.Substitute((byte)c) ^ keystream[i]) == plain[i]);
		return scrambled;
	}

	[Fact]
	[Trait(Stage.Name, Stage.AttackPattern)]
	public void RecoverKey_FromTenKnownBytes() {
		// Given: a key, seed bytes, 10 plaintext bytes, and the 10 scrambled bytes they become with that key and seed.
		var key = new CssKey(0x12, 0x34, 0x56, 0x78, 0x9A);
		byte[] seed = [0xA1, 0xB2, 0xC3, 0xD4, 0xE5];
		var plain = Hex("FFFFFFFFFFFFFFFFFFFF");
		var scrambled = Scramble10(key, seed, plain);

		// When: the key is recovered from the scrambled bytes, the plaintext and the seed alone.
		var found = CssParts.RecoverKey(scrambled, plain, seed);

		// Then: it is the key.
		Assert.Equal(key, found);
	}

	[Fact]
	[Trait(Stage.Name, Stage.AttackPattern)]
	public void RecoverKey_WrongPlaintext_GivesNull() {
		// Given: 10 scrambled bytes made from one plaintext, and a different plaintext guess.
		var key = new CssKey(0x12, 0x34, 0x56, 0x78, 0x9A);
		byte[] seed = [0xA1, 0xB2, 0xC3, 0xD4, 0xE5];
		var scrambled = Scramble10(key, seed, Hex("FFFFFFFFFFFFFFFFFFFF"));
		var wrongGuess = Hex("00112233445566778899");

		// When: the key is recovered using the wrong guess.
		var found = CssParts.RecoverKey(scrambled, wrongGuess, seed);

		// Then: no key fits.
		Assert.Null(found);
	}

	// ---- Stage 4: the authentication cipher ----

	[Theory]
	[Trait(Stage.Name, Stage.CryptKey)]
	[InlineData(0, 0, 0x00)]
	[InlineData(0, 1, 0x01)]
	[InlineData(0, 31, 0xB5)]
	[InlineData(1, 0, 0x24)]
	[InlineData(1, 1, 0x20)]
	[InlineData(1, 31, 0x91)]
	[InlineData(2, 0, 0x84)]
	[InlineData(2, 1, 0xA4)]
	[InlineData(2, 31, 0x31)]
	public void VariantByte_SpotValues(int keyType, int variant, int expected) {
		// Given: a key type and a variant.
		// When: the variant byte is made (spec 4.2).
		byte result = CssParts.VariantByte(keyType, variant);

		// Then: it is the recorded one.
		Assert.Equal((byte)expected, result);
	}

	[Theory]
	[Trait(Stage.Name, Stage.CryptKey)]
	[InlineData("0000000000", "2C844098EFF5DD50C43FCBB03C3503B9700B40BF544832C7CEC8E32C5166")]
	[InlineData("00AEEEC060", "3005C6DED683CFC15832D23BDD0E89BB6F938C9A828AE6416C7B182BFC14")]
	public void AuthKeystream_ThirtyBytes(string seedHex, string expectedHex) {
		// Given: 5 seed bytes (the second half of a shuffled challenge).
		var seed = Hex(seedHex);

		// When: the 30-byte authentication keystream is made (spec 4.3), numbered so that byte 29 is made first.
		var keystream = new byte[30];
		CssParts.AuthKeystream(seed, keystream);

		// Then: it is the recorded one, listed from byte 0 to byte 29.
		Assert.Equal(expectedHex, Convert.ToHexString(keystream));
	}

	[Theory]
	[Trait(Stage.Name, Stage.CryptKey)]
	[InlineData(0x00, 0xC4, 0xC4, 0x00)]
	[InlineData(0x01, 0xCD, 0x24, 0x81)]
	[InlineData(0x02, 0xCE, 0x14, 0x03)]
	[InlineData(0x04, 0xC8, 0xCE, 0x06)]
	[InlineData(0x08, 0xCC, 0xCD, 0x0C)]
	[InlineData(0x10, 0x14, 0x44, 0x18)]
	[InlineData(0x20, 0x24, 0x04, 0x30)]
	[InlineData(0x40, 0x04, 0xCC, 0x60)]
	[InlineData(0x80, 0x44, 0xC8, 0xC0)]
	[InlineData(0x5A, 0xD6, 0x95, 0x77)]
	[InlineData(0xA5, 0xA9, 0xEA, 0x77)]
	[InlineData(0xFF, 0x77, 0x77, 0x00)]
	public void ByteFunctions_SpotValues(int input, int expectedF, int expectedG, int expectedH) {
		// Given: a byte value.
		var x = (byte)input;

		// When: it goes through each of the three byte functions F, G and H (spec 4.4).
		byte f = CssParts.AuthF(x), g = CssParts.AuthG(x), h = CssParts.AuthH(x);

		// Then: F gives the recorded value.
		Assert.Equal((byte)expectedF, f);
		// And: G gives the recorded value.
		Assert.Equal((byte)expectedG, g);
		// And: H gives the recorded value.
		Assert.Equal((byte)expectedH, h);
	}

	[Theory]
	[Trait(Stage.Name, Stage.CryptKey)]
	[InlineData("A237F3A8F2", "AD311F048E", 0xFC, false, true, "4AADE7B181")]
	[InlineData("2E2A5A88A0", "61D437B56C", 0x97, true, true, "53E4B147B2")]
	[InlineData("40E4FCCFAD", "DD29746067", 0xDA, false, false, "D14955CE43")]
	public void AuthRound_OneRound(string inputHex, string keystreamHex, int variantByte, bool doubled, bool fold, string expectedHex) {
		// Given: a round's 5 input bytes, its 5 keystream bytes, a variant byte, and whether the round is doubled and folds.
		var input = Hex(inputHex);
		var keystream = Hex(keystreamHex);

		// When: the round runs (spec 4.4).
		var output = new byte[5];
		CssParts.AuthRound(input, keystream, (byte)variantByte, doubled, fold, output);

		// Then: its 5 output bytes are the recorded ones.
		Assert.Equal(expectedHex, Convert.ToHexString(output));
	}

	[Theory]
	[Trait(Stage.Name, Stage.CryptKey)]
	[InlineData(0, 5, "3F12CD727AF319C751FE", "14B33E7982")]
	[InlineData(1, 12, "B426BBB43C13439FD9B6", "97ECEA9AD6")]
	[InlineData(2, 27, "0AF40BF60FAC22FF54F6", "2C44965847")]
	public void CryptKeyFromShuffled_PutsThePartsTogether(int keyType, int variant, string shuffledHex, string expectedHex) {
		// Given: a key type, a variant and an already shuffled 10-byte challenge (the challenge shuffle itself is not tested here: see spec 4.1).
		var shuffled = Hex(shuffledHex);

		// When: the rest of CryptKey runs: keystream, variant byte and six rounds (spec 4.2 to 4.4).
		var key = new byte[5];
		CssParts.CryptKeyFromShuffled(keyType, variant, shuffled, key);

		// Then: the key is the recorded one.
		Assert.Equal(expectedHex, Convert.ToHexString(key));
	}
}
