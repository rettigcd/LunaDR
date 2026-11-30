// Clean-room CSS (docs/clean-css/plan.md): part of the contract handed to the clean side; written new, not derived from libdvdcss.

namespace LunaDR.Core.Css;

/// <summary>
/// A 40-bit CSS key, such as a title key or a disc key, held as five bytes in the order they are stored on the disc.
/// </summary>
public readonly record struct CssKey(byte K0, byte K1, byte K2, byte K3, byte K4) {
	/// <summary>The all-zero key.</summary>
	public static readonly CssKey Zero = default;

	/// <summary>True if all five bytes are zero.</summary>
	public bool IsZero => (K0 | K1 | K2 | K3 | K4) == 0;

	/// <summary>Byte <paramref name="i"/> of the key (0..4).</summary>
	public byte this[int i] => i switch { 0 => K0, 1 => K1, 2 => K2, 3 => K3, 4 => K4, _ => throw new IndexOutOfRangeException() };

	/// <summary>The five bytes as hex pairs separated by colons, e.g. <c>0A:1B:2C:3D:4E</c>.</summary>
	public override string ToString() => $"{K0:X2}:{K1:X2}:{K2:X2}:{K3:X2}:{K4:X2}";
}
