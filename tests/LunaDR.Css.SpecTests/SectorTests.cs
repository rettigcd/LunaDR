namespace LunaDR.CssSpecTests;

/// <summary>Css.IsScrambled and the parts of Css.Unscramble's behavior that need no known-answer vectors.</summary>
public class SectorTests {
	private static readonly CssKey AnyKey = new(1, 2, 3, 4, 5);

	[Theory]
	[Trait(Stage.Name, Stage.Given)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void IsScrambled_WhenScramblingBitsSet(int scrambling) {
		// Given: a video pack whose PES_scrambling_control bits are not zero.
		var sector = Sectors.Pack(scrambling: scrambling);

		// When: we ask whether it is scrambled.
		bool scrambled = Css.IsScrambled(sector);

		// Then: it is.
		Assert.True(scrambled);
	}

	[Fact]
	[Trait(Stage.Name, Stage.Given)]
	public void IsScrambled_NotWhenScramblingBitsClear() {
		// Given: a video pack whose PES_scrambling_control bits are zero.
		var sector = Sectors.Pack(scrambling: 0);

		// When: we ask whether it is scrambled.
		bool scrambled = Css.IsScrambled(sector);

		// Then: it is not.
		Assert.False(scrambled);
	}

	[Theory]
	[Trait(Stage.Name, Stage.Given)]
	[InlineData(0xBB)]   // system header
	[InlineData(0xBE)]   // padding
	[InlineData(0xBF)]   // private stream 2 (navigation)
	public void IsScrambled_NeverForPacketsCssLeavesClear(int streamId) {
		// Given: a pack of a kind CSS never scrambles (system header, padding or navigation), even with its scrambling bits set.
		var sector = Sectors.Pack((byte)streamId, scrambling: 1);

		// When: we ask whether it is scrambled.
		bool scrambled = Css.IsScrambled(sector);

		// Then: it is not.
		Assert.False(scrambled);
	}

	[Theory]
	[Trait(Stage.Name, Stage.Given)]
	[InlineData(0xC0)]   // MPEG audio
	[InlineData(0xBD)]   // private stream 1 (AC3, DTS, LPCM, subpictures)
	public void IsScrambled_ForOtherStreams(int streamId) {
		// Given: an audio or private stream 1 pack with its scrambling bits set.
		var sector = Sectors.Pack((byte)streamId, scrambling: 1);

		// When: we ask whether it is scrambled.
		bool scrambled = Css.IsScrambled(sector);

		// Then: it is.
		Assert.True(scrambled);
	}

	[Fact]
	[Trait(Stage.Name, Stage.Given)]
	public void IsScrambled_NotWithoutPackHeader() {
		// Given: a sector with its scrambling bits set but no pack header (it does not start with 00 00 01 BA).
		var sector = Sectors.Pack(scrambling: 1);
		sector[3] = 0xBB;

		// When: we ask whether it is scrambled.
		bool scrambled = Css.IsScrambled(sector);

		// Then: it is not.
		Assert.False(scrambled);
	}

	[Fact]
	[Trait(Stage.Name, Stage.Unscramble)]
	public void Unscramble_LeavesClearSectorUntouched() {
		// Given: a pack whose scrambling bits are zero.
		var sector = Sectors.Pack(scrambling: 0);
		var before = (byte[])sector.Clone();

		// When: it is descrambled with any key.
		Css.Unscramble(AnyKey, sector);

		// Then: no byte has changed.
		Assert.Equal(before, sector);
	}

	[Fact]
	[Trait(Stage.Name, Stage.Unscramble)]
	public void Unscramble_ClearsScramblingBits_AndKeepsTheFirst128Bytes() {
		// Given: a scrambled pack.
		var sector = Sectors.Pack(scrambling: 1);
		var before = (byte[])sector.Clone();

		// When: it is descrambled.
		Css.Unscramble(AnyKey, sector);

		// Then: its scrambling bits are zero.
		Assert.Equal(0, sector[0x14] & 0x30);
		// And: apart from those bits, the first 128 bytes are unchanged (CSS never scrambles them).
		before[0x14] &= 0xCF;
		Assert.Equal(before.AsSpan(0, 0x80).ToArray(), sector.AsSpan(0, 0x80).ToArray());
		// And: the rest of the sector has changed.
		Assert.NotEqual(before.AsSpan(0x80).ToArray(), sector.AsSpan(0x80).ToArray());
	}

	[Fact]
	[Trait(Stage.Name, Stage.Unscramble)]
	public void Unscramble_DependsOnKeyAndSeedBytes() {
		// Given: a scrambled pack, a key, a second key differing from it in one byte,
		// and a copy of the pack whose byte 0x54 (one of the seed bytes 0x54..0x58) differs.
		static byte[] Descrambled(CssKey key, byte seed54) {
			var s = Sectors.Pack();
			s[0x54] = seed54;
			Css.Unscramble(key, s);
			return s.AsSpan(0x80).ToArray();
		}

		// When: the pack is descrambled with the key twice, with the second key, and the copy with the key.
		var first = Descrambled(AnyKey, 0x10);
		var again = Descrambled(AnyKey, 0x10);
		var otherKey = Descrambled(new CssKey(1, 2, 3, 4, 6), 0x10);
		var otherSeed = Descrambled(AnyKey, 0x11);

		// Then: the same key and seed bytes give the same result.
		Assert.Equal(first, again);
		// And: a different key gives a different result.
		Assert.NotEqual(first, otherKey);
		// And: different seed bytes give a different result.
		Assert.NotEqual(first, otherSeed);
	}
}
