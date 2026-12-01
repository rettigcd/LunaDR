# Log

Append-only. Newest entries at the bottom. See [CLAUDE.md](../../CLAUDE.md) for the rules.

## 2026-11-30 08:18
- **Created this plan and log** (owner's request), with the same rules as the initial plan and log in `docs/initial/`.

## 2026-11-30 08:20
- **Filled in the plan with the clean-room steps** (owner's request): separate the contract, spec test project, known-answer vectors, recorded drive exchange, prose spec, review, clean repo, implement, bring back, license change.
- Decisions recorded (from the clean-room discussion with the owner): two sides with a wall; the spec is executable; the contract stays the same; a fixed list of what crosses the wall.
- Open questions: whether the original tables may cross as data, who the clean side is, and the license afterwards.

## 2026-11-30 08:26
- **New first step: find the original tables (Tab1, CryptTab0..3) in a non-GPL source.** Owner's decision: they want the tables from a source found in the wild if possible, not only from libdvdcss. The other steps moved down one (now 2..11). The open question on the tables now applies only if no such source is found.

## 2026-11-30 09:47
**Step done: searched for the original tables (Tab1, CryptTab0..3) outside libdvdcss.**
Each downloaded file was scanned for each table's values in order (hex or decimal, any layout); every formula below was checked against all entries.
- **Tab1** is found in many places, none clearly permissive:
	the anonymous 1999 C code and DeCSS.c (no license stated), Derek Fawcus's css_descramble.c (GPL v2), VobDec (GPL),
	Java, JavaScript, PHP and SML ports (no clear license), and Touretzky's plain-english.html (prose; all rights reserved by default).
	**It needs no copying:** Charles M. Hannum's "A Mathematical Description of the CSS Cipher"
	(https://www.cs.cmu.edu/~dst/DeCSS/Gallery/hannum-pal.html, no license stated) defines it as 8 logic equations (a "PAL"), which reproduce all 256 entries.
- **CryptTab0..3:** the only copy found outside libdvdcss is Fawcus's css-auth (https://www.cs.cmu.edu/~dst/DeCSS/css-auth/, GPL v2),
	which libdvdcss's CryptKey is based on. No permissive source was found (Touretzky's Gallery, web and GitHub searches).
	**But the stored values are masked:** CryptKey only uses `T1^~T2`, `T2^T3` and `T0^T2`, plus `T2[0..31]` to mask two constants. Unmasked:
	- `T0^T2`[x] = x ^ rotr(x, 1) (linear).
	- `T1^~T2`: out0 = x0, out1 = x1, out2 = !(x0 & x1) ^ x2, out3 = (x0 | x1 | x2) ^ x3;
		out4 = x4, out5 = x5, out6 = !(x4 | x5) ^ x6, out7 = out6 ^ x7.
	- `T2^T3` is the same function with its input bits rewired (x3, x2, x7, x6, x1, x0, x5, x4 feed inputs 0..7).
	- Secret ^ T2[0..4] = E2 A3 45 10 F4, published byte-reversed as "F4 10 45 A3 E2" at http://www.crypto-it.net/eng/symmetric/css.html (no license stated).
	- Variants[v] ^ T2[v] puts the 5 bits of v at bit positions 0, 2, 4, 5, 7.
	- CryptTab3's entries 256..287 are never used.
- **Decision:** tables cross the wall as formulas, never as values (Tab1 cited to Hannum).
- **Open question answered:** "If no non-GPL source is found, may the values come from libdvdcss?" No longer needed: no values cross.
	It is replaced by a narrower one: whether the CryptTab formulas, worked out here from the GPL values, are clean enough to hand over.
- Steps renumbered (old 2..11 are now 1..10).
	`CssTables.cs` labels were not changed, because the owner has uncommitted edits in it.

## 2026-11-30 09:58
**Open question answered:** "Are the CryptTab formulas, worked out here from the GPL values, clean enough to cross the wall?"
Owner's answer: yes. No one else publishes them, and formulas that describe the function itself are fundamental, not GPL expression.
The plan's design decision now names them explicitly among the formulas that cross.

## 2026-11-30 10:03
**Decision (owner):** the spec presents each table formula by its role, never by how it was found (no mention of the masked GPL tables),
and no table values cross the wall, in the spec or the tests (tests use behavior vectors and single formula values). Added to step 5.
Reason: describing the masking, or shipping full tables, would carry libdvdcss's layout across the wall.

## 2026-11-30 10:07
**Step done: separated the contract from the GPL files.**
- New files, written from scratch with new doc comments (each starts with a note that it is part of the clean-room contract, not derived from libdvdcss):
	`CssKey.cs`, `ICssDrive.cs`, and `Css.Sector.cs` (`Css.SectorSize`, `Css.IsScrambled`).
- `Css` became a `static partial class`, so `Css.IsScrambled` and every caller stay unchanged; `Css.cs` and `CssAuthentication.cs` keep only the CSS logic.
- Decision: `IsScrambled` moves out and goes to the clean side as finished code, not re-specified.
	Reason: it only reads MPEG-2 header fields (pack start code, stream ID, PES_scrambling_control), which are MPEG facts, not CSS logic.
- The owner's comment re-wrapping in the three CSS files was committed first, on its own.
- Steps renumbered (old 2..10 are now 1..9).

## 2026-11-30 10:19
- **Swapped steps 3 and 4** (owner's request): the prose spec is now step 3, the recorded drive exchange step 4.
	The spec comes from public sources and does not depend on the recordings, and writing it first does not need a drive and disc.

## 2026-11-30 10:20
- Step 4 now ends with checking the recordings against the spec's handshake order, and updating `spec.md` if a real drive shows a detail the public sources left out (owner's request; needed because the spec is now written first).

## 2026-11-30 10:24
**Step done: spec test project.** `tests/LunaDR.Css.SpecTests`, added to `LunaDR.slnx`; 20 tests, all pass against the current code.
- Uses only the public contract; `LunaDR.Core` does not grant it internals, and a test checks that (so it cannot reach `CssTables`).
- Covers what needs no vectors or disc: `CssKey`; `IsScrambled` on synthetic packs (scrambling bits, stream IDs 0xBB/0xBE/0xBF, missing pack header);
	`Unscramble`'s visible effects (clear sector untouched, bytes 0..0x7F kept, scrambling bits cleared, output depends on key and on bytes 0x54..0x58);
	`Unlock` with a fake drive (a refusal throws `IOException` and ends the session; with no free AGID it ends AGIDs 0..3 and retries).
- Namespace is `LunaDR.CssSpecTests`: `LunaDR.Css.SpecTests` would create a namespace `LunaDR.Css` that hides the `Css` class.
- Found while reading `Unlock` for the tests: the drive takes and returns challenges and keys byte-reversed. Added to the prose spec step, to be confirmed by recordings.
- `IsScrambled` vectors dropped from the vectors step (covered by synthetic sectors); the AGID retry no longer needs its own recording. Steps renumbered (now 1..8).

## 2026-11-30 10:28
**Decision (owner): spec tests are written Given / When / Then.** Each test has three commented sections, each an English sentence followed by its code:
the precondition (Given), the action (When) and the end state (Then). Reason: read alone, the comments state the behavior in plain English, which suits an executable spec.
The existing spec tests were rewritten that way; `CssKey_ZeroAndToString` was split into `CssKey_IsZero` and `CssKey_ToString` (one action each), so there are now 21.

## 2026-11-30 10:35
**Decision (owner): Given / When / Then refinements.** Each keyword is followed by a colon (`// Given: ...`), and each further precondition or check
gets its own `// And:` line right above the code it describes, in place of one long Then sentence covering several assertions.
Reason: keeps each English statement next to the code that implements it. All spec tests updated.

## 2026-11-30 10:40
**Step partly done: known-answer vectors that need no disc.**
- New probe command `cssvectors` (`src/DvdProbe/CssVectorsProbe.cs`) runs the current code on fixed inputs from its own fixed generator,
	so the files are byte-identical every run (checked), and writes them to `tests/LunaDR.Css.SpecTests/Vectors/`:
	`cryptkey.txt`, 192 vectors (3 key types × 32 variants × 2 challenges); `unscramble.txt`, 12 made-up packs (video, audio and private stream 1;
	scrambling values 1..3; all-zero, all-FF and random keys). Each file starts with comment lines describing its format.
- `KnownAnswerTests` (Given / When / Then) runs one test case per vector, plus a check that every key type and variant is covered. 226 spec tests pass.
	Checked that a corrupted recorded byte fails exactly that vector's test case.
- Limit: these vectors only prove the clean code matches the current code. Some outside evidence exists for CryptKey key types 0 and 1:
	the current code unlocks real drives. The real-disc vectors stay in step 1; `tests/data/css/` is now git-ignored for them.

## 2026-11-30 10:52
**Step done: known-answer vectors.**
- **Decision (owner): no real-disc vectors.** Question: why would the spec need a real disc? Answer: it does not. The owner knows the current code is real CSS
	(it has descrambled many discs), so vectors generated from it are trusted, and the end-to-end rip in "Bring it back" is the real-disc check.
	The planned capture into `tests/data/css/` was dropped, and its git-ignore line removed again.
- `AttackPattern` vectors without a disc: probe `cssvectors` now also writes `attackpattern.txt`, 10 made-up scrambled sectors.
	Each is made from a chosen plaintext and key using only the public `Css.Unscramble`: a byte's keystream depends only on the key, the seed bytes
	0x54..0x58 and its position, so descrambling 256 copies (copy c holding c in every scrambled byte) shows which scrambled value gives each wanted byte.
	The generator checks that each sector descrambles back to its plaintext, and that AttackPattern gives the intended outcome.
	6 recover the key they were made with (0xFF stuffing, periods 2, 3, 7, 16, 40); 4 must give none (no pattern; period 16 with one repeat;
	period 40 with exactly two repeats, one byte short; a period-5 pattern the plaintext does not continue).
	Found along the way: the attack needs the pattern to cover at least two periods plus one byte before 0x80.
- `cryptkey.txt` and `unscramble.txt` are unchanged (the new file is generated after them). 237 spec tests pass; a corrupted key fails its case with a named message.
- Steps renumbered (now 1..7).

## 2026-11-30 11:39
**Step done: prose spec, `docs/clean-css/spec.md`.**
- Written from public sources, cited: Hannum (descrambling, restated with his PAL equations), Stevenson (the 2^16 key search, suggested, not required),
	Touretzky's Gallery (DeCSSplus pattern attack, background), Crypto-IT (the authentication key).
	The authentication cipher is given by role: challenge shuffle, variant byte, two-register keystream, six rounds with three byte functions F, G, H.
	No table values; no mention of how the functions were found.
- Two more constants turned out to be formulas (worked out here from the current code, owner's earlier decision covers them):
	the key type 1 and 2 variant maps move the 5 variant bits (to 1,2,0,4,3 then XOR 0x0A; to 3,2,4,1,0 then XOR 0x12).
	The only non-formula data left is the three 10-byte challenge orders (spec 4.1); flagged for the owner's review step.
- The spec fixes LunaDR's host challenge at 00 01 .. 09 (the current code's choice), so recorded handshakes can be replayed exactly.
- **Completeness check:** a throwaway implementation written from the spec text alone (scratchpad, never committed, dirty side) matched
	all 192 CryptKey and 12 Unscramble vectors, the pattern rule on all 10 AttackPattern vectors, and the real Unlock (same bus key, same drive traffic)
	with a simulated drive for variants 0, 7, 19, 31. All on the first run.
	Limit: the AttackPattern key search itself was not reimplemented; for the success vectors the check confirms the rule's guess is the true plaintext.
- Steps renumbered (now 1..6).

## 2026-11-30 11:54
**Correction to the 11:39 entry (prose spec):** that entry called the three 10-byte challenge orders "non-formula data" but did not say where they came from.
They were copied from the current GPL code (`PermChallenge` in `CssAuthentication.cs`, from libdvdcss / css-auth), not derived and not from a public source.
**Decision (owner): the orders do not cross the wall; the clean side finds them from the vectors** (option 1 of three:
the others were looking for a public source, or keeping them as small protocol facts). Reason: it does not depend on what someone else published.
- Uniqueness checked first (scratchpad, spec-only CryptKey with the order as a parameter): of all 3,628,800 orderings per key type,
	exactly one reproduces all 64 of that key type's vectors, the current one; about 2 s per key type.
- `spec.md` 4.1 now says how to find them, in place of the three lists. Also fixed there: "five rounds" should have been six.
- New test `CryptKey_KeyTypeMatchesAllItsVectors`, one case per key type, so a wrong order is one clearly named failure.
	Checked by swapping two entries of key type 2's order in the current code: only that case (and its 64 per-vector cases) failed; code restored.
- Noted: key type 2 (bus key) is checked only by the vectors; a real drive never checks it and LunaDR does not use the bus key.
- The open review point about the orders is removed from the review step. 240 spec tests pass.

## 2026-11-30 12:52
**Decision (owner): option A, the CSS functions are built from public parts, with tests per part; afterwards the parts become internal.**
Question: could CryptKey (and the others) be decomposed into parts, each tested, then reassembled? Answer: yes, by splitting the current code.
Options were A (split the current GPL code into public parts and test them in LunaDR), B (parts only in the clean repo, checked only by a scratch
implementation), C (a printed worked example only). A chosen: every test the clean side gets has passed against known-correct code.
The owner confirmed nothing outside the CSS classes changes and no existing public signature changes; the parts are additions only, and temporary:
after the swap they become internal and their tests move to `LunaDR.Core.Tests` (added to "Bring it back").
- **Split:** new public `CssParts` (partial, in the two GPL files): Substitute, Keystream, GuessPlaintextStart, RecoverKey (was private
	RecoverTitleKey), VariantByte, AuthKeystream, AuthF/AuthG/AuthH, AuthRound, CryptKeyFromShuffled. `Unscramble`, `AttackPattern` and `CryptKey`
	now call them. All 240 spec tests and the core suite passed unchanged after the split.
	The challenge shuffle is deliberately not a part (a test of it would give the orders away).
- **Checked against the spec** (scratchpad): every part equals its spec formula, on all 256 inputs for the byte functions, all 96 variant bytes,
	and 200 random inputs for the keystreams and rounds. 0 mismatches.
- **`PartTests`** (51 test cases, Given / When / Then): spot values only, never a full table (12 inputs per byte function, 9 variant bytes,
	short keystream runs, 3 rounds, 3 shuffled CryptKeys); pattern-rule edge cases worked out by hand (smallest period wins a tie;
	two periods plus one byte is enough, exactly two is not); RecoverKey from 10 known bytes, and null for a wrong guess.
- **Stages:** every spec test now has a "Stage" trait, 0.Given 15, 1.UnlockErrors 3, 2.Unscramble 31, 3.AttackPattern 17, 4.CryptKey 225 (sum 291, checked).
	`spec.md` gained a Parts list per section and a "Build order" section (stages, test order, and two warnings: the "none" AttackPattern vectors pass
	with a function that always returns null; search for the orders only once every part passes).
- Fixed in the plan: steps 2 and 3 had been run together on one line by an earlier edit.

## 2026-11-30 13:02
**Question answered:** does the new clean repo need to preserve commit history? Answer: LunaDR's history must stay out of it (it holds the GPL files),
but the clean repo's own history must be kept untouched, as the clean-room evidence. Added to "Set up the clean repo" (owner's request):
start with `git init`; first commit = the hand-over package, tagged `handover`; keep every later commit including working notes, never rewrite;
archive read-only after the swap. Bringing the code back needs only the files plus the clean repo's URL and final commit.

## 2026-11-30 13:20
**Decision (owner): start the clean side without waiting for a drive recording.** Question: can the clean side start without the drive data?
Answer: yes; only `Unlock`'s success path uses it, and that can be tested now with a scripted drive.
- New `HandshakeTests` (stage `5.Unlock`, 5 cases): a fake drive plays its side of a correct handshake from a script made with the current code
	(variants 0, 13, 31: key 1 for the fixed host challenge, the drive's challenge, the expected key 2 and bus key, wire bytes reversed);
	plus a key 1 that matches no variant (00 00 00 00 00, checked against all 32) and a drive that refuses key 2, both ending the session.
	All 32 variants give different key 1 values for the host challenge, so the variant is always unique.
	Checked by sending the host challenge unreversed in the current code: all three full handshakes failed; code restored.
- Steps reordered: review, set up the clean repo, implement, then the recorded drive exchange (any time before "Bring it back"),
	whose replay test and any spec correction go to the clean repo as a second drop tagged `handover-2`.
- `spec.md` Build order gained stage `5.Unlock`. 296 spec tests pass.

## 2026-11-30 13:24
**Decision (owner): set up the clean repo first, then the owner reviews it** (steps 1 and 2 swapped). Reason: easier to review the real repo than a plan of it.
Rollback rule: the package is committed but left untagged, and no clean-side work starts until the review passes.
Passes: tag the first commit `handover`. Fails: delete the repo, fix the package in LunaDR, and set it up again; nothing to undo on the clean side.

## 2026-11-30 13:28
**Step done: set up the clean repo** at `c:/Users/Christopher.Rettig/src/rettigcd/css-lib` (owner chose the sibling folder name `css-lib`; local only, no remote).
- Made with `git init` (nothing from LunaDR's history); one commit `0487f03`, untagged until the owner's review passes.
- Same layout and names as LunaDR (`src/LunaDR.Core`, `tests/LunaDR.Css.SpecTests`), so the tests run unchanged and the finished files copy back one for one.
- Contents: the contract files and the spec tests with vectors, copied unchanged; `docs/spec.md` copied; new stubs for `Css`, `CssAuthentication` and
	`CssParts` (signatures from LunaDR, doc comments written new, nothing taken from the GPL files); `.editorconfig`; `.gitignore` without LunaDR's lines;
	`README.md`; empty `docs/log.md` for the clean side's notes; `CLAUDE.md` with the clean side's rules.
- Rules worth the owner's attention in review: nothing outside the folder (the sibling `LunaDR` is on the same disk); no CSS implementation of any kind;
	only the three cited pages, not the rest of Touretzky's Gallery (it also hosts implementations, including GPL css-auth); commit often, never rewrite.
- The cited sources are links, not copies (copying third-party pages into the repo was not needed). The plan said "the cited sources"; noted here.
- Before copying, reworded one test comment that said the handshake scripts were made "with the current code" (unclear outside LunaDR).
- Checked: builds; the 15 stage-0 tests and the 2 vector-file checks pass; the other 279 fail on the stubs.

## 2026-11-30 13:38
**Step done: owner's review of the clean repo passed** ("it looks good"). Tagged the first commit of css-lib, `0487f03`, as `handover`
(annotated tag). The clean side may start. Steps renumbered (now 1..4).

## 2026-11-30 13:39
**Open question answered:** "Who is the clean side?" Owner's answer: a fresh agent session, started in `css-lib`.
Trade-off noted when the question was raised: easy, but weaker evidence than a person who never read libdvdcss, since libdvdcss is almost certainly
in model training data. `css-lib/CLAUDE.md` forbids using remembered implementations; the session's commits and `docs/log.md` are the record.

## 2026-11-30 13:52
**Clean side question answered** (asked in css-lib's log, relayed by the owner): spec 3 says the guessed plaintext is the 10 bytes at 0x80 - (R/p)*p;
that offset can be as late as 0x7C, so the guess can include scrambled bytes. Literal, or keep repeating the pattern past 0x7F?
Answer: literal, as the clean side already did. It is the known-good code's behavior, which the swap must keep; such guesses are almost always wrong,
so the attack usually gives no key for very short patterns (harmless: TitleKeyFinder tries other sectors). An improvement would be a later, separate LunaDR change.
`spec.md` section 3 now says so explicitly; this clarification goes to css-lib with the second drop (`handover-2`), not now.

## 2026-11-30 14:31
**Dirty-side review of the finished clean code** (owner's request; read-only: css-lib was only read, and its tests were run in a clone in the scratchpad).
css-lib at `6542e82`, 10 commits after `handover`. Verdict: **no sign of the GPL code in it.**
- **Hand-over files untouched:** since `handover`, only `docs/log.md` and the three stub files changed (contract, spec, tests and vectors unchanged).
- **Tests:** all 296 pass, and each stage passes on its own.
- **No copied data:** no table of any size in the source (no byte array over 10 entries); `Substitute` builds its 256 entries at first use from the
	equations; no masked secret, no variant tables, no CryptTab-style pairs. The constants present are exactly the spec's: the authentication key
	`E2 A3 45 10 F4`, the variant bit moves and XORs, and the three challenge orders.
- **The challenge orders came from the search:** the log describes the search program (all 10! orderings per key type against the 64 vectors,
	about 6 s) and its result, one order per key type; they equal LunaDR's, as expected for facts.
- **Code shape differs from the GPL code where the spec left room:**
	- Descrambling keystream follows Hannum's register form (`StepL`/`StepM`), not the GPL code's `t1`..`t6` state and its key-loading transform.
	- **RecoverKey is a different algorithm:** for each of the 2^16 starting values of L it solves M from 40 output bits with a Gauss-Jordan
		elimination over GF(2) (precomputed tables), where the GPL code steps M backwards byte by byte with a 256-way search. The log says the clean side
		did not even read Stevenson's paper.
	- Rounds run i = 0..4 upward; the GPL code runs them downward with a carried "term".
- **Similar where the spec dictates it:** `GuessPlaintextStart`'s loop, `AuthKeystream`, and `Unlock`'s steps follow the spec closely, because the spec
	is precise there (it was written from the known-good code's behavior); `Unlock`'s variant loop uses the same common idiom
	(`for (v = 0; v < 32 && variant < 0; v++)`). Nothing beyond what the spec text gives.
- **Process record:** one commit per stage (13:41 to 13:45, after reading from 13:27), each logged with how it was done and that tests passed first time;
	the owner's answer to its question recorded; later commits for input checks (owner's /code-review there) and speed, each compared against
	the earlier commit by a throwaway program and logged.
- **Found in my own hand-over:** the three contract files (written on the dirty side) begin with "not derived from libdvdcss" and point to
	`docs/clean-css/plan.md`, which does not exist in css-lib. Harmless, but reword at "Bring it back".
- **To check at "Bring it back"** (behavior the clean side added beyond the spec, at the owner's request, or differences in edge cases):
	`Unscramble` throws for a span shorter than 2048 bytes (callers must pass whole sectors); `Unlock` throws if `ReadKey1` or `ReadChallenge`
	return the wrong length (check `WindowsCssDrive`); `VariantByte`/`CryptKey` throw for out-of-range variant or key type;
	`RecoverKey` returns the first key that fits, the GPL code the last (only differs if two keys fit, which ten known bytes make practically impossible).
- Limit: this is an informed comparison by the dirty side, not legal proof; the strongest evidence is css-lib's history.

## 2026-11-30 14:37
**Timing comparison, GPL vs clean** (owner's request, before "Bring it back"). One throwaway benchmark (scratchpad) built twice, against LunaDR's current
CSS code (already split into CssParts) and against a scratchpad clone of css-lib at `6542e82`; Release, fixed inputs, median of 5 to 7 runs, two rounds each.
Output hash identical in all runs (2000 sectors descrambled, 20000 CryptKey calls, the 10 AttackPattern vectors).
- Unscramble per sector: GPL 9.9 to 11.6 us, clean 6.3 to 7.4 us (about 1.6x faster; either is far above a DVD drive's ~22 MB/s).
- CryptKey per call: GPL 0.84 to 1.25 us, clean 0.88 to 0.98 us (same within noise).
- AttackPattern: finds key GPL 0.94 to 1.16 ms, clean 61 to 69 us (~15x); full search with no key GPL 1.0 to 1.3 ms, clean 102 to 118 us (~10x);
	no pattern both under 0.1 us.
- First call in a process (with JIT): clean about 1 ms more, once (its tables are built on first use).

## 2026-11-30 16:06
**Bring it back: done** (owner: "proceed with bring it back", without a drive; the real-drive checks become a later step).
- **Who and what:** the clean side was a fresh agent session started in `c:\Users\Christopher.Rettig\src\rettigcd\css-lib`, working only there.
	It received the `handover` commit `0487f03` (contract files, stubs, `docs/spec.md`, the spec tests and vectors, `CLAUDE.md` with the wall rules)
	and, through the owner, one answer (spec 3: the guess is taken literally) and the owner's review requests (input checks, speed).
	Its final commit is `6542e82`; css-lib is local only, no remote.
- **Differential check before the swap** (throwaway program, scratchpad): the GPL build made the inputs that need CSS to make
	(8,000 AttackPattern sectors: 6,000 scrambled from plaintexts with a pattern of period 1 to 50, a quarter of them broken at 0x80, 2,000 random;
	2,000 Unlock drive scripts: random variant or random key 1, random drive challenge, 1 in 10 refusing key 2, some with up to 5 failed StartSessions).
	Each build then wrote every output: 1,000,000 Unscramble (random keys, 1 in 8 clear) and 1,000,000 CryptKey (random key type, variant, challenge)
	as hashes per 10,000, one line per AttackPattern result (2,344 keys, 5,656 none) and per Unlock session (full drive traffic and result; 435 IOExceptions).
	The two output files are identical, and LunaDR's own build after the swap gives the same file again.
	So the clean `RecoverKey` returning the first fitting key (the GPL code the last) made no difference.
- **Swap:** `Css.cs`, `CssAuthentication.cs`, `CssParts.cs` copied from css-lib `6542e82`; `CssTables.cs` deleted (with it, all LICENSE NOTE blocks).
	The contract files were byte-identical in both repos. Changes after copying, comments only: new header lines on all six files (the clean files now
	point to `docs/clean-css/spec.md` and css-lib; the contract files' header no longer says "part of the contract" as if still to be handed over),
	and the two references to css-lib's `docs/log.md` say so.
- **Callers vs the clean side's new input checks:** every `Unscramble` call passes a whole 2048-byte sector (`TitleSectorReader`, `TitleKeyFinder`, probes);
	`WindowsCssDrive` always returns 5- and 10-byte replies; an IOException from `Unlock` is already caught by `TryUnlock`. Nothing to change.
- **Parts internal:** `CssParts` is now `internal` (LunaDR.Core already grants internals to `LunaDR.Core.Tests`);
	`PartTests` moved to `tests/LunaDR.Core.Tests/CssPartTests.cs` (class `CssPartTests`, stage traits removed, `Css.Css.` where the namespace hid the class).
	The public interface is again what it was before the clean-room work. Tests: 180 passed / 13 skipped core, 245 spec (296 CSS tests as before).
- **Docs:** README's license section and the initial plan's CSS and license decisions now say the port was replaced and the license is still GPL for now
	(the change itself is the owner's step); `makemkv-feature-gap.md`'s CSS row; a note at the top of `spec.md`.
- **Plan:** "Implement" and "Bring it back" removed. "Recorded drive exchange" became "Real-drive check" with the end-to-end rip:
	the replay test now goes into LunaDR rather than to the finished clean side as `handover-2`, and the spec 3 clarification needs no drop (the clean side
	already has it). Added "Archive css-lib (owner)".

## 2026-11-30 16:53
- **Archive css-lib: done** (owner): pushed to a remote and archived; the local folder is gone. Final commit `6542e82`, tag `handover` on `0487f03`.
	The remote URL is still to be recorded here.

## 2026-11-30 16:58
- css-lib's remote URL (owner): https://github.com/rettigcd/content-scramble/

## 2026-11-30 20:37
**Step done: real-drive check** (owner put a CSS DVD in the drive: HL-DT-ST BD-RE BP50NB40, firmware 1.02; disc DEAD_ZONE_S4_D1, 14 title sets).
- **New probe command `csshandshake`** (`src/DvdProbe/HandshakeProbe.cs`): runs `Unlock` through a recording `ICssDrive`, prints and optionally writes
	every call with its AGID and bytes (wire order), and reads 256 sectors of VTS 1 before and after.
	First run: before, the drive refused the read ("Copy Protection Error"); `Unlock` succeeded (AGID 3, variant 0, the drive accepted key 2);
	after, the read worked (27 of 256 sectors scrambled). Second run: a different drive challenge, key 2 and bus key, as expected.
- **Wire byte order (spec 5) confirmed:** the drive's key 1 `2A74D414FD` matches variant 0 only read reversed (the same bytes as `HandshakeTests`' variant 0 case).
- **Replay test:** `tests/LunaDR.Css.SpecTests/RecordedHandshakeTests.cs` replays each file in `Recordings/` (the two recordings, `hl-dt-st-bp50nb40-1.txt` and `-2.txt`):
	every call must be the next recorded one with the same bytes sent, and the bus key must match. The disc key block is recorded by length only (disc-specific, not needed).
	`spec.md`'s stage table lists the new test. Only one drive was available; more can be recorded any time.
- **Title keys:** the probe `key` found and verified all 14 title keys (0.4 to 16 s each). It failed at first: it never unlocked the drive and had only worked
	when something else had; it now calls `DriveUnlocker.TryUnlock` first, like the other probe commands.
- **End-to-end rip:** title 1 (42:33, 804,572 sectors) with the probe `rip` in 457 s, 1.6 GB, to the git-ignored `reference/rips/clean-css/title01.mkv`.
	ffmpeg (BtbN build, development check only) decodes all of it (`-map 0:v -map 0:a -f null`) with no error: MPEG-2 720x480, AC-3 5.1 and 2.0, subtitles.
	Not compared with MakeMKV's output (owner: checking that it plays is enough; it matches the parity goal "playable output").
- This replaces the planned second drop to the clean side (`handover-2`). Next step left: the license change (owner).

## 2026-11-30 21:35
**Open question answered:** "What license after the swap?" Owner: **no license for now.**
- `LICENSE` (GPL v2 text) removed; README's License section now says no license is granted (all rights reserved), that earlier versions were GPL because of the
	libdvdcss port, and that commits before the swap stay GPL. The initial plan's license decision says the same.
- Checked first that nothing else in the tree needs the GPL: the log records only the CSS code as ported; the Blu-ray code reads libaacs's key-file format
	(KEYDB.cfg) and follows its documented layout, which is not a port. Only `LICENSE` and the README mentioned the GPL.
- Last step done: the clean-room plan has no next steps and no open questions left.

## 2026-11-30 21:39
**Correction of the 21:35 entry** (owner): "no license" meant no restrictions on how people use LunaDR, not that no one may use it.
Without a license all rights are reserved, so a permissive license was needed. Choices offered: the Unlicense, 0BSD, MIT, CC0. Owner chose **the Unlicense**
(public-domain dedication with a fallback license; no conditions, not even keeping a notice).
- `LICENSE` now holds the Unlicense text; README's License section, the initial plan's license decision and this plan's Status say so.

## 2026-12-01 07:47
**License changed from the Unlicense to MIT** (owner). Details in the initial log (`docs/initial/log.md`).
