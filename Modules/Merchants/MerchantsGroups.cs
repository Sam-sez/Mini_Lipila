using FastEndpoints;

namespace MiniLipila.Modules.Merchants;

// Swagger groups: the merchants area is busy, so it is split into three
// logical tags that all share the /merchants route prefix.

public class MerchantsGroup : Group
{
    public MerchantsGroup() => Configure("merchants", ep => ep.Tags("Merchants"));
}

public class MerchantUsersGroup : Group
{
    public MerchantUsersGroup() => Configure("merchants", ep => ep.Tags("Merchant Users"));
}

public class WalletsGroup : Group
{
    public WalletsGroup() => Configure("merchants", ep => ep.Tags("Wallets"));
}
