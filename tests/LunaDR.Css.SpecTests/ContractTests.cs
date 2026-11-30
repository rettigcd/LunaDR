using System.Runtime.CompilerServices;

namespace LunaDR.CssSpecTests;

/// <summary>Checks on the spec itself and on the contract types that are handed over finished.</summary>
public class ContractTests {
	[Fact]
	public void SpecTests_CannotSeeInternals() {
		// The spec must test behavior through the public contract only; access to internals would let a test reach implementation details.
		var granted = typeof(CssKey).Assembly.GetCustomAttributes(typeof(InternalsVisibleToAttribute), false)
			.Cast<InternalsVisibleToAttribute>().Select(a => a.AssemblyName);
		Assert.DoesNotContain(typeof(ContractTests).Assembly.GetName().Name, granted);
	}

	[Fact]
	public void CssKey_IndexerReturnsBytesInOrder() {
		var key = new CssKey(1, 2, 3, 4, 5);
		Assert.Equal([1, 2, 3, 4, 5], Enumerable.Range(0, 5).Select(i => key[i]));
		Assert.Throws<IndexOutOfRangeException>(() => key[5]);
	}

	[Fact]
	public void CssKey_ZeroAndToString() {
		Assert.True(CssKey.Zero.IsZero);
		Assert.False(new CssKey(0, 0, 0, 0, 1).IsZero);
		Assert.Equal("0A:1B:2C:3D:4E", new CssKey(0x0A, 0x1B, 0x2C, 0x3D, 0x4E).ToString());
	}

	[Fact]
	public void SectorSize_Is2048() => Assert.Equal(2048, Css.SectorSize);
}
