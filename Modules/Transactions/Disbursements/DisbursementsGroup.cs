using FastEndpoints;

namespace MiniLipila.Modules.Transactions.Disbursements;

public class DisbursementsGroup : Group
{
    public DisbursementsGroup() => Configure("disbursements", ep => ep.Tags("Disbursements"));
}
