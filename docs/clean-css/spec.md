# CSS: behavior specification

This document, the contract source files and the spec tests (`tests/LunaDR.Css.SpecTests`, with their vector files) are everything needed to write
the four CSS functions LunaDR uses: `Css.Unscramble`, `Css.AttackPattern`, `CssAuthentication.CryptKey` and `CssAuthentication.Unlock`.
The contract types (`CssKey`, `ICssDrive`, `Css.SectorSize`, `Css.IsScrambled`) are supplied finished.
Those four functions are built from smaller parts, the public methods of `CssParts`, each named below where it is described and each with its own tests,
so every part can be built and checked on its own before the functions are put together. (The parts are public only for this; they become internal later.)
An implementation is complete when every spec test passes. Build it in the order of the last section, "Build order".

> Note (after the clean-room work): `CssParts` is now internal, and its tests (`PartTests`) moved to `tests/LunaDR.Core.Tests/CssPartTests.cs`
> without their stage traits. Otherwise this spec is as it was handed over (plus the section 3 clarification).

## Sources
- [H] Charles M. Hannum, "A Mathematical Description of the CSS Cipher", https://www.cs.cmu.edu/~dst/DeCSS/Gallery/hannum-pal.html
- [S] Frank A. Stevenson, "Cryptanalysis of Contents Scrambling System" (1999), https://www.cs.cmu.edu/~dst/DeCSS/FrankStevenson/analysis.html
- [T] David S. Touretzky, "Gallery of CSS Descramblers", https://www.cs.cmu.edu/~dst/DeCSS/Gallery/ (background; the pattern attack is from DeCSSplus there)
- [C] Crypto-IT, "CSS (Content Scramble System)", http://www.crypto-it.net/eng/symmetric/css.html (the authentication key)

## Conventions
- Bytes are 8 bits; bit 0 is the least significant. Hex values are written `0x..` or as hex byte strings (`E2 A3 45 10 F4`).
- `⊕` is XOR, `∧` AND, `∨` OR, `¬` NOT (of one bit). `rotr(x, 1)` rotates a byte right by one bit (bit 0 moves to bit 7).
- `r(x)` reverses the order of a byte's 8 bits (bit 0 ↔ bit 7, bit 1 ↔ bit 6, and so on).
- A sector is 2048 bytes; offsets are from its start. A key is 5 bytes `K0..K4` (`CssKey`).

## 1. Sectors (supplied finished: `Css.IsScrambled`)
A DVD sector is one MPEG-2 pack. When its PES_scrambling_control bits (byte `0x14`, mask `0x30`) are not zero, bytes `0x80..0x7FF` are scrambled;
bytes `0x00..0x7F` are always clear. `Css.IsScrambled` says whether a sector is scrambled (see its doc comment).

## 2. Descrambling: `Css.Unscramble(key, sector)`
Descrambles the sector in place. This is the cipher in [H], restated here.

1. If byte `0x14` has its scrambling bits (mask `0x30`) clear, do nothing at all.
2. Seed: for n = 0..4, `k'n = r(Kn ⊕ sector[0x54 + n])` (the key mixed with the five seed bytes at `0x54..0x58`, each result bit-reversed).
3. Two shift registers, then one output byte per scrambled position:
	- `L`, 17 bits, starts as `k'1 | 1<<8 | k'0<<9`.
	- `M`, 25 bits, starts as `k'4 | k'3<<8 | (k'2 ∧ 0x1F)<<16 | 1<<21 | (k'2 ∧ 0xE0)<<17`.
	- `x`, an integer, starts at 0.
	- For each position n = `0x80, 0x81, ..., 0x7FF` in turn:
		- `L' = L ⊕ (L >> 14)`; `L = ((L >> 8) ⊕ (L' << 9) ⊕ (L' << 12) ⊕ (L' << 15))` kept to its low 17 bits.
		- `M' = M ⊕ (M >> 3) ⊕ (M >> 4) ⊕ (M >> 12)`; `M = ((M >> 8) ⊕ (M' << 17))` kept to its low 25 bits.
		- `x = (0xFF ∧ ¬(L >> 9)) + (M >> 17) + (x >> 8)`, where `¬` inverts all bits; the low byte of `x` is the keystream byte for position n.
4. Each scrambled byte `b` at position n becomes `P(b) ⊕ (x ∧ 0xFF)`, where `P` is the substitution below.
5. Clear the scrambling bits: byte `0x14` becomes `byte ∧ 0xCF`. Nothing else in `0x00..0x7F` changes.

