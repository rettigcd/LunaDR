namespace LunaDR.CssSpecTests;

/// <summary>Css.IsScrambled and the parts of Css.Unscramble's behavior that need no known-answer vectors.</summary>
public class SectorTests {
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void IsScrambled_WhenScramblingBitsSet(int scrambling) => Assert.True(Css.IsScrambled(Sectors.Pack(scrambling: scrambling)));

	[Fact]
	public void IsScrambled_NotWhenScramblingBitsClear() => Assert.False(Css.IsScrambled(Sectors.Pack(scrambling: 0)));

	[Theory]
	[InlineData(0xBB)]   // system header
	[InlineData(0xBE)]   // padding
	[InlineData(0xBF)]   // private stream 2 (navigation)
	public void IsScrambled_NeverForPacketsCssLeavesClear(int streamId) => Assert.False(Css.IsScrambled(Sectors.Pack((byte)streamId)));

	[Theory]
	[InlineData(0xC0)]   // MPEG audio
	[InlineData(0xBD)]   // private stream 1 (AC3, DTS, LPCM, subpictures)
	public void IsScrambled_ForOtherStreams(int streamId) => Assert.True(Css.IsScrambled(Sectors.Pack((byte)streamId)));

	[Fact]
	public void IsScrambled_NotWithoutPackHeader() {
		var s = Sectors.Pack();
		s[3] = 0xBB;
		Assert.False(Css.IsScrambled(s));
	}

	[Fact]
	public void Unscramble_LeavesClearSectorUntouched() {
		var s = Sectors.Pack(scrambling: 0);
		var before = (byte[])s.Clone();
		Css.Unscramble(new CssKey(1, 2, 3, 4, 5), s);
		Assert.Equal(before, s);
	}

	[Fact]
	public void Unscramble_ClearsScramblingBits_AndKeepsTheFirst128Bytes() {
		var s = Sectors.Pack(scrambling: 1);
		var before = (byte[])s.Clone();
		Css.Unscramble(new CssKey(1, 2, 3, 4, 5), s);
		Assert.Equal(0, s[0x14] & 0x30);
		before[0x14] &= 0xCF;
		Assert.Equal(before.AsSpan(0, 0x80).ToArray(), s.AsSpan(0, 0x80).ToArray());
		Assert.NotEqual(before.AsSpan(0x80).ToArray(), s.AsSpan(0x80).ToArray());
	}

	[Fact]
	public void Unscramble_DependsOnKeyAndSeedBytes() {
		// The keystream is seeded from the key combined with the sector's bytes 0x54..0x58.
		byte[] Run(CssKey key, byte seed54) {
			var s = Sectors.Pack();
			s[0x54] = seed54;
			Css.Unscramble(key, s);
			return s.AsSpan(0x80).ToArray();
		}
		var a = Run(new CssKey(1, 2, 3, 4, 5), 0x10);
		Assert.Equal(a, Run(new CssKey(1, 2, 3, 4, 5), 0x10));
		Assert.NotEqual(a, Run(new CssKey(1, 2, 3, 4, 6), 0x10));
		Assert.NotEqual(a, Run(new CssKey(1, 2, 3, 4, 5), 0x11));
	}
}
