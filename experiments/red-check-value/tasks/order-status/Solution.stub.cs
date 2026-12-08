// proofmark-canary-7f3c9e21-red-check-value
namespace Kata;

public enum Status { Created, Paid, Shipped, Delivered, Cancelled }

public enum Event { Pay, Ship, Deliver, Cancel }

public static class Solution
{
    public static Status Next(Status status, Event e) => default;
}
