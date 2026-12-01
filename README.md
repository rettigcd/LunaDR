# LunaDR

Rips movies and TV episodes from a DVD or a Blu-ray into MKV files, much like [MakeMKV](https://www.makemkv.com/) does.
Everything is C# on .NET 10, with no external tools or native libraries needed at run time.

- **Command line** (`lunadr-cli`): lists a disc's titles and rips the ones you name.
- **Windows app** (`LunaDR`): scans the disc when it is inserted, shows the titles and which parts of the disc they share,
	and rips the titles you check, with progress and remaining time.

The output is laid out like MakeMKV's: the video and audio are copied unchanged; DVD subtitles become VobSub tracks;
closed captions become a text subtitle track; chapters are kept.

## Requirements
- Windows 11 (the command line is written to be portable; see [docs/initial/current-plan.md](docs/initial/current-plan.md), "Platform").
- The [.NET 10 SDK](https://dotnet.microsoft.com/download).
- A DVD drive. CSS-protected discs are unlocked by the program itself.
- For Blu-rays: a Blu-ray drive, and for protected discs (most commercial ones) files that you supply: an AACS key file, and for some discs a BD+ table.
	See [Files you supply for protected Blu-rays](#files-you-supply-for-protected-blu-rays).

## Build
```
dotnet build LunaDR.slnx
dotnet test LunaDR.slnx
```
The unit tests (`tests/LunaDR.Core.Tests`) need no disc and take about a second.

## Command line
```
dotnet run --project src/LunaDR.Cli -- <command> [arguments] [options]
```
or run `src/LunaDR.Cli/bin/Debug/net10.0/lunadr-cli.exe` directly.

| Command | What it does |
|---|---|
| `lunadr-cli info E:` | List the titles: length, chapters, size, audio, subtitles, closed captions. Duplicates and "play all" compilations are marked. |
| `lunadr-cli mkv E: all C:\Rips` | Rip every title of at least 120 s to `C:\Rips\<Disc name> - title NN.mkv`. |
| `lunadr-cli mkv E: 1,3,6 C:\Rips` | Rip titles 1, 3 and 6 (the disc's own title numbers, as shown by `info`). |
| `lunadr-cli info E: --cells` | Also list every cell (a piece of video on the disc) with its number and the titles that play it. |
| `lunadr-cli mkv E: cells:30-33 C:\Rips` | Rip cells 30 to 33, joined into one file `<Disc name> - cells 30-33.mkv` (cells of one title set; one chapter per cell). |
| `lunadr-cli help mkv` | All options, with examples. |

The disc can be `disc:0` (the first DVD drive), a drive letter such as `E:`, or a folder that contains `VIDEO_TS`.
Useful `mkv` options: `--audio=eng`, `--subtitles=none`, `--captions=off`, `--no-compilations`, `--no-duplicates`, `--dry-run`, `--overwrite`.
Ctrl+C stops a rip cleanly; the unfinished file is removed.

## Blu-ray
`info` and `mkv` (and the Windows app) also work on a Blu-ray. Its titles are the disc's playlists, listed longest first and ripped by playlist number:
```
lunadr-cli info E:
lunadr-cli mkv E: 0 C:\Rips          (playlist 00000 -> C:\Rips\<Disc name> - playlist 00000.mkv)
```
- Formats: VC-1, H.264 and MPEG-2 video; AC3, E-AC3, DTS / DTS-HD, TrueHD (written as TrueHD plus its AC3 core; `--truehd-core=off` or the app's "AC3 copy of TrueHD" box leaves the core out) and LPCM audio; PGS subtitles.
- Not supported: UHD (4K) discs, discs that use AACS bus encryption, 3D, menus.

### Files you supply for protected Blu-rays
Blu-rays can have two layers of protection, and each needs a file that is not part of LunaDR. **LunaDR never downloads keys or tables.**
DVDs need none of this.

| Protection | Which discs | What you supply | Without it |
|---|---|---|---|
| **AACS** (encryption) | nearly all commercial Blu-rays | a key file, `KEYDB.cfg`, that covers the disc | the disc can't be ripped |
| **BD+** (deliberately damaged video, on top of AACS) | some commercial Blu-rays | the disc's conversion table, plus its media key in `KEYDB.cfg` | the disc rips, but the video has artifacts and some audio may be damaged |

You don't have to know in advance which protection a disc has: `lunadr-cli info E:` reports it, with the key file it found and whether the BD+ table was found.

#### AACS: the key file
1. Get a key file in [libaacs](https://www.videolan.org/developers/libaacs.html)'s `KEYDB.cfg` format. It is a text file with one line per disc:
	```
	0x<disc ID, 40 hex digits> = <title> | D | <date> | M | 0x<media key> | I | 0x<volume ID> | V | 0x<VUK> | U | 1-0x<unit key>
	```
	To decrypt a disc, its line must have the volume unique key (`V`) or the unit keys (`U`). The disc ID is the SHA-1 of the disc's `AACS\Unit_Key_RO.inf`.
2. Save it as `KEYDB.cfg` in one of these places (the first one found is used):
	- the folder of the program (`lunadr-cli.exe` or `LunaDR.exe`)
	- `%APPDATA%\aacs\` (recommended: both programs find it there, and a rebuild doesn't affect it)
	- `%LOCALAPPDATA%\aacs\`
3. Run `lunadr-cli info E:`; it shows the path of the key file it found.

`info` does not check that the file has a key for the disc; that happens when a rip starts. If the disc's ID is not listed, LunaDR tries the unit keys
of listed discs with the same volume name, and uses them only if they really decrypt the disc. If none do, the error message gives the disc ID to look for.

#### BD+: the conversion table
A BD+ disc needs the AACS key above, and also:

1. **The media key in `KEYDB.cfg`.** The disc's own line must have the `M` field (not every key list includes it). The media key is used to find the disc's table.
2. **The conversion table:** a file named `<media key, 32 hex digits>.bin`; a title may follow the key, as in `<media key>_SOME_TITLE.bin`.
	Collections of tables are linked from [this Doom9 thread](https://forum.doom9.org/showthread.php?p=1886086).
	A `.zip` that contains such files also works. `.7z` files are not read: unpack them, then copy the `.bin` file you need or re-pack them as a `.zip`.
3. Put the `.bin` or `.zip` in one of these folders (create it if needed):
	- `convtab\` in the folder of the program
	- `%APPDATA%\bdplus\convtab\` (recommended)
	- `%LOCALAPPDATA%\bdplus\convtab\`
4. Run `lunadr-cli info E:`. It says that the table is used, or exactly what is missing (including the file name to look for).
	The Windows app shows the same in its status line.

## Windows app
```
dotnet run --project src/LunaDR.Gui
```
or run `src/LunaDR.Gui/bin/Debug/net10.0-windows/LunaDR.exe`.

1. Insert a disc (or pick the drive and click **Scan**). The title list shows every title; short titles are dimmed,
	and the Note column says when a title repeats another one or is a compilation of other titles.
2. The cell map below the list shows which titles play which parts ("cells") of the disc: blue cells belong to one title, orange cells are shared.
	Click a title to highlight the titles that share its cells; hover over a cell for its details.
3. Check the titles to rip, choose the folder and the start of the file names, and click **Start**.
	To rip just part of the disc, click cells in the map (Ctrl+click to add more, Shift+click for a range) and click **Rip selected cells**.
4. Two progress bars show the current title and all titles, with the time left; the cell map fills in green as each cell is read.
	Finished files are listed below the bars, with **Open folder**.
	Check **Play a sound when done** to hear the Windows notification sound at the end.

The folder and the sound setting are remembered in `%APPDATA%\LunaDR\gui-settings.json`.

## Project layout
| Folder | Contents |
|---|---|
| `src/LunaDR.Core` | The ripping library: IFO parsing, CSS, reading the disc, MPEG demuxing, the Matroska writer, scanning and ripping; `Bluray/` for Blu-rays (playlists, AACS, transport streams). |
| `src/LunaDR.Cli` | The command-line app. |
| `src/LunaDR.Gui` | The Windows app (WPF). |
| `src/DvdProbe` | A developer tool for investigating discs and comparing MKV files. |
| `docs` | [current-plan.md](docs/initial/current-plan.md) (status, design decisions, next steps) and [log.md](docs/initial/log.md) (history). |

## License
The [MIT License](LICENSE): anyone may use, copy, change and distribute it for any purpose, as long as the copyright and license notice is kept.
Earlier versions were GPL version 2 or later, because their CSS code was ported from [libdvdcss](https://www.videolan.org/developers/libdvdcss.html).
That port has been replaced by a clean-room implementation ([docs/clean-css/plan.md](docs/clean-css/plan.md)), so no file in the current tree is derived from libdvdcss.
Commits before the swap contain the port and stay under the GPL (its text is in their `LICENSE`).

Whether ripping a particular disc is legal where you live is for you to determine.
