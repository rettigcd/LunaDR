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

	[Theory]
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

	[Fact]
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
}