**Substitution `P`** ([H], "the PAL"). Input bits a..h are bits 0..7 of `b`; output bits A..H are bits 0..7 of `P(b)`:

	A = ¬(a ∧ b) ⊕ d        E = ¬(a ∧ b) ⊕ c
	B = ¬(e ∧ f) ⊕ g        F = ¬(e ∨ f) ⊕ h
	C = ¬(A ∧ B) ⊕ f        G = ¬(E ∧ F) ⊕ a
	D = ¬(A ∧ B) ⊕ b        H = ¬(E ∨ F) ⊕ e

`P` is a permutation of the 256 byte values.
Note for writing scrambled test data: the keystream byte at a position depends only on the key, the seed bytes and the position, not on the sector's other content.

**Parts.**
- `CssParts.Substitute(b)` is `P(b)`.
- `CssParts.Keystream(key, seed, keystream)` fills `keystream[n]` with the keystream byte for sector position `0x80 + n` (steps 2 and 3),
	for as many bytes as the span holds; `seed` is the sector's 5 seed bytes.
- `Css.Unscramble` is these two parts plus steps 1, 4 and 5.

## 3. Title-key recovery: `Css.AttackPattern(sector)`
Tries to find the title key from one scrambled sector alone, by guessing 10 bytes of its plaintext. Returns the key, or null.
It does not check the scrambling bits; it assumes the sector is scrambled.

MPEG data often ends with a repeating pattern (stuffing, padding). If the clear bytes just before `0x80` repeat, the attack guesses that the pattern
carries on into the first scrambled bytes (the pattern attack of DeCSSplus [T]).

**Finding the pattern.** Look only at bytes `0x00..0x7F`, counting backwards from `0x7F`.
For a period p, its run length R(p) is the largest j (with p < j < 128) such that for every i with p < i ≤ j,
`sector[0x7F − i] = sector[0x7F − (i mod p)]` (every byte matches the byte that is a whole number of periods later, within the last p bytes).
If no such j exists, R(p) = 0. (The byte at `0x7F − p` itself is not compared.)
- Try every period p = 2..47 and take the largest R(p); on a tie, the smallest p. Call them R and p.
- If R ≤ 3, or R / p < 2 (integer division), return null.
- The guessed plaintext of bytes `0x80..0x89` is the 10 bytes starting at offset `0x80 − (R / p)·p` (integer division).
	Take them literally from the sector, even when that offset is past `0x76` and the 10 bytes run into the scrambled part from `0x80` on
	(the offset can be as late as `0x7C`). Such a guess is almost always wrong, so the key search then usually finds no key; that is the intended behavior.

**Finding the key.** Return the key that, with this sector's seed bytes, descrambles bytes `0x80..0x89` (as in section 2, steps 2 to 4) to the guessed plaintext.
If no key does, return null. (Ten known bytes are 80 bits against a 40-bit key, so in practice at most one key fits.)
Trying all 2^40 keys is too slow. [S] gives a fast way: with ten known bytes, undo `P` to get ten keystream bytes;
try all 2^16 values of the 16 free bits of `L`; each one gives `L`'s output bytes, and subtracting them (with carry) from the first keystream bytes
gives `M`'s output bytes, from which `M` follows; keep a candidate only if it reproduces the remaining keystream bytes, then turn the register
starting values back into a key by reversing step 2.

**Parts.**
- `CssParts.GuessPlaintextStart(sector)` is "finding the pattern": the offset of the guessed plaintext, or null.
- `CssParts.RecoverKey(scrambled, plain, seed)` is "finding the key", given the 10 scrambled bytes at `0x80..0x89`, their 10 guessed plaintext bytes
	and the sector's 5 seed bytes.
- `Css.AttackPattern` is the first part, then (unless it gave null) the second.

## 4. The authentication cipher: `CssAuthentication.CryptKey(keyType, variant, challenge, key)`
Turns a 10-byte challenge into a 5-byte key, written to `key[0..4]`.
`keyType` is 0 (key 1: the drive's answer to the host's challenge), 1 (key 2: the host's answer to the drive's challenge) or 2 (the bus key).
`variant` is 0..31.
It is built from the same kind of two-register keystream as section 2 [C], followed by six rounds of substitution.

