using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 우리가 잘못 만든 틀린 코드(#237의 셋째 조건). 돌지 못하는 본문이 낸 예외는 답이 틀린 것이 아니므로, 본문이나 테스트 도구가 그것을 단언의 실패로 바꿔도 거부가 아니다.
/// 여기서만 틀린 코드를 넣어 준다(<see cref="ClosedApp.WrongCode"/>). 하나는 IL이 깨졌고, 둘은 없는 형식과 없는 메서드를 부른다. 셋 다 Numbers의 메서드만 깨졌고 Store는 제대로 만든 default stub이다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>까닭은 단언이 아닌 실패(<see cref="Unrejected.NotByAssertion"/>, 리포트의 threw)이고, 글에 예외의 이름이 있다. 이름을 새로 짓지 않는다.</item>
/// <item>돌지 못한 본문도 부른 것이다: 제품을 부르지 않았다(not-called)고 하지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunBrokenCodeTests
{
    /// <summary>참이면 셋 모두를 단언으로 거부한다.</summary>
    static readonly Dictionary<string, (string Members, bool IsRejected)> Rows = new(StringComparer.Ordinal)
    {
        ["lets it through"] = (Check("Assert.AreEqual(x + x, Numbers.Twice(x));"), false),
        ["turns it into an assertion"] = (Check("int answer; try { answer = Numbers.Twice(x); } catch (Exception) { answer = -1; } Assert.AreEqual(x + x, answer);"), false),
        // 흔한 모양이다. 테스트 도구가 "다른 예외가 났다"는 단언의 실패로 바꾼다.
        ["expects another exception"] = (Check("Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Numbers.Positive(-x));"), false),
        ["calls what was made well"] = (Check("Assert.AreEqual(x + x, Store.Words.Double(x));"), true),
        // 틀린 코드가 낸 것이 아니다. 원래 코드에서도 난다.
        ["meets the same exception elsewhere"] = (Check("try { Activator.CreateInstance<string>(); } catch (MissingMethodException) { } Assert.AreEqual(x + x, Store.Words.Double(x));"), true),
    };

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() =>
    {
        using var app = Of(Rows.Select(static r => (r.Key, r.Value.Members)));
        var made = app.With();
        var good = EngineStubs.Of([.. made.Products.Select(product => File.ReadAllBytes(Path.Combine(made.Folder, product)))])[0];
        return FreshApp.Judge(made with
        {
            WrongCode =
            [
                Broken(nameof(InvalidProgramException), Scrambled(good.Assemblies[0].Image)),
                Broken(nameof(TypeLoadException), Compiled("public static class Gone { public static int Answer(int x) => x; }"), Extra("")),
                Broken(nameof(MissingMethodException), Compiled("public static class Gone { public static int Answer(int x) => x; }"), Extra("public static class Gone { }")),
            ],
        }, app.Temporary);

        EngineStub Broken(string name, byte[] shop, params StubbedAssembly[] more) => new(name, [new("Shop", shop), good.Assemblies[1], .. more]);

        // 있던 것에 맞춰 컴파일하고, 놓을 때는 그것이 없는 것을 놓는다.
        static byte[] Compiled(string extra) => TestApps.Compile("Shop", TestApps.Shop
            .Replace("=> x * 2;", "=> Extra.Gone.Answer(x);", StringComparison.Ordinal)
            .Replace("=> x > 0 ? x : throw new ArgumentOutOfRangeException(nameof(x));", "=> Extra.Gone.Answer(x);", StringComparison.Ordinal), [Extra(extra).Image]);

        static StubbedAssembly Extra(string code) => new("Extra", TestApps.Compile("Extra", "namespace Extra;\n" + code));
    });

    public static IEnumerable<string> Names => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void An_exception_of_broken_wrong_code_is_no_rejection(string id)
    {
        var one = Verdicts.Value.Single(v => v.Id == id);
        Assert.IsNull(one.Why, Shown([one]));
        Assert.HasCount(3, one.Stubs);
        foreach (var stub in one.Stubs)
        {
            Assert.AreEqual(Rows[id].IsRejected ? null : Unrejected.NotByAssertion, stub.Why, Shown([one]));
            Assert.IsTrue(stub.WrongCodeRan, "It called the product.");
            if (!Rows[id].IsRejected) Assert.Contains(stub.Stub, stub.Text, "The reason names the exception.");
        }
    }

    /// <summary>Numbers의 두 메서드를 런타임이 받아들이지 않는 IL로 바꾼 것: 빈 스택에서 더한다.</summary>
    static byte[] Scrambled(byte[] image)
    {
        byte[] broken = [.. image];
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        var reader = pe.GetMetadataReader();
        foreach (var method in reader.MethodDefinitions.Select(reader.GetMethodDefinition).Where(m => reader.GetString(m.Name) is "Twice" or "Positive"))
        {
            var section = pe.PEHeaders.SectionHeaders[pe.PEHeaders.GetContainingSectionIndex(method.RelativeVirtualAddress)];
            var at = method.RelativeVirtualAddress - section.VirtualAddress + section.PointerToRawData;
            // 본문의 머리는 작은 것이 한 바이트, 큰 것이 열두 바이트다.
            broken[at + ((image[at] & 3) == 2 ? 1 : 12)] = (byte)ILOpCode.Add;
        }

        return broken;
    }
}
