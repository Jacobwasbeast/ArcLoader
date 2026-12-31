# ArcLoader

## Build a mod

Install the .NET 10 SDK and extract the desktop release. Set `ArcSdk` to the absolute path of `bundled/loaders/ArcLoader/sdk` inside the game folder. Your mod can live anywhere.

Install the project template from that folder. In PowerShell, use `"$env:ArcSdk/templates"`
for the install path.

```sh
dotnet new install "$ArcSdk/templates"
dotnet new arcmod -n CopperTools --mod-id copper-tools
dotnet build CopperTools -c Release
```

The project includes a manifest, its [editor schema](sdk/templates/mod/arc.mod.schema.json)
and a server-start event listener. Use a stable lowercase mod ID. Keep the schema beside
the source manifest for offline completion. The build checks the manifest against the loader.
Place extension metadata in the `custom` object under your mod ID. For a data-only mod,
omit `assembly` and `entrypoints` and place the manifest alongside `data` or `assets`.
The generated DLL, manifest and resources are in `CopperTools/bin/Release/net10.0`.

### Starting from an existing project

Create `Example.csproj` with these contents.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="$(ArcSdk)/Arc.Mod.props" />
</Project>
```

Save this as `arc.mod.json` next to the project.

```json
{
  "schemaVersion": 1,
  "id": "example",
  "name": "Example",
  "version": "1.0.0",
  "assembly": "Example.dll",
  "entrypoints": { "main": ["Example.ExampleMod"] },
  "depends": { "consolesforever": ">=1.16.0", "arcloader": ">=1.16.0", "arc-api": ">=0.74.0" }
}
```

Save the following class as `ExampleMod.cs`.

```csharp
using Arc;
using Arc.Api.Event.Lifecycle;

namespace Example;

public sealed class ExampleMod : IModInitializer
{
    public void OnInitialize()
    {
        ServerLifecycleEvents.ServerStarted.Register(server =>
            Log.Info("example", "Server started"));
    }
}
```

Run `dotnet build -c Release`. The SDK checks dependencies, injection targets and the active entrypoint types. Copy the output folder under `bin/Release/net10.0` to its own directory in Mods. The manifest, DLL, assets and data belong together.

Use `main` for shared behavior, `client` with `IClientModInitializer` for rendering and input, and `server` with `IDedicatedServerModInitializer` for dedicated startup. Client builds include an integrated server. Set `ArcSide` to `server` for a mod that only runs on dedicated servers.

### Mistakes in asset and data files

Building a mod also reads its JSON files. A syntax error stops the build with ARC026 and the
file, line and column. ARC027 warns when a model or block state names a texture or model that
is missing from your mod.

### Running and debugging a mod

Run `dotnet run` in the project folder to start the game with your mod and Arc API. Worlds,
settings and logs go in the project's `run` folder. Put other mods to test with in `run/mods`.
Arguments after `--` go to the game. This opens the world in `run/saves/games/my-world`:

```sh
dotnet run -- --world my-world
```

| Property | Use |
| --- | --- |
| `-p:ArcDebug=true` | Wait at startup until you attach a debugger. The console prints the process ID. |
| `-p:ArcSide=server` | Run the dedicated server. |
| `-p:ArcJavaDir="..."` | Use this `.minecraft` folder when it isn't in the usual place. |
| `-p:ArcGameArgs="..."` | Pass the same game arguments on every run. |

### Changing a mod while the game runs

Start the game with `dotnet watch` in place of `dotnet run` (ArcLoader 0.15 and Arc API 0.62):

```sh
dotnet watch -- --world my-world
```

Save a file and the running game uses it, usually within a second.

| You change | What happens |
| --- | --- |
| Code, including the body of a mixin handler | The next call runs the new code. |
| Files in `assets`, `data`, `resourcepacks` or `generated` | Textures, models, sounds, text, recipes, tags and loot reload in the open world. |
| Which hooks a mixin has, or `arc.mod.json` | The game restarts by itself. |

Code that already ran, such as `OnInitialize`, doesn't run again. Press Ctrl+R in the terminal to
restart when you change what it registers. A mistake in the code or a JSON file is printed in the
terminal, and the game keeps the last version that worked.

Hot reload in an IDE updates code in the same way. Restart from the IDE after changing hooks.

A mod that reads its own files can listen to `ModContainer.FilesChanged`.

### Trying touch and consoles

| Command | What it does |
| --- | --- |
| `dotnet run -p:ArcDevice=touch` | Starts the game with the touch controls. The mouse acts as a finger. |
| `dotnet run -p:ArcDevice=wiiu` | Starts the game as a Wii U, with its buttons, menus, world sizes and limits. |
| `dotnet run -p:ArcDevice=switch2` | Starts the game as a Switch 2, with its buttons, menus and touch screen. |

The game runs on your computer each time. `ArcLoader.Instance.Platform` returns the console's id, and
only mods that list that console in `platforms` load.

`dotnet build` checks the mod for both consoles, so a call they don't support shows up at the line
that makes it.

### Generating data files

With Arc API 0.56, `dotnet build -t:ArcGenerate` runs your mod's `datagen` entrypoint and writes
its files to `generated/`. The next build includes them. See the API guide for the entrypoint.

### Testing in the game

With Arc API 0.60, `dotnet build -t:ArcTest` starts a server with your mod and runs the tests of its
`gametest` entrypoint. The build fails when a test does. See the API guide for writing them.

### Making a release

`dotnet build -c Release -t:ArcPackage` checks the mod and writes `release/<id>-<version>.zip`.
Players extract it into their Mods folder. A `LICENSE` file beside the project is included. Building the same source with the same tools gives
an identical file. Release builds leave your folder names out of the DLL and its debug symbols.

## Including other mods

A mod can carry the mods it needs, so players install one folder. Add their built folders to
your project (ArcLoader 0.13 or later):

```xml
<ItemGroup>
  <ArcIncludedMod Include="../ExampleLibrary/bin/Release/net10.0" />
