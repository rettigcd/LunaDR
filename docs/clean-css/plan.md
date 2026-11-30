# Clean-room CSS plan

Process rules for this file are in [CLAUDE.md](../../CLAUDE.md); they are the same as for [the initial plan](../initial/current-plan.md).
This file describes the present state only; the history is in [log.md](log.md).

Goal: replace the three GPL files ported from libdvdcss (`src/LunaDR.Core/Css/Css.cs`, `CssAuthentication.cs`, `CssTables.cs`)
with code written by a clean side that has never seen libdvdcss or those files, so LunaDR no longer has to be distributed under the GPL.

## Status
- Work is on the `clean-css` branch.
- **The clean code is in LunaDR.** `Css.cs`, `CssAuthentication.cs` and `CssParts.cs` in `src/LunaDR.Core/Css/` are the clean side's files from
	css-lib's final commit `6542e82`, changed only in their header comments; `CssTables.cs` is deleted. No file in the tree is derived from libdvdcss.
	The public interface is exactly what it was before the clean-room work: `CssParts` is internal.
- **Checked:** all tests pass (296 CSS tests: 245 spec tests in `tests/LunaDR.Css.SpecTests`, 51 part tests in `tests/LunaDR.Core.Tests/CssPartTests.cs`).
	A differential check gave identical output from the GPL code and the clean code on 1,000,000 `Unscramble` and 1,000,000 `CryptKey` inputs,
	8,000 `AttackPattern` sectors (2,344 with a key) and 2,000 scripted `Unlock` sessions; the clean code is as fast or faster (log, 14:37).
	Not yet checked on a real drive and disc (the owner has no drive now).
- **The clean repo** `c:\Users\Christopher.Rettig\src\rettigcd\css-lib` (local only): handed over at tag `handover` (`0487f03`), finished at `6542e82`.
	It holds the clean side's whole history, including its working notes (`docs/log.md`).
- **The clean side's additions beyond the spec** (input checks: whole sectors, drive reply lengths, variant range) cannot be hit by LunaDR's callers.
- Spec, spec tests, vectors (and the probe `cssvectors` that writes them) stay in the repo: [spec.md](spec.md), `tests/LunaDR.Css.SpecTests`.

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
	Callers: `TitleKeyFinder`, `TitleSectorReader`, `WindowsCssDrive`, and the probe (`CssProbe`, `Program`).
- **The functions are built from parts (owner's decision).**
	`CssParts` holds each step of the spec as a method with its own tests. It was public during the clean-room work so the clean side could build and check
	one part at a time; now it is internal and its tests are in `LunaDR.Core.Tests`.
- **Spec tests are staged and written Given / When / Then.** Every spec test has a "Stage" trait (`0.Given` to `5.Unlock`).
	Each test has three commented sections, `// Given:`, `// When:`, `// Then:`, each an English sentence followed by its code;
	each further precondition or check gets its own `// And:` line, right above the code it describes.
- **All vectors use made-up sectors; no disc data.** The GPL code was known-correct CSS, so vectors generated from it are trusted.
- **Tables cross the wall as formulas, never as values**, each presented by its role, not by how it was found.
- **What crosses the wall:** the contract (signatures plus rewritten doc comments), the prose spec, the spec tests and their vectors,
	the public sources the spec cites, and the table formulas.
	Not: libdvdcss, css-auth, the three files, LunaDR's git history, or web searches for libdvdcss.
- **History:** css-lib keeps every commit (never squashed or rewritten); LunaDR's history stays as it is (commits before the swap contain the GPL port).

## Next steps
1. **Archive css-lib (owner).** Make the folder read-only and keep it (or push it to a read-only remote); it is the record of the clean-room work.
2. **Real-drive check (needs a CSS disc in a drive).**
	Rip a CSS disc end to end and compare with MakeMKV's output (`mkvinfo`, ffmpeg decode).
	Add a probe command that records one `Unlock` handshake with a real drive (every `ICssDrive` call and its bytes) to a file,
	and a test that replays it like `HandshakeTests`: `Unlock` must send exactly the recorded bytes and return the recorded bus key. Record several drives if possible.
	Check the recordings against `spec.md` section 5, in particular the wire byte order.
	(This replaces the planned second drop to the clean side, `handover-2`: the clean side is finished, so the test goes into LunaDR.)
3. **License change (owner).** Update `LICENSE`, `README.md` and the initial plan's license line.
	Commits before the swap stay GPL.

## Open questions
- **What license after the swap?** (anti-circumvention law is a separate issue from the license.)
