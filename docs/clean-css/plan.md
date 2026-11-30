# Clean-room CSS plan

Process rules for this file are in [CLAUDE.md](../../CLAUDE.md); they are the same as for [the initial plan](../initial/current-plan.md).
This file describes the present state only; the history is in [log.md](log.md).

Goal: replace the three GPL files ported from libdvdcss (`src/LunaDR.Core/Css/Css.cs`, `CssAuthentication.cs`, `CssTables.cs`)
with code written by a clean side that has never seen libdvdcss or those files, so LunaDR no longer has to be distributed under the GPL.

## Status
- Work is on the `clean-css` branch.
- **The clean repo is set up**, waiting for the owner's review: `c:\Users\Christopher.Rettig\src\rettigcd\css-lib` (local only, no remote),
	made with `git init`; one commit `0487f03`, untagged. It holds the contract files (copied), new stubs for `Css`, `CssAuthentication` and `CssParts`
	(signatures and new doc comments only), `docs/spec.md`, the spec tests and vectors (copied unchanged), `.editorconfig`, a `.gitignore`
	without LunaDR's lines, `README.md`, an empty `docs/log.md`, and `CLAUDE.md` with the clean side's rules
	(the wall: nothing outside the folder, no CSS implementation of any kind, only the three cited pages and not the rest of Touretzky's Gallery,
	which also hosts implementations; commit often and never rewrite; formatting). The cited sources are links only, not copies.
	Builds; the 15 stage-0 tests and the 2 vector-file checks pass, the other 279 fail on the stubs.
- **The contract is in its own non-GPL files**, ready to hand over: `CssKey.cs`, `ICssDrive.cs`, and `Css.Sector.cs`
	(`Css.SectorSize`, `Css.IsScrambled`; `Css` is a partial class so callers did not change). All written new, with new doc comments.
- The three GPL files are in use and hold only the CSS logic.
- **Spec tests:** `tests/LunaDR.Css.SpecTests` (in `LunaDR.slnx`, namespace `LunaDR.CssSpecTests`) uses only the public contract and is not given internals
	(a test checks that). 296 tests, written Given / When / Then, each tagged with its build stage, no disc needed: `CssKey`, `IsScrambled`,
	what `Unscramble` visibly does (clear sectors untouched, first 128 bytes kept, scrambling bits cleared, output depends on key and seed bytes),
	`Unlock`'s drive-error handling with a fake drive (refusal ends the session; no free AGID: end AGIDs 0..3 and retry),
	`Unlock`'s full handshake against a scripted drive (`HandshakeTests`: 3 variants, a key 1 matching no variant, a refused key 2),
	the parts (`PartTests`, spot values only), and the known-answer vectors below.
- **The CSS code is split into parts:** `CssParts` (public, in `Css.cs` and `CssAuthentication.cs`): `Substitute`, `Keystream`, `GuessPlaintextStart`,
	`RecoverKey`, `VariantByte`, `AuthKeystream`, `AuthF`/`AuthG`/`AuthH`, `AuthRound`, `CryptKeyFromShuffled`. The four functions are built from them;
	behavior unchanged (all tests passed before and after). Every part was checked against its `spec.md` formula on every input
	(exhaustively for the byte functions and variant bytes, 200 random inputs for keystreams and rounds; scratchpad, never committed).