</ItemGroup>
```

The build copies each one to `mods/<id>` in your output. Outside a project, run
`ArcLoader --include <built mod folder> <library mod folder>...`. Still list the library in
`depends` if your mod can't run without it.

- When several copies of a mod are found, the newest one loads.
- An included mod whose own requirements are missing is left out without an error. Use this for
  optional support: put the code that needs another mod in a small mod that `depends` on it, and
  include that.
- `ModContainer.Parent` returns the mod that carried it.

### Libraries from NuGet

Add a package to your project as usual (ArcLoader 0.18 or later):

```xml
<ItemGroup>
  <PackageReference Include="Concentus" Version="2.2.2" />
</ItemGroup>
```

The build puts each DLL of the package, and of the packages it needs, in a small mod inside yours. When several mods
carry the same library, the newest one loads. The build checks a library for the consoles as it checks your own code.
Choose libraries without native code, as only their .NET code is included. Follow the library's license.

## Managing installed mods

```bash
ArcLoader --list <mods folder> <game folder>
ArcLoader --disable <mods folder> example-tools
ArcLoader --enable <mods folder> example-tools
```

`--list` shows what would load, in order. A mod that is off stays in the folder. Its ID is kept in
`disabled.txt` there, one per line, which also works on Wii U.

To give someone the same mods, export a set and let them check their folder against it:

```bash
ArcLoader --export-set <mods folder> friends.json <config folder>
ArcLoader --check-set <mods folder> friends.json <config folder>
```

The file holds IDs, versions and hashes, not the mods. The check names every missing, different or
extra mod. The config folder is optional.

## Reading the loader state

ArcLoader 0.5 keeps process setup and registration inside the host. Use
`ArcLoader.Instance.EnvironmentType`, `GameDir` and `ConfigDir` to read the launch settings.
Look up metadata with `GetModContainer(id)` or iterate `AllMods` in load order. The lists
returned for mods, authors, dependencies and entrypoints are snapshots. Write messages
through `Log.Info`, `Log.Warn` and `Log.Error` with your mod ID as the source.

ArcLoader 0.12 adds `ArcLoader.Instance.Platform`, which holds the same ID as the manifest's
`platforms` list: `pc`, `android`, `wiiu` or `switch2`. `IsDevelopment` is true when the game was started
from a mod project.

`Metadata.License` and `Metadata.Contact` return the manifest's `license` and `contact`
entries. `Metadata.CustomJson` returns its `custom` object as JSON, so one mod can read what
another declares for it:

```json
{
  "license": "MIT",
  "contact": { "homepage": "https://example.com", "issues": "https://example.com/issues" },
  "custom": { "example-menu": { "title": "Copper Tools" } }
}
```

ArcLoader 0.13 adds `Metadata.Contributors`. `ModContainer.FindPath("data/example/list.txt")`
returns the full path of a file or folder in a mod, or null when it isn't there.

ArcLoader 0.14 adds `Contact` to each person in `Authors` and `Contributors`, and lets you compare
versions. `Metadata.Version.Satisfies(">=1.2.0")` takes the same ranges as `depends`, and
`CompareTo` orders two versions.

### Accepting add-ons through entrypoints

A mod can offer its own entrypoint key. An add-on that depends on it implements your interface
and declares the class in its manifest:

```json
"entrypoints": { "example-menu": ["Addon.MenuAddon"] }
```

Call every add-on from your initializer:

```csharp
ArcLoader.Instance.InvokeEntrypoints<IMenuAddon>("example-menu", addon => addon.Register(menu));
```

Every add-on is called. If any of them throws, the game then stops with an error naming the
add-on, its version and class.
Use `GetEntrypointContainers` when you need to know which mod an instance came from. Its
`Provider` holds the mod and `Entrypoint` the instance.

Use `ArcLoader.Instance.InstallationConfigDir` with ArcLoader 0.8 or later for
settings specific to the selected installation. Keep files in a subdirectory
named after your mod ID. `ConfigDir` remains shared within one game data folder.

The launcher supplies `ARC_INSTALLATION_ID` to ArcLoader. For manual client
launches, set this environment variable to a stable ID of up to 64 lowercase
letters, digits, underscores or dashes. The default is the shared config folder.
Dedicated servers use the config folder under their working directory.

A launcher can set `ARC_PROGRESS=1` to follow the start. ArcLoader then prints lines such
as `@progress weave 2 4`: the step, how much of it is done and the total. The steps are
`scan`, `weave` and `load`.

## Finding out what went wrong

Mod messages are saved in the game's `logs/latest.log` under the mod ID. When ArcLoader stops
before the game starts, the reasons are in `logs/arcloader.log`.

A crash writes `logs/crash-<date>.txt` on every device. It starts in plain words: which mod
crashed the game, what went wrong, the open screen, what was running and the installed mods.
The full stack trace is under `Details for developers`. A mod that fails while starting gets
the same report.

## Checking an installation

Run the desktop checker against a complete Mods folder before launching. Add `--server`
and point `--game` at the dedicated server to check a server installation.

```sh
ArcLoader --check --game ./game --mods ./Mods --report ./check.json
```

The check resolves dependencies, weaves the selected mods and verifies the active entrypoint
types. Constructors and initializers run at launch. The optional JSON report includes the game
build, loader version, side, discovered mods, load order, exit code and diagnostics. Each
diagnostic includes a code, severity, source, message and suggested action. Reports include
local paths. Review them before sharing.

ARC022 identifies a direct field or method reference that the selected game or
Arc runtime cannot resolve. Check the named mod and any helper DLLs against that
installation. Rebuild against the matching SDK and run the check again.

### Comparing hooks across builds

Run the same check on two installations with ArcLoader 0.9 or later. Keep
the mod folders and target side the same when testing a game update.

```sh
ArcLoader --check --game ./old --mods ./Mods --report old.json
ArcLoader --check --game ./new --mods ./Mods --report new.json
ArcLoader --compare-hooks old.json new.json
```

Use `--server` on both checks for a dedicated server. For a console,
use `ArcLoader --check-console wiiu ConsolesForever.wuhb --mod ./my-mod --report console.json`,
or `switch2` with the `.nro`.
Keep the compiler output alongside the console report.

The report lists each handler, the requested and resolved method, any group,
the number of matching instructions and the number selected. It marks unused
hooks separately. Compare two successful reports from the same side. Exit 0
means the recorded selections match. ARC023 exits with 4 and prints removed
and added bindings. ARC018 exits with 2 for incompatible reports. Repeat the
gameplay test after updating, even if the hook counts match.

### Looking at patched code

Add `--dump <folder>` to a check or a launch to write the game assemblies as they run with
your mods. Open one in a decompiler such as ILSpy next to the original to see where each
handler was called. Do not share the dumped files, they contain the game.

Handlers keep their own names, so a .NET profiler shows the time spent under each mod's assembly.

## Separating client and server code

Use the client entrypoint for rendering and input. Keep references to client types in that class
or in a client helper. The dedicated server runs the shared and server entrypoints.

Each build checks your mod for the client and, unless its manifest says `"environment": "client"`,
for dedicated servers. The desktop host checks active entrypoints and mixin handlers. It follows calls
through local methods and installed managed dependencies, including their type
initializers. ARC020 identifies an unavailable type on an unconditional path.
Follow the DLL and method names in order to find the reference. Move client
work to a client entrypoint and dedicated host work to a server entrypoint.

ARC021 flags conditional paths and callbacks for review. A stored delegate may
run later. Test both sides to exercise callbacks and dynamically loaded code.

## Sharing a desktop library

Ship managed helper DLLs beside the mod DLL that references them. Keep their original
assembly names. Require ArcLoader 0.4.2 or later when using event hooks from a helper.
Calls from these libraries activate conditional hooks just like calls in the mod itself. When two mods use the same library, include the same build in both folders.
For a library that registers hooks or has entrypoints, package it as its own mod and require it
in `depends`.

The desktop check follows managed references before weaving. ARC017 identifies missing files,
incompatible versions and conflicting assembly names. The launch log lists the selected library
and its source folder. Use the console check separately for Wii U and Switch 2.

### Packaging a desktop native library

For a C# import such as `[DllImport("example_audio")]`, place each build under
the matching runtime identifier in your project. ArcLoader 0.9.1's SDK copies
these folders to the output.

```text
runtimes/linux-x64/native/libexample_audio.so
runtimes/win-x64/native/example_audio.dll
```

Use the same build for a shared import name across mods. Give incompatible
builds distinct import names. The desktop check compares packaged copies for
the current platform before startup. It also checks libraries beside assemblies.
The game and normal .NET search paths take priority over the runtime folder.

Run the feature that uses the library on each target. ARC017 reports conflicting
copies. For ARC024 check the operating system, CPU architecture, exported
function name and dependencies of the library named in the startup log.

## Checking a library release

Keep the previously released mod folder separate from your build output. Set `ArcPreviousMod` to its
path to check public signatures on each SDK build, or compare two built mod folders directly.

```sh
dotnet build -c Release -p:ArcPreviousMod="/path/to/released-mod"
dotnet "$ArcSdk/../ArcLoader.dll" --compare-api "/path/to/released-mod" "/path/to/candidate"
```

Both folders need an `arc.mod.json`, the same mod ID and the declared DLL. The report lists additions
and removals for public and protected types, members, parameter names, constants, interfaces and
generic constraints. It skips mixin classes. ARC015 fails the check if the version went backwards
or public signatures changed without a version increase. ARC016 warns about removed signatures.
Check behavior separately by running a consuming mod.

## Combining mixins

In ArcLoader 0.4.1, lower priority numbers run first at each hook point. Ties follow mod
load order, then handler declaration order. Before and after observers target the original
call and can run around one redirect. Two redirects for the same call fail the check
with both owners, even when the target is optional. Use an ordinal for distinct calls,
or `WrapCall` when several mods may change the same call.

Cancelling a return or tail callback keeps its result and skips subsequent callbacks at
that return. An overwrite replaces the method body, so required hooks inside the old
body conflict with it.

## Changing a value or a call

ArcLoader 0.10 adds hooks that several mods can apply to the same line of game
code. Each handler runs once, in priority order. Require `"arcloader": ">=0.10.0"`.

| Attribute | Handler receives | Handler returns |
|---|---|---|
| `ModifyArgument` | One argument of a call, counted from zero, or a value stored in a field | The new argument |
| `ModifyValue` | The result of a call, constructor or field read | The new value |
| `ModifyConstant` | A number or string written in the method | The new value |
| `WrapCall` | The call's arguments and result, or a value stored in a field, by `ref` | `true` to make the call or store the value |

```csharp
[Mixin(typeof(FoodData))]
public static class FoodMixin
{
    [ModifyArgument("Eat(FoodItem,ItemInstance)", "FoodData::Eat(int,float)", 0)]
    public static int ExtraFood(int nutrition)
    {
        return nutrition + 1;
    }

