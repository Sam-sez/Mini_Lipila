using FastEndpoints;

namespace MiniLipila.Modules.Transactions.Collections;

public class CollectionsGroup : Group
{
    public CollectionsGroup() => Configure("collection", ep => ep.Tags("Collections"));
}
