using System.Globalization;
using System.Text.Json;

namespace Proofmark.Cli.Tests;

/// <summary>손으로 만든 틀린 코드의 결과(<see cref="FreshVerdict"/>)를 리포트에 넣고, 나온 항목을 읽는다. 프로세스는 띄우지 않는다.</summary>
internal static class HandMade
{
    /// <summary>엔진 stub을 하나도 거부하지 못한 property에만 더 돌리는 틀린 코드의 이름(#368). 리포트에 나오는 약속이라 글자로 적는다.</summary>
    public const string Scrambled = "scrambled";

    /// <summary>
    /// 엔진 stub 둘에서 낸 결과: 글자 d가 있으면 default를, n이 있으면 negative를 단언으로 거부했고, 없는 것에서는 통과했다.
    /// s나 p가 있으면 scrambled도 돌렸다: s는 단언으로 거부했고 p는 통과했다. 둘 다 없으면 돌리지 않았다.
    /// </summary>
    public static FreshVerdict Rejects(string id, string which) =>
        new(id, null, "", [which.Contains('d') ? Refuted(EngineStubs.Default) : Passed(EngineStubs.Default), which.Contains('n') ? Refuted(EngineStubs.Negative) : Passed(EngineStubs.Negative)])
        {
            More = which.Contains('s') ? [Refuted(Scrambled)] : which.Contains('p') ? [Passed(Scrambled)] : [],
        };

    /// <summary>틀린 코드로 물어보지 못한 property.</summary>
    public static FreshVerdict NotTried(string id, Unasked why, string text) => new(id, why, text, []);

    public static StubResult Refuted(string stub) => new(stub, null, "");

    public static StubResult Passed(string stub) => new(stub, Unrejected.Passed, "passed");

    /// <summary>결과 폴더에 있는 이번 세션의 결과를 <paramref name="judged"/>와 함께 proofmark test처럼 판정한다. 세션을 닫지 않으므로 여러 번 불러도 같은 것을 판정한다.</summary>
    public static CliRun Decide(string results, IReadOnlyList<JudgedBuild> judged, bool proves = true, string? project = null, bool record = false)
    {
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(CultureInfo.InvariantCulture);
        var exitCode = Report.Run(new(results, project, record, Retrofit: false, Gates: true, Harness.SessionOf(results), proves, Rejudged: false, judged), stdout, stderr);
        return new(exitCode, stdout.ToString(), stderr.ToString());
    }

    // ---- 항목 읽기 ----

    /// <summary>거부한 stub의 수와 전체 수.</summary>
    public static (int Rejected, int Total) StubsOf(JsonElement entry)
    {
        Assert.IsTrue(entry.TryGetProperty("stubs", out var stubs), "The entry does not count its stubs: " + entry);
        return (stubs.GetProperty("rejected").GetInt32(), stubs.GetProperty("total").GetInt32());
    }

    /// <summary>거부하지 못한 stub마다 이름, 까닭의 이름, 까닭의 글. 필드가 없으면 비었다.</summary>
    public static (string Stub, string Reason, string Detail)[] NotRejectedOf(JsonElement entry) => entry.TryGetProperty("notRejected", out var list)
        ? [.. list.EnumerateArray().Select(one => (one.GetProperty("stub").GetString()!, one.GetProperty("reason").GetString()!, one.GetProperty("detail").GetString()!))]
        : [];

    /// <summary>틀린 코드로 돌리지 않은 까닭. 필드가 없으면 null이다.</summary>
    public static (string Reason, string Detail)? NotTriedOf(JsonElement entry) => entry.TryGetProperty("notTried", out var why)
        ? (why.GetProperty("reason").GetString()!, why.GetProperty("detail").GetString()!)
        : null;

    /// <summary>이 property가 직접 불렀고 이번 실행에서 빈 값만 돌려준 제품 메서드의 이름. 필드가 없으면 비었다.</summary>
    public static string[] AlwaysBlankOf(JsonElement entry) => entry.TryGetProperty("alwaysBlank", out var names) ? [.. names.EnumerateArray().Select(n => n.GetString()!)] : [];
}