    [ModifyValue("AddExhaustion", "FoodConstants::MaxSaturation")]
    public static float Limit(float saturation)
    {
        return saturation * 2;
    }

    [ModifyConstant("Eat(int,float)", 2.0f)]
    public static float SaturationScale(float scale)
    {
        return 1.5f;
    }

    [WrapCall("Eat(FoodItem,ItemInstance)", "FoodItem::GetNutrition")]
    public static bool Nutrition(FoodItem receiver, ref ItemInstance item, ref int result)
    {
        if (receiver != Items.Apple)
            return true;
        result = 8;
        return false;
    }
}
```

A `WrapCall` handler takes the instance first for an instance call. Pass a struct
instance by `ref`. The result starts at its default value and is left out for a
call that returns nothing. When a handler returns `false`, the remaining wrappers,
the call and any `Invoke` hooks around it are skipped. `ModifyValue` handlers
still receive the result.

Write constants with their C# type, such as `2.0f` or `64L`. Use an `int` for
`bool`, `char`, enum and small integer values. The compiler can combine constants
or drop a zero, so check the match count.

These handlers and `Redirect` can also take the target method's instance after
the parameters above, or the instance followed by all of its arguments. Declare
one of those arguments as `ref` to change it for the rest of the method. `Inject`
handlers accept `ref` arguments in the same way.

```csharp
[Inject("AddExhaustion", At.Head)]
public static void HalfExhaustion(FoodData self, ref float exhaustion, ref CallbackInfo ci)
{
    exhaustion *= 0.5f;
}
```

### Using a local variable

With ArcLoader 0.14, a handler can read a local variable of the target method. Mark the parameter
with `[Local]` and put it after all the others. Use `ref` to change the variable.

```csharp
[Inject("Tally", At.Invoke, Target = "Workshop::Combine")]
public static void AddBonus(Workshop self, ref CallbackInfo ci, ref int result, [Local] ref int total)
{
    total += 10;
}
```

`[Local]` takes the first local of that type. `Ordinal = 1` takes the second one, and `Index` takes
the local in that slot. When nothing fits, the build error lists the method's locals. Release and
Debug builds of the game can order them differently, so check the mod against the released game.
`At.Head` has no locals to read.

### Hooking part of a method

`From` and `To` limit a hook to the code between two calls. Either one can be left out. Match
counts and `Ordinal` then cover only that part. Require ArcLoader 0.14.

```csharp
[ModifyValue("Stages", "Workshop::Combine", From = "System.Math::Abs(int)", To = "Helper::Value")]
public static int SecondStage(int value)
{
    return value + 1;
}
```

### Changing what is stored in a field

Name the field instead of a call. `ModifyArgument` changes the stored value, and a `WrapCall`
handler that returns `false` leaves the field alone. Require ArcLoader 0.14.

```csharp
[ModifyArgument("Store", "Workshop::Made", 0)]
public static int StoreMore(int amount)
{
    return amount + 1;
}
```

## Accessing a game member from C#

Prefer Arc API events and public game methods. If a mod needs a specific non-public
member, use a C# `UnsafeAccessor` declaration. Set `"arcloader": ">=0.7.0"` in
`depends` and check the mod against each supported game build.

This example reads the current state of a random number generator and calls its
protected method. Try it on a generator owned by your mod. Calling `Step` advances it.

```csharp
using System.Runtime.CompilerServices;
using Random = ConsolesForever.Util.Math.Random;