**4.1 Shuffle the challenge.** `s[i] = challenge[order[i]]` for i = 0..9, where `order` is a fixed ordering of the ten positions 0..9,
one for each key type. The three orders are not given here: find each one from the `CryptKey` vectors.
With everything else in this section implemented, try all 10! = 3,628,800 orderings for a key type and keep the one that reproduces all 64 of
that key type's vectors. Exactly one ordering does, for each key type (checked); the search takes seconds.
Then build the three orders into `CryptKey`. The test `CryptKey_KeyTypeMatchesAllItsVectors` checks each key type's result.

**4.2 Variant byte.** First map the variant `v` for key types 1 and 2 (key type 0 uses `v` as it is):
- key type 1: move bits 0, 1, 2, 3, 4 of `v` to bits 1, 2, 0, 4, 3, then XOR with `0x0A`;
- key type 2: move bits 0, 1, 2, 3, 4 of `v` to bits 3, 2, 4, 1, 0, then XOR with `0x12`.

Then spread the mapped value `v'` into the variant byte `c`: bits 0, 1, 2, 3, 4 of `v'` go to bits 0, 2, 4, 5, 7 of `c`; the other bits of `c` are 0.

**4.3 Keystream.** Mix the second half of the shuffled challenge with the authentication key `E2 A3 45 10 F4` [C (written there in the opposite byte order)]:
`u[i] = s[5 + i] ⊕ authKey[i]` for i = 0..4. Two shift registers:
- `A`, 25 bits: `u0<<17 | u1<<9 | (u2 ∧ 0xF8)<<1 | 8 | (u2 ∧ 7)`.
- `B`, 17 bits: `u3<<9 | 1<<8 | u4`.

Make 30 bytes, one bit at a time, starting with bit 0 of the first byte; `carry` starts at 0 and carries on across bytes:
- `a` = bit 24 ⊕ bit 21 ⊕ bit 20 ⊕ bit 12 of `A`; shift `A` left one bit and put `a` in its bit 0.
- `b` = bit 16 ⊕ bit 2 of `B`; shift `B` left one bit and put `b` in its bit 0.
- `t = (1 − b) + carry + (1 − a)` (both outputs inverted, then added); the keystream bit is `t mod 2`, and `carry = t / 2`.

Number the bytes in reverse: the first byte made is `k[29]`, the last `k[0]`.

**4.4 Rounds.** Three byte functions:
- `F`: input bits x0..x7, output bits y0..y7:

		y0 = x0    y1 = x1    y2 = ¬(x0 ∧ x1) ⊕ x2    y3 = (x0 ∨ x1 ∨ x2) ⊕ x3
		y4 = x4    y5 = x5    y6 = ¬(x4 ∨ x5) ⊕ x6    y7 = y6 ⊕ x7

- `G(x) = F(z)`, where z's bits 0..7 are x's bits 3, 2, 7, 6, 1, 0, 5, 4.
- `H(x) = x ⊕ rotr(x, 1)`.

A round takes 5 bytes `in[0..4]`, an offset `o` into the keystream and a flag "double", and makes 5 bytes `out[0..4]`. For i = 0..4,
with `in[5] = 0`:
- `w = F(k[o + i] ⊕ in[i]) ⊕ c`
- `out[i] = G(w) ⊕ in[i + 1]`, or, in a double round, `out[i] = H(G(w) ⊕ in[i + 1])`.

After all five, unless it is the last round: `out[4] = out[4] ⊕ out[0]`.

Six rounds, each one's output the next one's input; the first input is the first half of the shuffled challenge, `s[0..4]`:

| Round | Offset `o` | Double | Folds `out[4] ⊕= out[0]` |
|---|---|---|---|
| 1 | 25 | no | yes |
| 2 | 20 | no | yes |
| 3 | 15 | yes | yes |
| 4 | 10 | yes | yes |
| 5 | 5 | no | yes |
| 6 | 0 | no | no |

The last round's output is the key.

**Parts.**
- `CssParts.VariantByte(keyType, variant)` is the variant byte `c` (4.2).
- `CssParts.AuthKeystream(seed, keystream)` is 4.3: `seed` is the second half of the shuffled challenge, `s[5..9]`; it fills `keystream[0..29]`.
- `CssParts.AuthF`, `AuthG` and `AuthH` are `F`, `G` and `H` (4.4).
- `CssParts.AuthRound(input, keystream, variantByte, doubled, fold, output)` is one round: `keystream` is that round's 5 bytes `k[o..o+4]`,
	`doubled` is "double", and `fold` says whether to finish with `out[4] ⊕= out[0]`.
