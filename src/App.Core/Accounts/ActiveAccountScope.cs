namespace App.Core.Accounts;

public interface IActiveAccountScope
{
    long? AccountId { get; }
    void Select(long? accountId);
}

public sealed class ActiveAccountScope : IActiveAccountScope
{
    public long? AccountId { get; private set; }

    public void Select(long? accountId) => AccountId = accountId;
}
