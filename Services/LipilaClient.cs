using Flurl;
using Flurl.Http;
using Microsoft.Extensions.Options;
using MiniLipila.Models;
using MiniLipila.Models.Lipila;

namespace MiniLipila.Services;

// The only class that talks HTTP to Lipila.
// Endpoints and the settlement job call this, so the API key, headers,
// timeouts and error classification live in exactly one place.

// How one call to Lipila ended up:
//   Ok          - Lipila answered, see the payload
//   Rejected    - Lipila clearly refused (HTTP 4xx/5xx with a reason)
//   NoRecord    - Lipila has no record of this payment yet (404 on status checks)
//   Unavailable - Lipila could not be asked (network error, no clear answer)
public enum LipilaCallOutcome
{
    Ok,
    Rejected,
    NoRecord,
    Unavailable
}

// Result of asking Lipila to start a collection or disbursement.
public sealed record LipilaRequestResult(
    LipilaCallOutcome Outcome,
    string Message = "",
    int? StatusCode = null,
    string? Reason = null)
{
    public static LipilaRequestResult Ok(string message) => new(LipilaCallOutcome.Ok, message);
    public static LipilaRequestResult Rejected(int status, string reason) =>
        new(LipilaCallOutcome.Rejected, StatusCode: status, Reason: reason);
    public static LipilaRequestResult Unavailable(int? status) =>
        new(LipilaCallOutcome.Unavailable, StatusCode: status);
}

// Result of asking Lipila what happened to a payment.
public sealed record LipilaStatusResult(
    LipilaCallOutcome Outcome,
    PaymentStatus Status = PaymentStatus.Pending,
    string RawStatus = "",
    string Message = "")
{
    public static LipilaStatusResult Ok(PaymentStatus status, string raw, string message) =>
        new(LipilaCallOutcome.Ok, status, raw, message);
    public static LipilaStatusResult NoRecord() => new(LipilaCallOutcome.NoRecord);
    public static LipilaStatusResult Unavailable() => new(LipilaCallOutcome.Unavailable);
}

