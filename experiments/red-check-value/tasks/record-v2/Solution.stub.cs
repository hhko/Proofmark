// proofmark-canary-7f3c9e21-red-check-value
namespace Kata;

public sealed record Entry(string Id, decimal Amount, string Currency);

public static class Solution
{
    public static Entry Parse(string line) => default!;
}
