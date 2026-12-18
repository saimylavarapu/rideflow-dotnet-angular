using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RideFlow.Api.Services;

public sealed record RazorpayCreatedOrder(
    string Mode,
    string KeyId,
    string OrderId,
    long AmountPaise,
    string Currency,
    string? SandboxPaymentId,
    string? SandboxSignature
);

public sealed record RazorpayRefundResult(
    string RefundId,
    string Mode
);

public interface IRazorpayGatewayService
{
    bool IsLiveApiConfigured { get; }
    string ActiveKeyId { get; }
    Task<RazorpayCreatedOrder> CreateOrderAsync(
        long amountPaise,
        string receiptId,
        string rideId,
        string riderUserId,
        CancellationToken ct = default);
    bool VerifyCheckoutSignature(string orderId, string paymentId, string signature);
    bool VerifyWebhookSignature(string rawPayload, string signatureHeader);
    string ComputeCheckoutSignature(string orderId, string paymentId);
    string ComputeWebhookSignature(string rawPayload);
    Task<RazorpayRefundResult> RefundPaymentAsync(
        string paymentId,
        long amountPaise,
        CancellationToken ct = default);
}

/// <summary>
/// Razorpay Orders, HMAC-SHA256 Checkout/Webhook Verification, and Refund client.
/// Automatically switches to live Razorpay REST API when RAZORPAY_KEY_ID & RAZORPAY_KEY_SECRET
/// are configured; otherwise runs in cryptographic Sandbox mode for local testing & CI.
/// </summary>
public sealed class RazorpayGatewayService(
    IConfiguration config,
    IHttpClientFactory httpClientFactory) : IRazorpayGatewayService
{
    public const string DefaultSandboxKeyId = "rzp_sandbox_rideflow_tuni";
    public const string DefaultSandboxKeySecret = "rideflow_sandbox_key_secret_change_in_prod_2026";
    public const string DefaultSandboxWebhookSecret = "rideflow_sandbox_webhook_secret_change_in_prod_2026";

    private string KeyId =>
        FirstNonEmpty(
            Environment.GetEnvironmentVariable("RAZORPAY_KEY_ID"),
            config["Razorpay:KeyId"],
            DefaultSandboxKeyId);

    private string KeySecret =>
        FirstNonEmpty(
            Environment.GetEnvironmentVariable("RAZORPAY_KEY_SECRET"),
            config["Razorpay:KeySecret"],
            DefaultSandboxKeySecret);

    private string WebhookSecret =>
        FirstNonEmpty(
            Environment.GetEnvironmentVariable("RAZORPAY_WEBHOOK_SECRET"),
            config["Razorpay:WebhookSecret"],
            DefaultSandboxWebhookSecret);

    public bool IsLiveApiConfigured =>
        !string.Equals(KeyId, DefaultSandboxKeyId, StringComparison.Ordinal) &&
        !KeyId.StartsWith("rzp_sandbox_", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(KeySecret, DefaultSandboxKeySecret, StringComparison.Ordinal);

    public string ActiveKeyId => KeyId;

    public async Task<RazorpayCreatedOrder> CreateOrderAsync(
        long amountPaise,
        string receiptId,
        string rideId,
        string riderUserId,
        CancellationToken ct = default)
    {
        if (amountPaise < 100)
            throw new ArgumentOutOfRangeException(nameof(amountPaise), "Minimum Razorpay order amount is ₹1 (100 paise).");

        if (IsLiveApiConfigured)
        {
            var client = CreateAuthorizedClient();
            var payload = new
            {
                amount = amountPaise,
                currency = "INR",
                receipt = receiptId,
                payment_capture = 1,
                notes = new Dictionary<string, string>
                {
                    ["rideId"] = rideId,
                    ["riderUserId"] = riderUserId,
                    ["serviceArea"] = "Tuni, Andhra Pradesh"
                }
            };

            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync("https://api.razorpay.com/v1/orders", content, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Razorpay Order API error ({(int)resp.StatusCode}): {body}");
            }

            using var doc = JsonDocument.Parse(body);
            var orderId = doc.RootElement.GetProperty("id").GetString()
                ?? throw new InvalidOperationException("Razorpay did not return an order ID.");

            return new RazorpayCreatedOrder(
                Mode: "live",
                KeyId: KeyId,
                OrderId: orderId,
                AmountPaise: amountPaise,
                Currency: "INR",
                SandboxPaymentId: null,
                SandboxSignature: null
            );
        }

        // Sandbox mode: real HMAC-SHA256 verification using sandbox secrets (no outbound network call)
        var simOrderId = $"order_rf_{RandomHex(12)}";
        var simPaymentId = $"pay_rf_{RandomHex(12)}";
        var simSignature = ComputeCheckoutSignature(simOrderId, simPaymentId);

        return new RazorpayCreatedOrder(
            Mode: "sandbox",
            KeyId: KeyId,
            OrderId: simOrderId,
            AmountPaise: amountPaise,
            Currency: "INR",
            SandboxPaymentId: simPaymentId,
            SandboxSignature: simSignature
        );
    }

    public bool VerifyCheckoutSignature(string orderId, string paymentId, string signature)
    {
        if (string.IsNullOrWhiteSpace(orderId) ||
            string.IsNullOrWhiteSpace(paymentId) ||
            string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var expected = ComputeCheckoutSignature(orderId.Trim(), paymentId.Trim());
        return FixedTimeEqualsHex(expected, signature.Trim());
    }

    public bool VerifyWebhookSignature(string rawPayload, string signatureHeader)
    {
        if (string.IsNullOrEmpty(rawPayload) || string.IsNullOrWhiteSpace(signatureHeader))
            return false;

        var expected = ComputeWebhookSignature(rawPayload);
        return FixedTimeEqualsHex(expected, signatureHeader.Trim());
    }

    public string ComputeCheckoutSignature(string orderId, string paymentId) =>
        ComputeHmacSha256Hex(KeySecret, $"{orderId}|{paymentId}");

    public string ComputeWebhookSignature(string rawPayload) =>
        ComputeHmacSha256Hex(WebhookSecret, rawPayload);

    public async Task<RazorpayRefundResult> RefundPaymentAsync(
        string paymentId,
        long amountPaise,
        CancellationToken ct = default)
    {
        if (IsLiveApiConfigured && !string.IsNullOrWhiteSpace(paymentId) && !paymentId.StartsWith("pay_seed_", StringComparison.Ordinal))
        {
            var client = CreateAuthorizedClient();
            var payload = new { amount = amountPaise, speed = "optimum" };
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"https://api.razorpay.com/v1/payments/{Uri.EscapeDataString(paymentId)}/refund", content, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Razorpay Refund API error ({(int)resp.StatusCode}): {body}");
            }

            using var doc = JsonDocument.Parse(body);
            var refundId = doc.RootElement.GetProperty("id").GetString() ?? $"rfnd_live_{RandomHex(10)}";
            return new RazorpayRefundResult(refundId, "live");
        }

        return new RazorpayRefundResult($"rfnd_rf_{RandomHex(12)}", "sandbox");
    }

    private HttpClient CreateAuthorizedClient()
    {
        var client = httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(10);
        var creds = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{KeyId}:{KeySecret}"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", creds);
        return client;
    }

    private static string ComputeHmacSha256Hex(string secret, string message)
    {
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var msgBytes = Encoding.UTF8.GetBytes(message);
        var hash = HMACSHA256.HashData(keyBytes, msgBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static bool FixedTimeEqualsHex(string expectedHex, string providedHex)
    {
        var a = Encoding.UTF8.GetBytes(expectedHex.ToLowerInvariant());
        var b = Encoding.UTF8.GetBytes(providedHex.ToLowerInvariant());
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static string RandomHex(int chars)
    {
        var bytes = RandomNumberGenerator.GetBytes((chars + 1) / 2);
        return Convert.ToHexString(bytes).ToLowerInvariant()[..chars];
    }

    private static string FirstNonEmpty(params string?[] candidates) =>
        candidates.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? string.Empty;
}
