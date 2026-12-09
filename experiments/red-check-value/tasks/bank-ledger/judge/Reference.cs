// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public sealed class Ledger
{
    sealed class Account
    {
        public long Balance;
        public long Limit;
        public bool Closed;
    }

    readonly Dictionary<string, Account> _accounts = [];

    public void Open(string id, long overdraftLimit)
    {
        if (overdraftLimit < 0) throw new ArgumentOutOfRangeException(nameof(overdraftLimit));
        if (_accounts.ContainsKey(id)) throw new InvalidOperationException("exists");
        _accounts[id] = new Account { Limit = overdraftLimit };
    }

    public void Deposit(string id, long amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        OpenAccount(id).Balance += amount;
    }

    public bool Withdraw(string id, long amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        var a = OpenAccount(id);
        if (a.Balance - amount < -a.Limit) return false;
        a.Balance -= amount;
        return true;
    }

    public bool Transfer(string from, string to, long amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (from == to) throw new ArgumentException("same account");
        var source = Find(from);
        var target = Find(to);
        if (source.Closed || target.Closed) throw new InvalidOperationException("closed");
        if (source.Balance - amount < -source.Limit) return false;
        source.Balance -= amount;
        target.Balance += amount;
        return true;
    }

    public void Close(string id)
    {
        var a = OpenAccount(id);
        if (a.Balance != 0) throw new InvalidOperationException("balance is not zero");
        a.Closed = true;
    }

    public long Balance(string id) => Find(id).Balance;

    Account Find(string id) => _accounts.TryGetValue(id, out var a) ? a : throw new KeyNotFoundException(id);

    Account OpenAccount(string id)
    {
        var a = Find(id);
        if (a.Closed) throw new InvalidOperationException("closed");
        return a;
    }
}
