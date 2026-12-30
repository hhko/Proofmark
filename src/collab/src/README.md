# Proofmark.Cli

The command-line tool for [Proofmark](https://www.nuget.org/packages/Proofmark), property-based testing for .NET 11 that keeps evidence. It runs your tests, judges that run and prints one JSON report.

## Install

You need .NET SDK 11, and the `Proofmark` package in your test project.

```
dotnet new tool-manifest
dotnet tool install Proofmark.Cli
```

Skip `dotnet new tool-manifest` if your repository has a tool manifest.

## Use

Run both commands in the folder of your test project.

1. Run this on a stub, before you implement the code. The tool records each property that an assertion refuted, if the same values fail again when it repeats them:

   ```
   dotnet proofmark test --record
   ```

2. Implement the code, then run the tests again. The tool reports a recorded property that passes now as proven:

   ```
   dotnet proofmark test
   ```

Arguments after `--` go to `dotnet test`.

| Exit code | Meaning |
|---|---|
| 0 | You have proven every property. |
| 1 | A property failed, the tool rejected a property that checked nothing, or the test run failed. |
| 2 | Nothing failed, but you have not proven everything yet. The message tells you what to do. |

With any other exit code, the tool could not judge the run.

## What a run proves

The tool proves only what you built from the source on your disk. After the tests, it compares the source checksums in the PDB of each test project, and of each project it references, with your files. If they differ, or the tool cannot tell, no property is proven and the run does not end with 0. The message names the project and the file.

- **An edited file with an old time**, for example one restored from a backup: a normal build skips it. Rebuild with `dotnet build --no-incremental`.
- **No PDB** (`DebugType` is `none`, or `full` on Windows): set `DebugType` to `portable` or `embedded`. The default is `portable`.
- **A project that the run did not build** (`--no-dependencies`, `BuildProjectReferences=false`, `--test-modules`, or the path of an assembly): let `dotnet test` build it.

The tool does not check packages, assemblies that you reference as files, or files that are not source code, such as data files copied to the output folder and embedded resources.

A property can use code that another source generator writes, such as a `[GeneratedRegex]` method or a `JsonSerializerContext`. The report lists those members in `generated`. When you update that generator, the code can change while your source stays the same, and the property can then check something else. The tool does not notice this. After such an update, read the listed properties again. The list is not complete: it leaves out generated code that runs without being named, such as an operator or a conversion, and code that a build tool such as gRPC writes to `obj/`.

Declare the type of a variable that takes its value from generated code (`Order? back = …`, not `var back = …`). Otherwise an unrelated change in the test project can make the recorded failure outdated.

The tool refuses `--no-build` and `--ignore-exit-code`, and exits with 64. A failed test fails the run, even if a setting or an environment variable ignores the exit code.

## Learn more

- First example: https://www.nuget.org/packages/Proofmark
- Tutorial (in Korean): https://github.com/hhko/Proofmark/blob/main/tutorials/requirement-to-green/README.md
