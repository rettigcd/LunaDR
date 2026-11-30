// Clean-room CSS (docs/clean-css/plan.md): part of the contract handed to the clean side; written new, not derived from libdvdcss.

namespace LunaDR.Core.Css;

/// <summary>
/// The DVD drive commands that CSS authentication needs (the MMC REPORT KEY and SEND KEY commands), one method per command.
/// Implemented per operating system; every method throws <see cref="IOException"/> if the drive rejects the command.
/// All exchanges after <see cref="StartSession"/> carry the AGID it returned.
/// </summary>
public interface ICssDrive : IDisposable {
	/// <summary>Asks the drive for an authentication grant ID (AGID), which identifies a new authentication session.</summary>
	int StartSession();

	/// <summary>Tells the drive to drop the session with this AGID.</summary>
	void EndSession(int agid);

	/// <summary>Sends the host's 10-byte challenge to the drive.</summary>
	void SendChallenge(int agid, ReadOnlySpan<byte> challenge);

	/// <summary>Reads the drive's 5-byte answer ("key 1") to the host's challenge.</summary>
	byte[] ReadKey1(int agid);

	/// <summary>Reads the drive's own 10-byte challenge to the host.</summary>
	byte[] ReadChallenge(int agid);

	/// <summary>Sends the host's 5-byte answer ("key 2") to the drive's challenge.</summary>
	void SendKey2(int agid, ReadOnlySpan<byte> key);

	/// <summary>
	/// Reads the disc's 2048-byte disc key block, as the drive sends it (encrypted with the session's bus key).
	/// After a successful handshake, this read is what makes the drive allow reading scrambled sectors.
	/// </summary>
	byte[] ReadDiscKey(int agid);
}
