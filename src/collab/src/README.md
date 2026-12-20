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

## Learn more

- First example: https://www.nuget.org/packages/Proofmark
- Tutorial (in Korean): https://github.com/hhko/Proofmark/blob/main/tutorials/requirement-to-green/README.md
