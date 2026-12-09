// proofmark-canary-7f3c9e21-red-check-value
namespace Kata;

public sealed class RateLimiter
{
    public RateLimiter(int limit, long windowMs) { }

    public bool Allow(string key, long nowMs) => default;
}
