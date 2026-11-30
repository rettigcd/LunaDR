using System.Runtime.CompilerServices;

namespace LunaDR.CssSpecTests;

/// <summary>Checks on the spec itself and on the contract types that are handed over finished.</summary>
[Trait(Stage.Name, Stage.Given)]
public class ContractTests {
	[Fact]
	public void SpecTests_CannotSeeInternals() {
		// Given: the assembly that holds the CSS contract.
		var contract = typeof(CssKey).Assembly;

		// When: we list the assemblies it lets see its internal members.
		var granted = contract.GetCustomAttributes(typeof(InternalsVisibleToAttribute), false)
			.Cast<InternalsVisibleToAttribute>().Select(a => a.AssemblyName);

		// Then: the spec tests are not among them, so they can only test behavior through the public contract.
		Assert.DoesNotContain(typeof(ContractTests).Assembly.GetName().Name, granted);
	}

	[Fact]
	public void CssKey_IndexerReturnsBytesInOrder() {
		// Given: a key made of the bytes 1, 2, 3, 4, 5.
		var key = new CssKey(1, 2, 3, 4, 5);

		// When: we read it by index 0..4.
		var bytes = Enumerable.Range(0, 5).Select(i => key[i]);

		// Then: the bytes come back in the order given.
		Assert.Equal([1, 2, 3, 4, 5], bytes);
		// And: index 5 is out of range.
		Assert.Throws<IndexOutOfRangeException>(() => key[5]);
	}

	[Fact]
	public void CssKey_IsZero() {
		// Given: the zero key and a key with only its last byte set.
		var zero = CssKey.Zero;
		var notZero = new CssKey(0, 0, 0, 0, 1);

		// When: we ask each whether it is zero.
		bool zeroIsZero = zero.IsZero, otherIsZero = notZero.IsZero;

		// Then: the zero key says yes.
		Assert.True(zeroIsZero);
		// And: the other key says no.
		Assert.False(otherIsZero);
	}

	[Fact]
	public void CssKey_ToString() {
		// Given: a key with the bytes 0A, 1B, 2C, 3D, 4E.
		var key = new CssKey(0x0A, 0x1B, 0x2C, 0x3D, 0x4E);

		// When: it is turned into text.
		var text = key.ToString();

		// Then: it is the five bytes as uppercase hex pairs separated by colons.
		Assert.Equal("0A:1B:2C:3D:4E", text);
	}

	[Fact]
	public void SectorSize_Is2048() {
		// Given: the contract's sector size.
		// When: it is read.
		int size = Css.SectorSize;

		// Then: it is the DVD sector size, 2048 bytes.
		Assert.Equal(2048, size);
	}
}
