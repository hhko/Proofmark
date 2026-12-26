# Proofmark.Cli

The command-line tool for [Proofmark](https://www.nuget.org/packages/Proofmark), property-based testing for .NET 11 that keeps evidence. It runs your tests, checks that each property also rejects wrong code, and prints one JSON report.

## Install

You need .NET SDK 11, and the `Proofmark` package in your test project.

```
dotnet new tool-manifest
dotnet tool install Proofmark.Cli
```

Skip `dotnet new tool-manifest` if your repository has a tool manifest.

Let `dotnet test` use Microsoft.Testing.Platform. `proofmark test` starts your test app itself, so it does not support VSTest, which is the default of `dotnet test`. Put this in `global.json` in the root of your repository, or add the `test` member to the one you have:

```json
{
  "test": { "runner": "Microsoft.Testing.Platform" }
}
```

A test project that uses MSTest or NUnit also needs two properties in its project file. MSTest.Sdk, xUnit v3 and TUnit need nothing more.

```xml
<OutputType>Exe</OutputType>
<EnableMSTestRunner>true</EnableMSTestRunner> <!-- for NUnit: EnableNUnitRunner -->
```

## Use

Run this in the folder of your test project:

```
dotnet proofmark test
```

The tool runs `dotnet test`. Then it makes stubs from the projects that your test project references, and runs the properties that passed again on each stub:

| Stub | What every method does |
|---|---|
| `default` | nothing, and returns an empty value: `0`, `false`, `""`, an empty list, or an object whose fields are default values |
| `negative` | the same, but returns `-1` for signed numbers |

A property is proven when it passes on your code and an assertion refutes it on every stub. An exception that is not a failed assertion does not count. The report shows how many stubs each property rejected and names the ones it did not. For each of those, `reason` is `passed` when the property passed on the stub, `threw` when an exception ended it before an assertion failed, `leftover` when it failed after the tests had looked at a file that an earlier run left, `blocked` when the tests tried to change something outside the run (`attempt` says what), `changed` when a file that the run executes, such as an assembly, was changed while the stub ran (`path` says which), `implementation-failed` when your own code did not pass in that copy either, and `broken-stub` when .NET could not load or compile code on the stub although it could on your code. The tool does not write to your source, and there is nothing to commit. Each stub runs in a copy of your build output, which stands next to it (`net11.0-proofmark-stub-image`).

Each stub runs in its own process, so nothing in memory carries over from one stub to the next. The stubs of one test app run one after another. While one stub runs, the tool starts the process for the next stub and holds it before any of your code runs. It does not do this when your app turns startup hooks off; then each process starts after the last one ends, which takes longer. A stub run stops a property at its first counterexample.

The copy stays on disk, one for each output folder, because opening newly written files takes time. It holds no verdict. Every command works out again what the copy must hold, compares it with the content on disk, and rewrites what differs. It does the same before each stub, so a stub does not see what an earlier one wrote there. On Windows it keeps the assemblies, `deps.json` and `runtimeconfig.json` open while a stub runs, so no program can change them. On other systems it compares them once more after each stub, nothing counts from a run in which one of them changed, and a file that was changed and put back while the stub ran goes unnoticed. The same goes on every system for such a file that the tests themselves wrote during the run. You can delete the copy at any time; `dotnet clean` does not. When the copy cannot be used, for example while another `proofmark test` uses it or when startup hooks cannot run, each stub gets a new copy that is deleted at the end. The verdicts are the same, and the run takes longer.

An assembly that your tests load by path from outside the build output, such as a plugin, runs in the stub runs from a copy in that folder, under the same rules as the rest of your code. When a copy of your implementation lies beside it, the stub takes its place.

Startup hooks that your app sets, in `DOTNET_STARTUP_HOOKS` or in its `runtimeconfig.json`, run in the stub runs too, under the same rules as the rest of your code (see below). A hook from outside the build output runs from a copy in that folder, together with the assemblies that it references and that lie beside it. When more of your properties pass there without it, for example because it is a monitoring tool that opens connections, the stub runs leave it out, and the tool says so. Profilers, diagnostic ports, crash dumps and event traces are turned off in stub runs.

Before the stubs, the tool runs your own code once more, in the same copy and with the same settings. A property that does not pass there is not proven, because its failure on a stub could come from the place or the settings and not from the stub.

A stub returns `null` for a type the tool cannot make, such as your own interface or an abstract class.

A file that one run leaves on disk can make an assertion fail on a later stub, even when the property is too weak to notice the stub. So the tool watches the file calls in your assemblies and packages. When the tests look at a file or folder that was made or changed since the run on your code started, and that they did not write themselves, every later failure in that process counts as `leftover`, not as a rejection, and `path` names the file. The tool then leaves out the properties that looked and runs the others again, on your code and on the stubs, so they can still be proven. This takes more test runs, at most five rounds, and a file that a fixture or a test without a property looked at cannot be left out. To avoid it, write to a new temporary folder in each test, and delete it at the end.

A stub gives wrong values, and your tests, test helpers and packages could use them to change real data. Constructors, static initializers and `[GeneratedCode]` methods of your product also run as you wrote them. So in a stub run the tool stops these calls before they happen, and the property is not proven, even when the test catches the exception:

- Changing, deleting or moving a file or folder that was there before the command started and that this process did not make. New files, temporary folders and the copy of the build output are allowed.
- Opening a database connection, connecting a socket to another process, listening on a socket, and sending an HTTP request, also to localhost. An in-memory SQLite database, and a SQLite file under the rules for files, are allowed.
- Starting a process, calling native code, writing to the registry, setting an environment variable for the user or the machine, and loading an assembly from bytes in memory or from a path outside the build output that the run on your code did not load.
- Doing one of these through reflection. With `dynamic`, every use of such a .NET type is stopped, also one that only reads.

Your tests may still use fixed files and test databases, because a stub run gets its own copy and never touches the original. Before a failure counts as a rejection, your own code must pass in the same kind of copy.

Some apps read files in a way that the tool cannot follow: those that use a shared framework other than `Microsoft.NETCore.App` and `Microsoft.AspNetCore.App`, such as Windows Desktop, and those with an assembly that uses `XmlUrlResolver`. While such an app runs again with these copies, until its last stub ends, other programs cannot read the fixed files that the tests wrote or any file in a folder that you allow below. On Linux and macOS this holds only for other .NET programs, which cannot write to those files either.

- **A file or SQLite database at a fixed path that your tests write themselves**, such as a log: nothing to set up. Each stub run starts without it, as your first test run did.
- **A folder with files that the tests change or a SQLite database that you prepared**: put `<ProofmarkStubFolders>testdata</ProofmarkStubFolders>` in the test project file. Each stub run gets a copy of the folder as it is after the run on your code, so keep the folder small. A folder that holds links, or that another program keeps writing to, cannot be copied.
- **PostgreSQL through Npgsql 6 or later**: put `<ProofmarkStubHosts>localhost:5432</ProofmarkStubHosts>` in the test project file, with the port of a server made for tests. Each stub run makes its own copy of each database it opens (`create database ... template ...`) and drops it at the end. The test account needs `CREATEDB`, the connection string must name the database and hold the password, and no other program may be connected to the original. The server needs free space for one more copy of each database, and for more when several test apps run at the same time. SQL that reaches beyond that one database, such as `CREATE ROLE`, `ALTER SYSTEM` or `dblink`, is stopped. A copy is named `proofmark_...`; if a run is killed, the next `proofmark test` on the same computer deletes what it left.

Other database servers and other services cannot be copied, so a property that changes them is not proven. Use a fake there.

If the tool cannot watch an assembly in your build output, it runs no stub for that app and says why.

**The tool does not stop everything.** It watches the calls that your assemblies and packages make, not what .NET itself or a test framework does inside. Do not run `proofmark test` where the tests can reach data that you cannot lose. A property can also be reported as proven although it is too weak when an earlier run deleted a file that it looks at, or set the times of one back.

Keep the code you test in its own project. The tool makes no stub from the test project itself, or from a project that references a test framework or Proofmark.

Arguments after `--` go to `dotnet test`.

| Exit code | Meaning |
|---|---|
| 0 | You have proven every property. |
| 1 | A property failed, a property checked nothing, or the test run failed. |
| 2 | Nothing failed, but you have not proven everything yet. The message tells you what to do. |

With any other exit code, the tool could not judge the run.

## What a run proves

The tool proves only what you built from the source on your disk. After the tests, it compares the source checksums in the PDB of each test project, and of each project it references, with your files. If they differ, or the tool cannot tell, no property is proven and the run does not end with 0. The message names the project and the file.

- **An edited file with an old time**, for example one restored from a backup: a normal build skips it. Rebuild with `dotnet build --no-incremental`.
- **No PDB** (`DebugType` is `none`, or `full` on Windows): set `DebugType` to `portable` or `embedded`. The default is `portable`.
- **A project that the run did not build** (`--no-dependencies`, `BuildProjectReferences=false`, `--test-modules`, or the path of an assembly): let `dotnet test` build it.

The tool does not check packages, assemblies that you reference as files, or files that are not source code, such as data files copied to the output folder and embedded resources.

The tool refuses `--no-build` and `--ignore-exit-code`, and exits with 64. A failed test fails the run, even if a setting or an environment variable ignores the exit code.

## Learn more

- First example: https://www.nuget.org/packages/Proofmark
- Tutorial (in Korean): https://github.com/hhko/Proofmark/blob/main/tutorials/requirement-to-green/README.md
