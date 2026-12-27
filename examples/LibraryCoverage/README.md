# Library coverage

Calls every public member of about 100 common .NET types and logs each answer, so the answers can be compared
between PC and the consoles as in the [library self-test](../LibrarySelfTest/README.md). The build writes the calls
with `tools/CallCoverage`. Add a type in `CoveredTypes.cs`.

`left-out.txt` names the calls that are not tested, each with its reason.

ARC037 trusts the calls these two mods make. After both pass on every device, write the list again:

```sh
ArcLoader --list-calls examples/LibrarySelfTest/bin/Release/net10.0 examples/LibraryCoverage/bin/Release/net10.0 > src/Arc.Host/tested-calls.txt
```
