# Arcana - An Occult Overhaul

Arcana is a script mod for The Sims 3 that overhauls Witches, Genies, and Fairies through expanded magical progression, unique perks and specializations, new abilities, spell research, and enchanting. The mod introduces a redesigned Supernatural Journal and a functional Grandiose Grimoire.

## Build Requirements

* Windows
* [Python](https://www.python.org/downloads/) 3.9 or newer
* .NET Framework 4.x C# compiler or [.NET SDK](https://dotnet.microsoft.com/download)
* A local installation of The Sims 3

## User Requirements

* The Sims 3
* The Sims 3: Supernatural
* The Sims 3: Showtime

Additional expansion-specific features require their respective expansion packs.

## Building

Run from the repository root:

```bat
build.bat
```

The build automatically locates The Sims 3, extracts the required game assemblies, compiles the C# source, and packages the mod.

If the game installation is not detected, specify its location manually:

```bat
build.bat --game-dir "C:\Path\To\The Sims 3"
```

Output: `build/output/Arcana - An Occult Overhaul.package`.

## Installation

Place the generated `.package` file in:

`Documents/Electronic Arts/The Sims 3/Mods/Packages`
