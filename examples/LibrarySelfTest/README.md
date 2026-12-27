# Library self-test

Runs .NET calls and logs each answer. A build check shows that a call compiles for a console. This shows
that it also gives the right answer there.

1. Run the mod on PC with `dotnet run -c Release` and keep the log.
2. Copy `bin/Release/net10.0` to the console's Mods folder, start the game and copy its log.
3. Compare them:

```sh
python3 compare.py pc.log console.log --expect expected-switch2.txt
```

`expected-wiiu.txt` and `expected-switch2.txt` hold the answers that differ by design. When the game closes
early, the script names the call that did it.

To cover another call, add a `Results.Add` line to the class that fits.
