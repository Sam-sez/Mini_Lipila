using FastEndpoints;

namespace MiniLipila.Modules.Customers;

public class CustomersGroup : Group
{
    public CustomersGroup() => Configure("merchants", ep => ep.Tags("Customers"));
}
