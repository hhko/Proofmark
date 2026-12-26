# Proofmark

Property-based testing for .NET 11 that keeps evidence. Proofmark calls a property proven only when it passes on your code and fails on wrong code that Proofmark makes from it.

From one seed you get the same inputs, counterexample and verdict on the platforms we check: Windows x64, Linux x64 and arm64, and macOS arm64. Your code and your property must be deterministic too. Code that reads the clock is not.

We do not guarantee the same verdict when your code or property uses floating-point math (`float`, `double`). `Math.Sin`, `Math.Pow` and similar functions can return different results on another operating system or processor, and we have not measured basic arithmetic yet. Compare such results with a tolerance, like the `delta` of MSTest's `Assert.AreEqual`. A result at the edge of the tolerance can still change the verdict.

## Install

You need .NET SDK 11. Run these commands in your repository, with your test project in place of `tests/Shop.Tests`.

```
dotnet add tests/Shop.Tests package Proofmark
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

You need no adapter for your test framework. We checked MSTest 4.5, xUnit v3 4.0, NUnit 4.6 and TUnit 1.90. The example uses MSTest.

## Prove your first property

1. Put your code in a product project, and reference that project from the test project. Proofmark makes the wrong code from the projects you reference, so it cannot prove code that is in the test project.

   ```csharp
   public static class Cart
   {
       public static int Total(IEnumerable<int> prices) => prices.Sum();
   }
   ```

2. Write a property in the test project. `Draw` picks the values. Your assertion must hold for all of them.

   ```csharp
   using Proofmark;

   [TestClass]
   public sealed class CartTests
   {
       [TestMethod, Proposition]
       public void Adding_an_item_adds_its_price() => Prop.Check(d =>
       {
           var prices = d.Draw(Gen.List(Gen.Int(1, 1000)));
           var price = d.Draw(Gen.Int(1, 1000));

           Assert.AreEqual(Cart.Total(prices) + price, Cart.Total([.. prices, price]));
       });
   }
   ```

3. Go to the test project folder and run the tests:

   ```
   cd tests/Shop.Tests
   dotnet proofmark test
   ```

The command runs your tests. Then it empties the methods of your product project in a temporary copy, so that they return default values or `-1`, and runs the property again. The property fails there, so Proofmark reports it as proven. The command exits with 0 once you have proven every property in the project.

A property that passes on the emptied code is not proven, and the report names it. Try `Assert.IsGreaterThanOrEqualTo(0, Cart.Total(prices))`: a total that is always 0 passes too.

## What proven does not tell you

Proven means that the property holds on your code for the inputs tried, and that it rejects the emptied code. It does not tell you that the property says what your requirement says, that it would catch every bug, or that you wrote it before the code. Proofmark does not notice yet when someone loosens a property that was proven before.

## Learn more

- Tutorial (in Korean): https://github.com/hhko/Proofmark/blob/main/tutorials/requirement-to-green/README.md
- Release notes and known limitations: https://github.com/hhko/Proofmark/tree/main/releases
- For coding agents: `llms.txt` in this package summarizes the API.