- **Known-answer vectors (in the repo):** `tests/LunaDR.Css.SpecTests/Vectors/`, written by probe `cssvectors` from the current code (same bytes every run).
	`cryptkey.txt`: 192 vectors, all 3 key types × 32 variants × 2 challenges. `unscramble.txt`: 12 made-up packs (no disc data), various streams, keys and seeds.
	`attackpattern.txt`: 10 made-up scrambled sectors, 6 where the attack recovers the key they were made with (periods 1 to 40),
	4 where it must give none (no pattern, too few repeats, a pattern the plaintext does not continue). One test case per vector,
	plus one summary test per `CryptKey` key type (a wrong challenge order shows up as exactly one named failure; checked by breaking key type 2's order).
	Key type 2 (the bus key) is checked only by these vectors: no real drive checks it, and LunaDR does not use the bus key.
- **Prose spec:** [spec.md](spec.md), from public sources (Hannum, Stevenson, Touretzky's Gallery, Crypto-IT), cited.
	Covers sectors, descrambling (Hannum's construction), the pattern attack (exact pattern rule; the key search method left open, [S] suggested),
	`CryptKey` (challenge shuffle, variant byte, keystream, six rounds with three byte functions given by role) and `Unlock` (steps, wire byte order, errors).
	Checked complete: a throwaway implementation written from the spec alone (scratchpad, never committed) matches all 192 `CryptKey` and 12 `Unscramble`
	vectors, the pattern rule on all 10 `AttackPattern` vectors, and the real `Unlock`'s bus key and drive traffic for 4 variants.
	It contains no data that is not a formula or a cited constant. The three challenge orders are not given:
	the clean side finds them by searching all 10! orderings against the vectors (exactly one fits per key type, checked; about 2 s each).
- **No CSS table needs to cross the wall as copied data** (search done; details and sources in the log, 2026-11-30):
	- Tab1 = Charles Hannum's published 8-gate "PAL" equations ("A Mathematical Description of the CSS Cipher", in Touretzky's Gallery); checked, all 256 entries.
	- Tab2..Tab5: one-line formulas (already marked in `CssTables.cs`).
	- CryptTab0..3 are only ever used in three XOR combinations, and each combination is a small formula (checked, all entries):
		`T0^T2` is `x ^ rotr(x, 1)`; `T1^~T2` and `T2^T3` are the same 4-gate nibble function (the second with its input bits rewired).
		The 32 extra entries of CryptTab3 are never used.
	- The authentication secret unmasks to `E2 A3 45 10 F4`, published (byte-reversed) by crypto-it.net.
		The 32 variant constants spread the 5-bit variant over bits 0, 2, 4, 5, 7.
	- The only published copy of the CryptTab tables found outside libdvdcss is Derek Fawcus's css-auth (GPL v2, the code libdvdcss's is based on).
	- `CssTables.cs` still labels CryptTab0..3 ORIGINAL; that is true of the stored values, but not of what the code uses.

## Design decisions
- **Two sides, one wall.**
	The dirty side (has seen libdvdcss: the owner, and any agent session that has read the three files) writes the spec.
	The clean side writes the implementation from the spec only.
	Only the items listed under "What crosses the wall" go to the clean side.
- **The spec is executable.**
	Tests decide when the implementation is done; the prose spec is short and only says what each piece does, not how libdvdcss codes it.
- **The contract stays the same**, so nothing outside `src/LunaDR.Core/Css/` changes:
	`CssKey`; `Css.SectorSize`, `Css.IsScrambled`, `Css.Unscramble`, `Css.AttackPattern`;
	`ICssDrive`; `CssAuthentication.Unlock`, `CssAuthentication.CryptKey`.
	`CssKey`, `ICssDrive`, `SectorSize` and `IsScrambled` are given to the clean side as finished code (MPEG and drive-command facts, no CSS logic);
	it writes `Unscramble`, `AttackPattern`, `Unlock` and `CryptKey`, and the `CssParts` parts they are built from.
	Callers: `TitleKeyFinder`, `TitleSectorReader`, `WindowsCssDrive`, and the probe (`CssProbe`, `Program`).
- **The functions are built from public parts, temporarily (owner's decision).**
	`CssParts` (in the GPL files for now) holds each step of the spec as a public method with its own tests, so the clean side can build and check one
	part at a time. Public only for the clean-room work: afterwards they become internal and their tests move to `LunaDR.Core.Tests` ("Bring it back").
	The challenge shuffle is deliberately not a part: a test of it would reveal the orders the clean side has to find.
- **Tests are staged.** Every spec test has a "Stage" trait (`0.Given` to `5.Unlock`); `spec.md` "Build order" lists the stages and their tests.
- **Spec tests are written Given / When / Then.**
	Each test has three commented sections, each an English sentence followed by its code:
	`// Given:` the precondition, `// When:` the action, `// Then:` the end state. Read alone, the comments state the behavior.
	Each further precondition or check gets its own `// And:` line, placed right above the code it describes (e.g. one per assertion).
- **All vectors use made-up sectors; no disc data.**
	The current code is known-correct CSS (it has descrambled many real discs), so vectors generated from it are trusted;
	the real-disc check is the end-to-end rip in "Bring it back". This keeps movie data out of the repo and the hand-over.
- **Tables cross the wall as formulas, never as values.**
	Tab1 as Hannum's equations (cited); the rest as the formulas in Status, including the CryptTab formulas worked out here (owner's decision).
	Each formula is presented by its role (e.g. "the authentication cipher's substitution function"), not by how it was found:
	no mention of the masked GPL tables; that history stays in the log, on the dirty side. No table values anywhere in the hand-over, tests included.
- **What crosses the wall:** the contract (signatures plus rewritten doc comments), the prose spec, the spec tests and their vectors,
	the public sources the spec cites, and the table formulas.
	Not: libdvdcss, css-auth, the three files, LunaDR's git history, or web searches for libdvdcss.

## Next steps
1. **Review the set-up repo (owner).** `c:\Users\Christopher.Rettig\src\rettigcd\css-lib`, one commit (`0487f03`), untagged.
	Check that nothing in it is copied or paraphrased from libdvdcss or css-auth, and that its rules (`CLAUDE.md`) are right.
	- Passes: tag the first commit `handover`; the clean side can start.
	- Fails: delete the repo, fix the package here, and set it up again from scratch (nothing to undo on the clean side, since it has not started).
	From the `handover` tag on, the clean repo keeps every commit, including the clean side's working notes (no squash, rebase or force-push),
	and after "Bring it back" it is archived read-only (LunaDR's log records its URL and final commit). LunaDR's own history stays as it is.
2. **Implement (clean side).** Until all spec tests pass, stage by stage (`spec.md`, "Build order").
3. **Recorded drive exchange (dirty side; needs a CSS disc in a drive; can happen any time before "Bring it back").**
	Add a probe command that records one `Unlock` handshake with a real drive (every `ICssDrive` call and its bytes) to a file.
	A spec test replays it, like the scripted handshakes of `HandshakeTests`: `Unlock` must send exactly the recorded bytes and return the recorded bus key.
	Record several drives if possible.
	Then check the recordings against `spec.md` section 5 (written before any recording existed), in particular the wire byte order:
	if a real drive shows a detail the public sources left out, update the spec.
	The recordings, their replay test and any spec correction go to the clean repo as a second, tagged drop (`handover-2`), recorded in this log.
4. **Bring it back (dirty side).**
	Replace the three files with the clean ones, run the spec tests and the full suite in LunaDR, rip a CSS disc end to end and compare with MakeMKV's output.
	Remove the LICENSE NOTE blocks, and record in the log who the clean side was, what it received, and the clean repo's final commit.
	Then make `CssParts` internal and move the part tests (`PartTests`) to `LunaDR.Core.Tests`, which can see internals;
	the public interface is then exactly what it was before the clean-room work.
5. **License change (owner).** Update `LICENSE`, `README.md` and the initial plan's license line.
	Commits before the swap stay GPL.

## Open questions
- **Who is the clean side?**
	A fresh agent session is the easy choice but weaker evidence: libdvdcss is almost certainly in model training data.
	A human who has never read libdvdcss is stronger.
- **What license after the swap?** (only matters once all GPL-derived code is gone; anti-circumvention law is a separate issue from the license.)
