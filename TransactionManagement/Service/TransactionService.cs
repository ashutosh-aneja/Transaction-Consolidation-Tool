using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.Extensions.Options;
using System.Globalization;
using TransactionManagement.Models;
using TransactionManagement.Provider;

namespace TransactionManagement.Service
{
    public class TransactionService : ITransactionService
    {
        private readonly ITransactionRepository _repository;
        private readonly Dictionary<string, ProviderMapping> _mappings;

        private static readonly string[] DateFormats =
        [
            "MM/dd/yyyy",
            "M/d/yyyy",
            "yyyy-MM-dd",
            "yyyy-MM-ddTHH:mm:ssZ",
            "yyyy-MM-ddTHH:mm:ss.fffZ",
            "dd/MM/yyyy"
        ];

        public TransactionService(
            ITransactionRepository repository,
            IOptions<ProviderMappingsOptions> mappingOptions)
        {
            _repository = repository;
            _mappings = new Dictionary<string, ProviderMapping>(
                mappingOptions.Value.Providers,
                StringComparer.OrdinalIgnoreCase);
        }

        public bool IsProviderSupported(string provider)
        {
            string canonicalProvider;
            ProviderMapping mapping;

            bool isSupported = TryResolveProvider(provider, out canonicalProvider, out mapping);
            return isSupported;
        }

        public async Task<UploadResult> ProcessCsvAsync(string provider, Stream fileStream)
        {
            if (!TryResolveProvider(provider, out var canonicalProvider, out var map))
                throw new InvalidOperationException($"Unsupported provider '{provider}'.");

            var result = new UploadResult { Provider = canonicalProvider };
            var validTransactions = new List<Transaction>();

            using var reader = new StreamReader(fileStream);
            using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                TrimOptions = TrimOptions.Trim,
                HeaderValidated = null,
                MissingFieldFound = null
            });

            await csv.ReadAsync();
            csv.ReadHeader();

            var headers = csv.HeaderRecord ?? [];
            var requiredColumns = new[] { map.IdColumn, map.DateColumn, map.AmountColumn, map.CurrencyColumn };
            var missingColumns = requiredColumns
                .Where(col => !headers.Contains(col, StringComparer.OrdinalIgnoreCase))
                .ToList();

            if (missingColumns.Count > 0)
                throw new InvalidOperationException($"Missing required CSV columns: {string.Join(", ", missingColumns)}");

            int rowNumber = 1;
            while (await csv.ReadAsync())
            {
                rowNumber++;
                result.TotalRows++;

                var id = csv.GetField(map.IdColumn)?.Trim();
                var rawDate = csv.GetField(map.DateColumn)?.Trim();
                var rawAmount = csv.GetField(map.AmountColumn)?.Trim();
                var rawCurrency = csv.GetField(map.CurrencyColumn)?.Trim();
                var description = csv.TryGetField(map.DescriptionColumn, out string? desc) ? desc?.Trim() : null;

                if (string.IsNullOrWhiteSpace(id))
                {
                    result.Errors.Add($"Row {rowNumber}: Missing transaction ID.");
                    continue;
                }

                if (!TryParseUtcDate(rawDate, out var utcDate))
                {
                    result.Errors.Add($"Row {rowNumber}: Invalid date '{rawDate}'.");
                    continue;
                }

                if (!decimal.TryParse(rawAmount, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount))
                {
                    result.Errors.Add($"Row {rowNumber}: Invalid amount '{rawAmount}'.");
                    continue;
                }

                var currency = NormalizeCurrency(rawCurrency);
                if (string.IsNullOrWhiteSpace(currency))
                {
                    result.Errors.Add($"Row {rowNumber}: Missing currency.");
                    continue;
                }

                validTransactions.Add(new Transaction
                {
                    TransactionId = id,
                    ProviderName = canonicalProvider,
                    TransactionDateUtc = utcDate,
                    Amount = amount,
                    Currency = currency,
                    Description = description
                });
            }

            result.Failed = result.Errors.Count;

            if (validTransactions.Count > 0)
                result.Inserted = await _repository.SaveTransactionsAsync(validTransactions);

            return result;
        }

        public async Task<object> GetMonthlySummaryAsync(int year, int month)
        {
            var rows = await _repository.GetMonthlySummaryAsync(year, month);

            var byCurrency = rows
                .GroupBy(r => r.Currency)
                .Select(g => new
                {
                    Currency = g.Key,
                    TotalTransactions = g.Sum(x => x.TransactionCount),
                    TotalAmount = g.Sum(x => x.TotalAmount),
                    Providers = g.Select(p => new
                    {
                        p.ProviderName,
                        p.TransactionCount,
                        p.TotalAmount
                    })
                });

            return new
            {
                Year = year,
                Month = month,
                SummaryByCurrency = byCurrency
            };
        }

        private bool TryResolveProvider(
            string provider,
            out string canonicalProvider,
            out ProviderMapping mapping)
        {
            canonicalProvider = string.Empty;
            mapping = null!;

            PaymentProvider parsedProvider;
            if (!Enum.TryParse(provider.Trim(), true, out parsedProvider) ||
                !Enum.IsDefined(typeof(PaymentProvider), parsedProvider))
            {
                return false;
            }

            string providerName = parsedProvider.ToString();
            if (!_mappings.TryGetValue(providerName, out mapping))
            {
                mapping = null!;
                return false;
            }

            canonicalProvider = providerName.ToLowerInvariant();
            return true;
        }

        private static bool TryParseUtcDate(string? input, out DateTime utcDate)
        {
            utcDate = default;
            if (string.IsNullOrWhiteSpace(input))
            {
                return false;
            }

            DateTimeStyles styles = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;
            DateTimeOffset result;

            if (DateTimeOffset.TryParseExact(input, DateFormats, CultureInfo.InvariantCulture, styles, out result))
            {
                utcDate = result.UtcDateTime;
                return true;
            }

            if (DateTimeOffset.TryParse(input, CultureInfo.InvariantCulture, styles, out result))
            {
                utcDate = result.UtcDateTime;
                return true;
            }

            return false;
        }

        private static string NormalizeCurrency(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            string code = raw.Trim().ToUpperInvariant();

            if (code == "EURO" || code == "€")
            {
                return "EUR";
            }

            if (code == "$" || code == "US DOLLAR")
            {
                return "USD";
            }

            return code;
        }
    }
}
