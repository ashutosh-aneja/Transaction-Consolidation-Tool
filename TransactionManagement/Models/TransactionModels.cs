namespace TransactionManagement.Models
{
    public enum PaymentProvider
    {
        Stripe,
        Razorpay
    }

    public class ProviderMappingsOptions
    {
        public Dictionary<string, ProviderMapping> Providers { get; set; }
            = new(StringComparer.OrdinalIgnoreCase);
    }

    public class ProviderMapping
    {
        public string IdColumn { get; set; } = string.Empty;
        public string DateColumn { get; set; } = string.Empty;
        public string AmountColumn { get; set; } = string.Empty;
        public string CurrencyColumn { get; set; } = string.Empty;
        public string DescriptionColumn { get; set; } = string.Empty;
    }

    public class Transaction
    {
        public string TransactionId { get; set; } = string.Empty;
        public string ProviderName { get; set; } = string.Empty;
        public DateTime TransactionDateUtc { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = string.Empty;
        public string? Description { get; set; }
    }

    public class UploadResult
    {
        public string Provider { get; set; } = string.Empty;
        public int TotalRows { get; set; }
        public int Inserted { get; set; }
        public int Failed { get; set; }
        public List<string> Errors { get; set; } = [];
    }

    public class MonthlySummaryRow
    {
        public string Currency { get; set; } = string.Empty;
        public string ProviderName { get; set; } = string.Empty;
        public int TransactionCount { get; set; }
        public decimal TotalAmount { get; set; }
    }
}
