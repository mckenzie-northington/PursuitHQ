using Microsoft.Extensions.Configuration;

namespace PursuitHQ.API.Services
{
    /// <summary>How sales tax is handled at checkout. We never calculate tax ourselves.</summary>
    public enum BillingTaxMode
    {
        /// <summary>Stripe Tax: automatic tax on a tax-exclusive price. Needs tax settings in the Stripe dashboard.</summary>
        StripeTax = 0,

        /// <summary>Stripe Managed Payments: Stripe is the merchant of record. Only for eligible accounts.</summary>
        ManagedPayments = 1,

        /// <summary>No tax at checkout. For local testing only.</summary>
        None = 2
    }

    /// <summary>
    /// Stripe settings.
    ///
    /// The flags and tax mode live in the "Billing" section (Billing__Enabled
    /// on Render). The four Stripe values are read from the configuration root
    /// under their Stripe-style names, so Render takes STRIPE_SECRET_KEY as is
    /// and locally they are user-secrets:
    ///
    ///   dotnet user-secrets set STRIPE_SECRET_KEY ...
    ///
    /// None of them are ever in appsettings.json or printed.
    /// </summary>
    public sealed class BillingOptions
    {
        public bool Enabled { get; init; }

        /// <summary>Off by default: a live key is refused at startup unless this is set on purpose.</summary>
        public bool AllowLiveKeys { get; init; }

        public BillingTaxMode TaxMode { get; init; } = BillingTaxMode.StripeTax;

        public int SemesterPassDays { get; init; } = 120;

        public string SecretKey { get; init; } = string.Empty;
        public string WebhookSecret { get; init; } = string.Empty;
        public string MonthlyPriceId { get; init; } = string.Empty;
        public string SemesterPriceId { get; init; } = string.Empty;

        /// <summary>The frontend, for Stripe's return links. Email:AppUrl, the same address the emails link to.</summary>
        public string AppUrl { get; init; } = "http://localhost:3000";

        public bool IsLiveKey =>
            SecretKey.StartsWith("sk_live_", StringComparison.Ordinal)
            || SecretKey.StartsWith("rk_live_", StringComparison.Ordinal);

        public static BillingOptions From(IConfiguration config)
        {
            var section = config.GetSection("Billing");

            return new BillingOptions
            {
                Enabled = section.GetValue<bool>("Enabled"),
                AllowLiveKeys = section.GetValue<bool>("AllowLiveKeys"),
                TaxMode = section.GetValue("TaxMode", BillingTaxMode.StripeTax),
                SemesterPassDays = section.GetValue("SemesterPassDays", 120),
                SecretKey = config["STRIPE_SECRET_KEY"]?.Trim() ?? string.Empty,
                WebhookSecret = config["STRIPE_WEBHOOK_SECRET"]?.Trim() ?? string.Empty,
                MonthlyPriceId = config["STRIPE_MONTHLY_PRICE_ID"]?.Trim() ?? string.Empty,
                SemesterPriceId = config["STRIPE_SEMESTER_PRICE_ID"]?.Trim() ?? string.Empty,
                AppUrl = (config["Email:AppUrl"] ?? "http://localhost:3000").TrimEnd('/')
            };
        }

        /// <summary>
        /// What is wrong, if billing is on. Empty when billing is off - the app
        /// runs without Stripe - or when everything needed is there. Never
        /// includes a value, only its name.
        /// </summary>
        public List<string> Problems()
        {
            var problems = new List<string>();
            if (!Enabled) return problems;

            if (SecretKey.Length == 0) problems.Add("STRIPE_SECRET_KEY is not set.");
            if (WebhookSecret.Length == 0) problems.Add("STRIPE_WEBHOOK_SECRET is not set.");
            if (MonthlyPriceId.Length == 0) problems.Add("STRIPE_MONTHLY_PRICE_ID is not set.");
            if (SemesterPriceId.Length == 0) problems.Add("STRIPE_SEMESTER_PRICE_ID is not set.");

            if (SecretKey.Length > 0
                && !SecretKey.StartsWith("sk_", StringComparison.Ordinal)
                && !SecretKey.StartsWith("rk_", StringComparison.Ordinal))
            {
                problems.Add("STRIPE_SECRET_KEY does not look like a Stripe secret key (sk_... or rk_...).");
            }

            if (IsLiveKey && !AllowLiveKeys)
            {
                problems.Add("STRIPE_SECRET_KEY is a live key, and Billing:AllowLiveKeys is not set. Use a test key (sk_test_...).");
            }

            if (WebhookSecret.Length > 0 && !WebhookSecret.StartsWith("whsec_", StringComparison.Ordinal))
            {
                problems.Add("STRIPE_WEBHOOK_SECRET does not look like a webhook signing secret (whsec_...).");
            }

            if (MonthlyPriceId.Length > 0 && !MonthlyPriceId.StartsWith("price_", StringComparison.Ordinal))
            {
                problems.Add("STRIPE_MONTHLY_PRICE_ID should be a price id (price_...), not a product id.");
            }

            if (SemesterPriceId.Length > 0 && !SemesterPriceId.StartsWith("price_", StringComparison.Ordinal))
            {
                problems.Add("STRIPE_SEMESTER_PRICE_ID should be a price id (price_...), not a product id.");
            }

            if (SemesterPassDays is < 1 or > 366) problems.Add("Billing:SemesterPassDays must be between 1 and 366.");

            return problems;
        }
    }
}
