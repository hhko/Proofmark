# Proofmark

Property-based testing for .NET 11 that keeps evidence. Proofmark calls a property proven only when it failed on a wrong implementation first and passes on yours now.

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

You need no adapter for your test framework. We checked MSTest 4.5, xUnit v3 4.0, NUnit 4.6 and TUnit 1.90. The example uses MSTest.

## Prove your first property

1. Write a stub that returns a wrong value. Put it in your product project, and reference that project from the test project. If you put the stub in the test project, the failure you record in step 3 becomes outdated once you implement the code.

   ```csharp
   public static class Cart
   {
       public static int Total(IEnumerable<int> prices) => 0;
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

3. Go to the test project folder, run the tests and record the failure. You see a small counterexample, and the command exits with 1.

   ```
   cd tests/Shop.Tests
   dotnet proofmark test --record
   ```

4. Implement the code: `=> prices.Sum();`. Run the tests again. Proofmark now reports the property as proven. The command exits with 0 once you have proven every property in the project.

   ```
   dotnet proofmark test
   ```

Commit the record in `tests/Shop.Tests/.proofmark` with your tests. Without it, your CI reports the property as not proven.

## Use other source generators

The body of a property can use code that another source generator writes, such as a `[GeneratedRegex]` method or a `JsonSerializerContext`. The report lists those members in `generated`, because an update of that generator can change what the property checks.

Source generators cannot see each other's output. Write the method, its `Prop.Check` call, its attributes and their values in your own source. If Proofmark cannot register a property because another generator writes one of them, the build stops with error PMG013, which names the property. TUnit also finds tests with a source generator, so it silently skips a `[Test]` method that another generator writes.

## Learn more

- Tutorial (in Korean): https://github.com/hhko/Proofmark/blob/main/tutorials/requirement-to-green/README.md
- Release notes and known limitations: https://github.com/hhko/Proofmark/tree/main/releases
- For coding agents: `llms.txt` in this package summarizes the API.
