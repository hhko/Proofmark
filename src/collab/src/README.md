# Proofmark.Cli

The command-line tool for [Proofmark](https://www.nuget.org/packages/Proofmark), property-based testing for .NET 11 that keeps evidence. It runs your tests, checks that each property also rejects wrong code, and prints one JSON report.

## Install

You need .NET SDK 11, and the `Proofmark` package in your test project.

```
dotnet new tool-manifest
dotnet tool install Proofmark.Cli
```

Skip `dotnet new tool-manifest` if your repository has a tool manifest.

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

A property is proven when it passes on your code and an assertion refutes it on every stub. An exception that is not a failed assertion does not count. The report shows how many stubs each property rejected and names the ones it did not. For each of those, `reason` is `passed` when the property passed on the stub, and `threw` when an exception ended it before an assertion failed. The tool does not change your source or your build output, and there is nothing to commit.

The stubs of one test app run one after another in one more test host. Your test code is loaded again for each stub, so your static fields start fresh. The tool starts a host for each stub when it cannot keep stubs apart in one process: with VSTest or NUnit, or when your code uses state that a whole process shares, such as sockets or `AppContext.SetData`. A stub run stops a property at its first counterexample.

A stub returns `null` for a type the tool cannot make, such as your own interface or an abstract class.

Keep the code you test in its own project. The tool makes no stub from the test project itself, or from a project that references a test framework or Proofmark.

Arguments after `--` go to `dotnet test`.

| Exit code | Meaning |
|---|---|
| 0 | You have proven every property. |
| 1 | A property failed, a property checked nothing, or the test run failed. |
| 2 | Nothing failed, but you have not proven everything yet. The message tells you what to do. |

With any other exit code, the tool could not judge the run.

## Learn more

- First example: https://www.nuget.org/packages/Proofmark
- Tutorial (in Korean): https://github.com/hhko/Proofmark/blob/main/tutorials/requirement-to-green/README.md
