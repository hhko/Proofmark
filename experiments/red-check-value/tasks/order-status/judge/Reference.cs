// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public enum Status { Created, Paid, Shipped, Delivered, Cancelled }

public enum Event { Pay, Ship, Deliver, Cancel }

public static class Solution
{
    public static Status Next(Status status, Event e)
        => (status, e) switch
        {
            (Status.Created, Event.Pay) => Status.Paid,
            (Status.Paid, Event.Ship) => Status.Shipped,
            (Status.Shipped, Event.Deliver) => Status.Delivered,
            (Status.Created or Status.Paid, Event.Cancel) => Status.Cancelled,
            _ => throw new InvalidOperationException($"{status} + {e}"),
        };
}