public class LipilaClient(
    IConfiguration config,
    IOptions<LipilaSettings> lipila,
    ILogger<LipilaClient> logger)
{
    private static readonly TimeSpan KycTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(20);

    private string ApiKey =>
        config["Lipila:ApiKey"]
        ?? throw new InvalidOperationException("Lipila:ApiKey is not set");

    private string Url(string path) => $"{lipila.Value.BaseUrl}{path}";

    // Show "260***61624" in logs instead of the full number.
    private static string Masked(string phone)
        => phone.Length <= 7 ? "****"
           : $"{phone[..3]}***{phone[^4..]}";

    // ---------- KYC: who owns this phone number? ----------

    public async Task<KycResult> LookupCustomerAsync(string phone, CancellationToken ct)
    {
        try
        {
            var kyc = await Url($"{lipila.Value.KycPath}/{phone}")
                .WithHeader("x-api-key", ApiKey)
                .WithTimeout(KycTimeout)
                .GetJsonAsync<LipilaKycResponse>(cancellationToken: ct);

            var name = $"{kyc.FirstName} {kyc.LastName}".Trim();

            // Lipila gave no name: still a valid number, so save "Unknown"
            return new KycResult(KycStatus.Found, name.Length > 0 ? name : "Unknown");
        }
        catch (FlurlHttpException ex) when (ex.StatusCode is 400 or 404)
        {
            // Lipila answers 400 ("Failed to fetch KYC") for a number it does not know.
            var body = await ex.GetResponseStringAsync();
            logger.LogInformation(
                "[KYC] Not found for {Phone} (status {Status}): {Body}",
                Masked(phone), ex.StatusCode, body);
            return new KycResult(KycStatus.NotFound);
        }
        catch (FlurlHttpException ex)
        {
            // do not pass ex: its message contains the URL, which contains the phone number
            logger.LogWarning(
                "[KYC] Lookup failed for {Phone} (status {Status}, {ErrorType})",
                Masked(phone), ex.StatusCode, ex.GetType().Name);
            return new KycResult(KycStatus.Unavailable);
        }
    }

    // ---------- Initiate: ask the customer's phone for money ----------

    public async Task<LipilaRequestResult> RequestCollectionAsync(
        Payment payment, string customerEmail, CancellationToken ct)
    {
        try
        {
            var result = await Url(lipila.Value.CollectionPath)
                .WithHeader("x-api-key", ApiKey)
                .WithTimeout(CallTimeout)
                .PostJsonAsync(new PaymentRequest
                {
                    ReferenceId = payment.Id.ToString(),
                    Amount = payment.Amount,
                    Narration = payment.Narration,
                    AccountNumber = payment.AccountNumber,
                    Currency = "ZMW",
                    Email = customerEmail,
                }, HttpCompletionOption.ResponseContentRead, ct)
                .ReceiveJson<LipilaPaymentResponse>();

            return LipilaRequestResult.Ok(result.Message);
        }
        catch (FlurlHttpException ex)
        {
            return await ClassifyAsync(ex, "collection", payment, ct);
        }
    }

    // ---------- Initiate: send money out of a wallet ----------

    public async Task<LipilaRequestResult> RequestDisbursementAsync(
        Payment payment, CancellationToken ct)
    {
        try
        {
            var result = await Url(lipila.Value.DisbursementPath)
                .WithHeader("x-api-key", ApiKey)
                .WithHeader("callbackUrl", lipila.Value.CallbackUrl)
                .WithHeader("accept", "application/json")
                .WithTimeout(CallTimeout)
                .PostJsonAsync(new
                {
                    referenceId = payment.Id.ToString(),
                    amount = payment.Amount,
                    narration = payment.Narration,
                    accountNumber = payment.AccountNumber,
                    currency = "ZMW",
                    referenceData = "string"
                }, HttpCompletionOption.ResponseContentRead, ct)
                .ReceiveJson<LipilaPaymentResponse>();

            return LipilaRequestResult.Ok(result.Message);
        }
        catch (FlurlHttpException ex)
        {
            return await ClassifyAsync(ex, "disbursement", payment, ct);
        }
    }

    // ---------- Reconcile: what did Lipila decide? ----------

    public async Task<LipilaStatusResult> CheckStatusAsync(Payment payment, CancellationToken ct)
    {
        var path = payment.Type == PaymentType.Collection
            ? lipila.Value.CollectionStatusPath
            : lipila.Value.DisbursementStatusPath;

        try
        {
            var result = await Url(path)
                .SetQueryParam("referenceId", payment.Id.ToString())
                .WithHeader("x-api-key", ApiKey)
                .WithTimeout(CallTimeout)
                .GetJsonAsync<LipilaPaymentResponse>(cancellationToken: ct);

            var status = result.Status switch
            {
                "Successful" => PaymentStatus.Successful,
                "Failed" => PaymentStatus.Failed,
                _ => PaymentStatus.Pending
            };

            return LipilaStatusResult.Ok(status, result.Status, result.Message);
        }
        catch (FlurlHttpException ex) when (ex.StatusCode == 404)
        {
            logger.LogInformation(
                "[{Type}] Lipila has no record of payment {PaymentId} yet (404), leaving Pending",
                payment.Type, payment.Id);
            return LipilaStatusResult.NoRecord();
        }
        catch (FlurlHttpException ex)
        {
            // no clear answer: the payment stays Pending and the next check decides
            logger.LogWarning(
                "[{Type}] Status check failed for payment {PaymentId} (status {Status})",
                payment.Type, payment.Id, ex.StatusCode);
            return LipilaStatusResult.Unavailable();
        }
    }

    // ---------- helpers ----------

    // A clear HTTP 4xx/5xx answer is a rejection. Anything else means I
    // do not know what happened, so the payment must stay Pending.
    private async Task<LipilaRequestResult> ClassifyAsync(
        FlurlHttpException ex, string kind, Payment payment, CancellationToken ct)
    {
        if (ex.StatusCode is >= 400)
        {
            var reason = await ex.GetResponseStringAsync();
            logger.LogError(
                "[{Kind}] Lipila rejected payment {PaymentId} (status {Status}): {Reason}",
                kind, payment.Id, ex.StatusCode, reason);
            return LipilaRequestResult.Rejected(ex.StatusCode!.Value, reason ?? "");
        }

        logger.LogWarning(
            "[{Kind}] Lipila gave no clear answer for payment {PaymentId} (status {Status}), left Pending",
            kind, payment.Id, ex.StatusCode);
        return LipilaRequestResult.Unavailable(ex.StatusCode);
    }
}
