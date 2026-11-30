namespace LunaDR.CssSpecTests;

/// <summary>
/// Known-answer tests: the CSS functions must give exactly the outputs recorded in Vectors/cryptkey.txt and Vectors/unscramble.txt.
/// Each vector runs as its own test case, so a failure names the vector.
/// </summary>
public class KnownAnswerTests {
	public static TheoryData<int, int, string, string> CryptKeyVectors() {
		var data = new TheoryData<int, int, string, string>();
		foreach (var v in Vectors.Read("cryptkey.txt")) data.Add(int.Parse(v[0]), int.Parse(v[1]), v[2], v[3]);
		return data;
	}

	public static TheoryData<string, string, string> UnscrambleVectors() {
		var data = new TheoryData<string, string, string>();
		foreach (var v in Vectors.Read("unscramble.txt")) data.Add(v[0], v[1], v[2]);
		return data;
	}

	public static TheoryData<string, string, string> AttackPatternVectors() {
		var data = new TheoryData<string, string, string>();
		foreach (var v in Vectors.Read("attackpattern.txt")) data.Add(string.Join(' ', v[2..]), v[0], v[1]);
		return data;
	}

	[Theory]
	[Trait(Stage.Name, Stage.CryptKey)]
	[MemberData(nameof(CryptKeyVectors))]
	public void CryptKey_GivesTheRecordedKey(int keyType, int variant, string challengeHex, string expectedKeyHex) {
		// Given: a key type, a variant and a 10-byte challenge from the vector file.
		var challenge = Convert.FromHexString(challengeHex);
		var key = new byte[5];

		// When: CryptKey turns the challenge into a key.
		CssAuthentication.CryptKey(keyType, variant, challenge, key);

		// Then: the key is the one recorded for that key type, variant and challenge.
		Assert.Equal(expectedKeyHex, Convert.ToHexString(key));
	}

	[Theory]
	[Trait(Stage.Name, Stage.CryptKey)]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void CryptKey_KeyTypeMatchesAllItsVectors(int keyType) {
		// Given: every vector for one key type (32 variants, 2 challenges each).
		// A key type's challenge byte order is found from these vectors (spec 4.1), and exactly one order fits them all,
		// so this test failing alone, for one key type, most likely means that key type's order is wrong.
		var vectors = Vectors.Read("cryptkey.txt").Where(v => int.Parse(v[0]) == keyType).ToList();

		// When: CryptKey is run on each of them.
		var wrong = vectors.Where(v => {
			var key = new byte[5];
			CssAuthentication.CryptKey(keyType, int.Parse(v[1]), Convert.FromHexString(v[2]), key);
			return Convert.ToHexString(key) != v[3];
		}).Select(v => $"variant {v[1]}, challenge {v[2]}").ToList();

		// Then: there are 64 of them.
		Assert.Equal(64, vectors.Count);
		// And: every one gives its recorded key.
		Assert.True(wrong.Count == 0, $"Key type {keyType}: {wrong.Count} of {vectors.Count} vectors give a different key, e.g. {wrong.FirstOrDefault()}.");
	}

	[Fact]
	[Trait(Stage.Name, Stage.CryptKey)]
	public void CryptKey_VectorsCoverEveryKeyTypeAndVariant() {
		// Given: the CryptKey vector file.
		var vectors = Vectors.Read("cryptkey.txt").ToList();

		// When: we list which key type and variant each vector is for.
		var covered = vectors.Select(v => (KeyType: int.Parse(v[0]), Variant: int.Parse(v[1]))).Distinct().ToList();

		// Then: all three key types are covered with all 32 variants each.
		Assert.Equal(3 * 32, covered.Count);
		// And: every pair is within those ranges.
		Assert.All(covered, c => Assert.True(c.KeyType is >= 0 and <= 2 && c.Variant is >= 0 and <= 31));
	}

	[Theory]
	[Trait(Stage.Name, Stage.Unscramble)]
	[MemberData(nameof(UnscrambleVectors))]
	public void Unscramble_GivesTheRecordedSector(string keyHex, string beforeHex, string expectedHex) {
		// Given: a key and a scrambled made-up sector from the vector file.
		var k = Convert.FromHexString(keyHex);
		var key = new CssKey(k[0], k[1], k[2], k[3], k[4]);
		var sector = Convert.FromHexString(beforeHex);

		// When: the sector is descrambled with the key.
		Css.Unscramble(key, sector);

		// Then: every byte of the sector is the one recorded.
		Assert.Equal(expectedHex, Convert.ToHexString(sector));
	}

	[Theory]
	[Trait(Stage.Name, Stage.AttackPattern)]
	[MemberData(nameof(AttackPatternVectors))]
	public void AttackPattern_GivesTheRecordedResult(string note, string sectorHex, string expected) {
		// Given: a made-up scrambled sector from the vector file, described by its note.
		var sector = Convert.FromHexString(sectorHex);

		// When: AttackPattern tries to recover the title key from it alone.
		var found = Css.AttackPattern(sector);

		// Then: the result is the recorded one: the key the sector was made with, or none when the sector gives the attack nothing to go on.
		string result = found is { } k ? Convert.ToHexString([k.K0, k.K1, k.K2, k.K3, k.K4]) : "none";
		Assert.True(expected == result, $"{note}: expected {expected}, got {result}");
	}

	[Fact]
	[Trait(Stage.Name, Stage.AttackPattern)]
	public void AttackPattern_VectorsHaveBothOutcomes() {
		// Given: the AttackPattern vector file.
		var expected = Vectors.Read("attackpattern.txt").Select(v => v[1]).ToList();

		// When: we count the vectors that expect a key and those that expect none.
		int withKey = expected.Count(e => e != "none"), withNone = expected.Count(e => e == "none");

		// Then: some vectors expect a key.
		Assert.True(withKey > 0);
		// And: some expect none.
		Assert.True(withNone > 0);
	}
}