internal static class RandomAccess
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_seed")]
    internal static extern ref long Seed(Random random);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Next")]
    internal static extern int Step(Random random, int bits);
}
```

Use `RandomAccess.Seed(random)` to read the field and `RandomAccess.Step(random, 16)`
to generate 16 bits. Declare the exact return and argument types. The first parameter
identifies the declaring type. Pass the instance for a class, or `ref` for a struct.
For `StaticField` and `StaticMethod`, pass `default` as the first argument.
For `Constructor`, return the declaring type and supply only the constructor arguments.

Use non-generic declarations and declaring types for portable mods. Run the Wii U
check with the intended target. If ARC014 names a missing field or method, check its
declaring type, name, static or instance kind and full signature against that build.

## Checking a mixin across game updates

ArcLoader 0.3 supports `MinMatches`, `MaxMatches` and `ExpectedMatches` on `Inject` and `Redirect`.
Declare `"arcloader": ">=0.3.0"` when relying on these limits.

```csharp
[Inject("Run", At.Invoke, Target = "Helper::Note", MinMatches = 1, MaxMatches = 2, ExpectedMatches = 1)]
```

The selector counts matching instructions before applying `Ordinal`. The example accepts one or two
calls. Two produce build warning ARC013. Zero or three prevent loading. The default requires at
least one match. Set `MinMatches = 0` for an optional call within a required method.

For a specific exit, use `At.Return` with a zero-based `Ordinal` and require
ArcLoader 0.8.1 or later. The order follows the compiled method. Recheck the selection
after changing game builds.

Use `At.Return` to run whenever a method ends. `At.Tail` runs only at the last compiled return.
C# often compiles a method that ends in `if` and `else` into several returns, so `At.Tail` can miss
the common path. ARC028 warns about it. Set `ExpectedMatches = 1` when you want just that return.

For library hooks use `[WhenUsed(typeof(MyEvents))]` to activate a mixin when a different mod
references any member of the class. Use `[WhenUsed(typeof(MyEvents), nameof(MyEvents.Tick))]`
to limit it to one member. These forms require ArcLoader 0.3. An existing string selector
such as `[WhenUsed("Example.MyEvents::Tick")]` also works.

`[WhenLoaded("other-mod")]` applies a mixin only when that mod is installed, by its ID or one it
provides. Add `Absent = true` to apply it only when the mod is missing. Several of these must all
hold. Require ArcLoader 0.14.

### Supporting alternative hooks

Use `[InjectionGroup]` when different game builds offer different places for
the same callback. Require `"arcloader": ">=0.9.0"` in your manifest. This
example accepts exactly one matching call in `Run`.

```csharp
[InjectionGroup("note", MaxMatches = 1)]
[Inject("Run", At.Invoke, Target = "Helper::Note")]
[Inject("Run", At.Invoke, Target = "Helper::Record")]
public static void BeforeNote(object instance, ref CallbackInfo ci)
{
    Log.Info("example", "Writing a note");
}
```

Use the same group name on separate handlers in one mixin class when the
signatures differ. Each group needs at least one selected site. A missing
method or explicit overload contributes zero. An ambiguous method or an
invalid handler still fails the build. Set an individual hook's `MinMatches`
to require it even when another alternative succeeds.

Group limits count sites **after** ordinal selection. Each hook checks its
own limits first. A group accepts the intersection of its declared limits.
Check every supported game build. ARC014 lists the group's selections when
the total falls outside its limits.

## Local builds

For separate installations, set `ArcGameDir` to the game directory, `ArcHostDir` to the loader directory and `ArcApiPath` to the installed API mod directory. Set `ArcUseApi` to `false` for a loader-only mod. Put overrides above the import. Add each extra mod folder with `<ArcModDependency Include="path/to/mod/output" />` in an item group, along with the normal C# project or assembly reference.

Build the loader from source with `dotnet build src/Arc.Host -c Release -p:ArcGameDir=PATH`. The SDK is in the host output. Build the native checker once with CMake, a C++17 compiler and zlib. Later loader builds update it.

```sh
cmake -S wiiu/host -B out/host -DCMAKE_BUILD_TYPE=Release
cmake --build out/host --config Release
cmake --install out/host --config Release --prefix src/Arc.Host/bin/Release/net10.0
```

## Saving without stutters

Writing a file can take tens of milliseconds on a console's SD card, and the game cannot draw meanwhile. Save with
`SavedFiles.Write` from Arc API, which writes in the background. ARC035 points at code that writes a file directly.

## Console compatibility

The SDK checks your mod for each console in its `platforms` list. Use `ArcSide=server` for a dedicated
server build. The check data is in the loader's `consoles` folder. A loader built from source makes it
from a game file:

```sh
dotnet src/Arc.Host/bin/Release/net10.0/ArcLoader.dll --export-console switch2 ConsolesForever.nro src/Arc.Host/bin/Release/net10.0/consoles/switch2
```

Set `ArcC1Host` if the checker lives outside the loader directory.

The build weaves against the bundled API and runs C1. A generic virtual call can stop
compilation. The diagnostic includes the method chain, including calls inside library methods
such as LINQ projections. Use a normal loop when the projection needs an unsupported call.

`Task`, `async`, `Timer` and the MD5, SHA and HMAC hashes work on both consoles. Consoles run up to
four background tasks at once and share the processor with the game, so keep them short. Return to
the game's thread with Arc API's `Execute` before you touch the world. `Parallel` works too, but it makes
preparing the mod on Wii U much slower, so prefer `Task.Run` there.

ArcLoader knows about 4,600 .NET calls that give the same answer on PC, Wii U and Switch 2, because its self-tests
run each of them on all three. ARC037 points at a call in your mod that is not one of them. Test that call on a
console, or use another way:

| Instead of | Use |
| --- | --- |
| `HttpClient` and sockets | `ArcHttp` in Arc API |
| `Marshal` and `NativeMemory` | `ArcBuffer` in Arc API |
| Writing files with `File` | `SavedFiles` in Arc API |
| `JsonSerializer` | `ConsolesForever.Util.Io.Json` |
| `Regex` | `string` and `span` methods |

Encryption, signing and secure random numbers do not work on either console. A call a console does not have throws
`PlatformNotSupportedException`, which your mod can catch. Its text names the call.

Consoles keep no enum names. An enum in text shows its number, and calls such as `Enum.TryParse`
and `Enum.GetNames` do not work. ARC033 points at each place. Use a switch or a table for the
names. `HasFlag`, comparisons and enum dictionary keys work.

Wii U stores the highest byte of a number first. Use `BinaryPrimitives` for bytes that go into a file
or a packet. `BitConverter`, `MemoryMarshal`, `Buffer.BlockCopy`, `new BitArray(int[])` and pointers into
a number give the console's own order. ARC036 points at the calls it can find.

To see whether a .NET call gives the same answer on a console as on PC, add it to the
[library self-test](examples/LibrarySelfTest/README.md). [LibraryCoverage](examples/LibraryCoverage/README.md) makes
tests for every public call of a list of .NET types.

ARC001 identifies a call that always fails on the console. Keep the matching portable PDB beside your DLL or embed it to get the C# file, line and column in build output. The call path identifies the mod method even without symbols. Shared target dependencies also have a path from game code. ARC002 means compilation failed. ARC003 means the target or tooling could not be used.

## Manifest rules

- With ArcLoader 0.6 or newer, add `"provides": ["example-storage"]` to satisfy dependencies
  on another ID at your mod’s version. Each ID must have a single owner. Both IDs resolve
  to the same container, and the loader runs your entrypoints once. Declare the assembly
  references your consumers need separately.
- `depends` requires a compatible version and orders that mod first.
- `recommends` warns when missing or incompatible. `suggests` warns only for an incompatible installed version.
- `breaks` rejects a matching installed version. `conflicts` warns.
- A range such as `>=0.2.0 <0.3.0` requires both conditions. Use an array of ranges or `||` for alternatives. Partial wildcards such as `1.2.*` match that series.
- `environment` selects `*`, `client` or `server`. Use `platforms` to limit the supported platforms: `pc`, `android`, `wiiu` and `switch2`.
- Give each assembly a unique file name and use stable mod IDs. Load executable mods only from sources you trust.

### Targeting a game version

The game has the ID `consolesforever`, so a mod asks for a version as it does for another mod.
The title screen shows the version you are running. It starts with the Minecraft version the game follows
and ends with a count of our stable builds, so 1.16.4 is the fourth update of the 1.16 game.

```json
"depends": { "consolesforever": ">=1.16.0 <1.17.0" }
```

An upper limit such as `<1.17.0` stops the mod from loading on a newer game. Without one, the mod still loads after the
game moves to a newer Minecraft version, and the player is told that it was made for the older one and may not work as
expected. Rebuild the mod with the newer game to clear that message. ArcLoader reads the version from the
`ConsolesForever` references in your DLL, or from the lowest version in `depends` for a mod without one. In code, use
`ModMetadata.OlderGameVersion`.

`breaks` and `conflicts` accept it too. In code, read it with
`ArcLoader.Instance.GetModContainer("consolesforever").Metadata.Version`.

### Targeting a specific game build

Use the version whenever you can. If your mod relies on game methods unique to
particular builds, add the exact IDs shown by the game to your manifest. Append
`-modified` for a build marked modified. Include the minimum loader version so older
installations also stop before loading the mod.

```json
{
  "id": "build-specific",
  "version": "1.0.0",
  "gameBuilds": ["405d0900", "405d0900-modified"],
  "depends": { "arcloader": ">=0.4.0" }
}
```

Omit `gameBuilds` to allow any game build. The desktop checker reads the supplied game
assembly. For a console check, it reads the version embedded in that game.

## License

GNU General Public License, version 3 or later. See [LICENSE](LICENSE). Mods can use any license: see the
[mod license exception](LICENSE-EXCEPTION.md).
