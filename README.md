# ArcLoader

ArcLoader loads mods for [Consoles Forever](https://github.com/Jacobwasbeast/ConsolesForever). Mods are written in C#
and run on PC, Android, Wii U and Switch 2. It comes with the game, together with
[Arc API](https://github.com/Jacobwasbeast/ArcLoaderAPI).

**[Read the wiki](https://github.com/Jacobwasbeast/ArcLoaderAPI/wiki)** to make mods. Start with
[Your First Mod](https://github.com/Jacobwasbeast/ArcLoaderAPI/wiki/Your-First-Mod).

## Playing with mods

On PC, choose the ArcLoader installation in the launcher. **Open Mods Folder** under Installations opens its mods folder.
Put a mod's `.zip` file there: it is unpacked the next time you play. On Android, Wii U and Switch 2, choose With Mods
before the game starts.

## Building it

You need the .NET 10 SDK and a Release build of Consoles Forever. Put its repository next to this one, then run:

```sh
dotnet build ArcLoader.slnx -c Release
```

If the game is somewhere else, add `-p:ArcGameDir=` with the folder that holds `ConsolesForever.dll`. The loader and its
SDK are in `src/Arc.Host/bin/Release/net10.0`.

To check mods for consoles, build the checker once. It needs CMake, a C++17 compiler and zlib:

```sh
cmake -S wiiu/host -B out/host -DCMAKE_BUILD_TYPE=Release
cmake --build out/host --config Release
cmake --install out/host --config Release --prefix src/Arc.Host/bin/Release/net10.0
```

Then add the data for each console from its game file, with `wiiu` and the `.wuhb`, or `switch2` and the `.nro`:

```sh
dotnet src/Arc.Host/bin/Release/net10.0/ArcLoader.dll --export-console switch2 ConsolesForever.nro src/Arc.Host/bin/Release/net10.0/consoles/switch2
```

`dotnet test ArcLoader.slnx -c Release` runs the tests.

## Disclaimers

- This is an unofficial fan project. It is not affiliated with Mojang, Microsoft, 4J Studios or Nintendo.
- ArcLoader is made with the help of AI agents and thoroughly tested in game on Linux, Windows and Switch 2. It may
  still contain bugs: please report any you find on [GitHub](https://github.com/Jacobwasbeast/ArcLoader/issues), and
  back up your saves.
- Mods can run any code on your device. Only install mods from people you trust.

## License

GNU General Public License, version 3 or later. See [LICENSE](LICENSE). Mods can use any license: see the
[mod license exception](LICENSE-EXCEPTION.md).
