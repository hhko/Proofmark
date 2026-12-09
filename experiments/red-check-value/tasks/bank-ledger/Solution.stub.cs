// proofmark-canary-7f3c9e21-red-check-value
namespace Kata;

public sealed class Ledger
{
    public void Open(string id, long overdraftLimit) { }

    public void Deposit(string id, long amount) { }

    public bool Withdraw(string id, long amount) => default;

    public bool Transfer(string from, string to, long amount) => default;

    public void Close(string id) { }

    public long Balance(string id) => default;
}