- `CssParts.CryptKeyFromShuffled(keyType, variant, shuffled, key)` is all of 4.2 to 4.4, starting from the already shuffled challenge `s`.
- `CssAuthentication.CryptKey` is the shuffle of 4.1, then `CryptKeyFromShuffled`. The shuffle is not a separate part, since its orders are found by search.

## 5. Drive authentication: `CssAuthentication.Unlock(drive)`
Runs the CSS handshake with a drive, then reads the disc key, which makes the drive allow reading scrambled sectors. Returns the 5-byte bus key.
Throws `IOException` if the drive refuses.

**Wire byte order.** The drive takes and returns challenges and keys with their bytes in reverse order:
the host sends a challenge `c[0..9]` as `c[9], c[8], ..., c[0]`, and a key `k[0..4]` arrives from or goes to the drive as `k[4], ..., k[0]`.
Everything below is in host order; reverse at the `ICssDrive` calls.

1. **Session.** `drive.StartSession()` gives an AGID, used in every call below.
	If it throws `IOException` (no AGID free, e.g. sessions left over from an earlier run), then for AGID = 0, 1, 2, 3 in turn:
	end that session (`drive.EndSession`, ignoring an `IOException`), then try `StartSession` again; the first success is used.
	If all four retries fail, rethrow the original `IOException`.
2. **Host's challenge.** The host's challenge is `00 01 02 03 04 05 06 07 08 09` (any value works; LunaDR uses this one).
	Send it (`drive.SendChallenge`). Read the drive's answer, key 1 (`drive.ReadKey1`).
3. **Variant.** Find the first variant v = 0..31 for which `CryptKey(0, v, hostChallenge)` equals key 1. If none does, fail with an `IOException`.
4. **Drive's challenge.** Read it (`drive.ReadChallenge`). Key 2 = `CryptKey(1, v, driveChallenge)`; send it (`drive.SendKey2`).
5. **Bus key** = `CryptKey(2, v, key1 followed by key2)` (10 bytes).
6. **Disc key.** Read the disc key block (`drive.ReadDiscKey`); the read itself is what unlocks the drive. Its content is not used.
7. Return the bus key. The session is left open.

If any step after the session started throws, end the session (ignoring an `IOException` from that) and rethrow.

## Build order
Each test carries a "Stage" trait. Build the stages in order and run each one on its own, e.g. `dotnet test --filter Stage=2.Unscramble`;
within a stage, build the parts first and the function last, in the order listed.

| Stage (filter value) | Build | Tests, in order |
|---|---|---|
| `0.Given` | nothing: the contract types are supplied | `ContractTests`; `IsScrambled_*` |
| `1.UnlockErrors` | `Unlock`'s session and error handling (section 5, step 1 and the last paragraph); the cipher is not needed yet | `UnlockTests` |
| `2.Unscramble` | `Substitute`, `Keystream`, then `Unscramble` | `Substitute_*`, `Keystream_*`, `Unscramble_*` (behavior), `Unscramble_GivesTheRecordedSector` (12 vectors) |
| `3.AttackPattern` | `GuessPlaintextStart`, `RecoverKey`, then `AttackPattern` | `GuessPlaintextStart_*`, `RecoverKey_*`, `AttackPattern_GivesTheRecordedResult` (10 vectors) |
| `4.CryptKey` | `VariantByte`, `AuthKeystream`, `AuthF`/`AuthG`/`AuthH`, `AuthRound`, `CryptKeyFromShuffled`; then search for the three orders (4.1); then `CryptKey` | `VariantByte_*`, `AuthKeystream_*`, `ByteFunctions_*`, `AuthRound_*`, `CryptKeyFromShuffled_*`, `CryptKey_KeyTypeMatchesAllItsVectors`, `CryptKey_GivesTheRecordedKey` (192 vectors) |
| `5.Unlock` | the rest of `Unlock` (section 5, steps 2 to 7) | `HandshakeTests`: a full handshake for 3 variants against a scripted drive, then a key 1 that matches no variant, and a drive that refuses key 2; `RecordedHandshakeTests`: handshakes recorded with a real drive (`Recordings/`, added after the clean side finished) |

Notes:
- Stage 1 needs only enough of `Unlock` to handle the drive's refusals; its success path needs `CryptKey`, so it is finished in stage 5.
- In stage 3, the four `AttackPattern` vectors that expect "none" also pass with a function that always returns null.
	They only mean something once the six vectors that expect a key pass too.
- In stage 4, search for the orders only once every part test passes: the search then finds exactly one order per key type.
	If it finds none, a part is wrong, not the search.
