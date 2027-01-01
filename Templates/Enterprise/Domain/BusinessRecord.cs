namespace Domain;

public sealed class BusinessRecord
{
    public long Id { get; private set; }
    public long Revision { get; private set; }
    public string Module { get; private set; } = "";
    public string Scope { get; private set; } = "";
    public string Account { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Category { get; private set; } = "";
    public long PriceCents { get; private set; }
    public bool Active { get; private set; }

    private BusinessRecord() { }

    public static BusinessRecord Create(string module, string scope, string account)
        => new() { Module = module, Scope = scope, Account = account, Id = Random.Shared.NextInt64(1, long.MaxValue) };

    public void Change(string name, string category, decimal price, bool active)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 ||
            string.IsNullOrWhiteSpace(category) || category.Length > 60 ||
            price is < 0 or > 1000000 || decimal.Round(price, 2) != price)
            throw new ArgumentException("Invalid record fields.");

        Name = name.Trim();
        Category = category.Trim();
        PriceCents = (long)(price * 100);
        Active = active;
        Revision++;
    }
}
