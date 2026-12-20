# Chat Transcription: C# .NET 10 CSV Transaction Processor

---

## Turn 1

### User
Role: Senior Developer  
I need help in writing the Service method in C# .NET10  
So the business is such that, I need to process the csv I will upload it as input  
CSV contains transactions report from different providers like stripe or razorpay,  
now situation is stripe transaction report might can have different columns example id,created,amount,currency,description  
or razorpay csv transaction report can have different headings columns like Payment ID,Created At,Amount,Currency,Notes  
So in processCSV method I will give csv provider and csv stream as input  
But my system can process one standard fields id, date, amount, currency, description  
So in appsettings against provider  
and in that provider dictioary type key form of mapping I will give  
where against standard key I will define cdv header that belongs to it  
like id: "Payment ID" for razorpay  
date: "Created At" making this mapping configurable  

in process CSV method, fetch the data from csv uploaded and map that data against the standard fields  
crate a combine list which I will in next step send to DB to save it  
also manage any validations needed for cases if data missing or wrong or column missing

### Assistant
Use **CsvHelper** (NuGet: `CsvHelper`) rather than `string.Split(',')` so quoted fields, embedded commas in descriptions, and BOM/encoding issues are handled safely. Bind the provider mappings via the .NET Options pattern (`IOptions<T>`) with case-insensitive lookups.

#### 1. Configuration (`appsettings.json`)
Map your standard internal keys to each provider's exact CSV header names.

```json
{
  "CsvProviderMappings": {
    "Stripe": {
      "Id": "id",
      "Date": "created",
      "Amount": "amount",
      "Currency": "currency",
      "Description": "description"
    },
    "Razorpay": {
      "Id": "Payment ID",
      "Date": "Created At",
      "Amount": "Amount",
      "Currency": "Currency",
      "Description": "Notes"
    }
  }
}
```

#### 2. Models & Result Contracts
Returning a structured result (`CsvProcessResult`) lets the caller decide whether to fail the entire batch on a single bad row or save valid rows and report the failed ones.

```csharp
public sealed class CsvProviderMappings : Dictionary<string, ProviderColumnMap>
{
    public CsvProviderMappings() : base(StringComparer.OrdinalIgnoreCase) { }
}

public sealed class ProviderColumnMap
{
    public required string Id { get; init; }
    public required string Date { get; init; }
    public required string Amount { get; init; }
    public required string Currency { get; init; }
    public required string Description { get; init; }
}

public sealed record StandardTransaction(
    string Provider,
    string Id,
    DateTimeOffset Date,
    decimal Amount,
    string Currency,
    string? Description
);

public sealed record CsvValidationError(int RowNumber, string Field, string Message);

public sealed record CsvProcessResult(
    List<StandardTransaction> Transactions,
    List<CsvValidationError> Errors
)
{
    public bool IsSuccess => Errors.Count == 0;
}
```

#### 3. Service Implementation (.NET 10)
This handles two layers of validation:
1. **Structural validation:** Verifies the provider is configured and all required headers exist in the CSV before reading rows.
2. **Row-level validation:** Validates required fields, numeric parsing, and date parsing per row, recording exact line numbers for any failures.

```csharp
using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.Extensions.Options;

public interface ICsvTransactionService
{
    Task<CsvProcessResult> ProcessCsvAsync(string provider, Stream csvStream, CancellationToken ct = default);
}

public sealed class CsvTransactionService(IOptions<CsvProviderMappings> options) : ICsvTransactionService
{
    private readonly CsvProviderMappings _mappings = options.Value;

    public async Task<CsvProcessResult> ProcessCsvAsync(
        string provider,
        Stream csvStream,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentNullException.ThrowIfNull(csvStream);

        if (!_mappings.TryGetValue(provider, out var map))
        {
            throw new KeyNotFoundException($"No CSV mapping configured for provider '{provider}'.");
        }

        List<StandardTransaction> transactions = [];
        List<CsvValidationError> errors = [];

        var csvConfig = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            TrimOptions = TrimOptions.Trim,
            IgnoreBlankLines = true,
            // Normalize headers to avoid issues with accidental spaces or casing
            PrepareHeaderForMatch = args => args.Header.Trim().ToLowerInvariant()
        };

        using var reader = new StreamReader(csvStream, leaveOpen: true);
        using var csv = new CsvReader(reader, csvConfig);

        // 1. Read and validate headers
        if (!await csv.ReadAsync() || !csv.ReadHeader() || csv.HeaderRecord is null)
        {
            errors.Add(new CsvValidationError(0, "File", "CSV file is empty or missing a header row."));
            return new CsvProcessResult(transactions, errors);
        }

        var missingHeaders = ValidateHeaders(csv.HeaderRecord, map);
        if (missingHeaders.Count > 0)
        {
            errors.Add(new CsvValidationError(1, "Headers", $"Missing required columns: {string.Join(", ", missingHeaders)}"));
            return new CsvProcessResult(transactions, errors);
        }

        // 2. Process rows
        while (await csv.ReadAsync())
        {
            ct.ThrowIfCancellationRequested();
            var rowNumber = csv.Context.Parser?.Row ?? 0;

            var rawId = csv.GetField(map.Id);
            var rawDate = csv.GetField(map.Date);
            var rawAmount = csv.GetField(map.Amount);
            var rawCurrency = csv.GetField(map.Currency);
            var rawDescription = csv.GetField(map.Description);

            var rowErrors = new List<CsvValidationError>();

            if (string.IsNullOrWhiteSpace(rawId))
                rowErrors.Add(new CsvValidationError(rowNumber, nameof(map.Id), "Transaction ID is missing."));

            if (!TryParseDate(rawDate, out var parsedDate))
                rowErrors.Add(new CsvValidationError(rowNumber, nameof(map.Date), $"Invalid date value: '{rawDate}'."));

            if (!decimal.TryParse(rawAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedAmount))
                rowErrors.Add(new CsvValidationError(rowNumber, nameof(map.Amount), $"Invalid amount value: '{rawAmount}'."));

            if (string.IsNullOrWhiteSpace(rawCurrency) || rawCurrency.Length != 3)
                rowErrors.Add(new CsvValidationError(rowNumber, nameof(map.Currency), $"Invalid 3-letter ISO currency: '{rawCurrency}'."));

            if (rowErrors.Count > 0)
            {
                errors.AddRange(rowErrors);
                continue;
            }

            transactions.Add(new StandardTransaction(
                Provider: provider,
                Id: rawId!,
                Date: parsedDate,
                Amount: parsedAmount,
                Currency: rawCurrency!.ToUpperInvariant(),
                Description: string.IsNullOrWhiteSpace(rawDescription) ? null : rawDescription
            ));
        }

        return new CsvProcessResult(transactions, errors);
    }

    private static List<string> ValidateHeaders(string[] actualHeaders, ProviderColumnMap map)
    {
        var headerSet = new HashSet<string>(actualHeaders.Select(h => h.Trim()), StringComparer.OrdinalIgnoreCase);

        string[] requiredHeaders = [map.Id, map.Date, map.Amount, map.Currency, map.Description];

        return requiredHeaders
            .Where(required => !headerSet.Contains(required))
            .ToList();
    }

    private static bool TryParseDate(string? rawDate, out DateTimeOffset result)
    {
        if (string.IsNullOrWhiteSpace(rawDate))
        {
            result = default;
            return false;
        }

        // Handles Unix timestamps (common in Stripe exports)
        if (long.TryParse(rawDate, out var unixSeconds))
        {
            result = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
            return true;
        }

        // Handles standard ISO / provider date strings
        return DateTimeOffset.TryParse(
            rawDate,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out result);
    }
}
```

#### 4. DI Registration (`Program.cs`)
```csharp
builder.Services.Configure<CsvProviderMappings>(
    builder.Configuration.GetSection("CsvProviderMappings"));

builder.Services.AddScoped<ICsvTransactionService, CsvTransactionService>();
```

#### Production Considerations
* **Minor currency units:** Some providers export amounts in minor units (e.g., Stripe/Razorpay APIs use cents/paise like `1000` for `10.00`, while dashboard CSV exports often use major units like `10.00`). If your providers differ, add a `bool AmountInMinorUnits` flag to `ProviderColumnMap` and divide by `100m` when `true`.
* **Duplicate detection:** Before saving `result.Transactions` to the DB, deduplicate on `(Provider, Id)` in memory or enforce a unique composite index in your database to make re-uploads idempotent.
* **Large files:** If CSVs exceed ~50k rows, change `ProcessCsvAsync` to return `IAsyncEnumerable<StandardTransaction>` and batch-insert (e.g., 1,000 rows per batch) using `EF Core` `AddRangeAsync` or `SqlBulkCopy` instead of holding the full list in memory.

---

## Turn 2

### User
manage currency such that, it can be USD, EURO  
or may be in csv it can come like in symbols  
so manage currencies and bring it standard unit name while saving in DB'

### Assistant
Use a dedicated `CurrencyNormalizer` backed by `FrozenDictionary` (fast, read-only O(1) lookups) to map symbols, full names, and typos (`$`, `€`, `₹`, `EURO`, `Rs.`) to standard **ISO 4217** 3-letter codes (`USD`, `EUR`, `INR`) before saving to the database.

#### 1. Currency Normalizer
```csharp
using System.Collections.Frozen;

public static class CurrencyNormalizer
{
    // Maps symbols, common names, and aliases -> ISO 4217 standard code
    private static readonly FrozenDictionary<string, string> CurrencyMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // USD
            ["USD"] = "USD",
            ["$"] = "USD",
            ["US$"] = "USD",
            ["DOLLAR"] = "USD",
            ["DOLLARS"] = "USD",

            // EUR
            ["EUR"] = "EUR",
            ["€"] = "EUR",
            ["EURO"] = "EUR",
            ["EUROS"] = "EUR",

            // INR
            ["INR"] = "INR",
            ["₹"] = "INR",
            ["RS"] = "INR",
            ["RS."] = "INR",
            ["RUPEE"] = "INR",
            ["RUPEES"] = "INR",

            // GBP
            ["GBP"] = "GBP",
            ["£"] = "GBP",
            ["POUND"] = "GBP",
            ["POUNDS"] = "GBP",

            // AUD / CAD / SGD (explicit prefixes avoid "$" ambiguity)
            ["AUD"] = "AUD",
            ["A$"] = "AUD",
            ["CAD"] = "CAD",
            ["C$"] = "CAD",
            ["SGD"] = "SGD",
            ["S$"] = "SGD",

            // JPY
            ["JPY"] = "JPY",
            ["¥"] = "JPY",
            ["YEN"] = "JPY"
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static bool TryNormalize(string? rawCurrency, out string isoCode)
    {
        isoCode = string.Empty;

        if (string.IsNullOrWhiteSpace(rawCurrency))
            return false;

        var cleaned = rawCurrency.Trim();

        if (CurrencyMap.TryGetValue(cleaned, out var mapped))
        {
            isoCode = mapped;
            return true;
        }

        return false;
    }
}
```

#### 2. Update `CsvTransactionService`
Replace the 3-letter length check in the row-processing loop with `CurrencyNormalizer.TryNormalize`:

```csharp
// Inside the while (await csv.ReadAsync()) loop:

if (!CurrencyNormalizer.TryNormalize(rawCurrency, out var normalizedCurrency))
{
    rowErrors.Add(new CsvValidationError(
        rowNumber,
        nameof(map.Currency),
        $"Unsupported or invalid currency: '{rawCurrency}'."));
}

// ...

if (rowErrors.Count > 0)
{
    errors.AddRange(rowErrors);
    continue;
}

transactions.Add(new StandardTransaction(
    Provider: provider,
    Id: rawId!,
    Date: parsedDate,
    Amount: parsedAmount,
    Currency: normalizedCurrency, // Always standardized (e.g., "USD", "EUR", "INR")
    Description: string.IsNullOrWhiteSpace(rawDescription) ? null : rawDescription
));
```

#### 3. Handling Edge Cases
* **Encoding for symbols (`₹`, `€`, `£`):** Ensure `StreamReader` uses UTF-8 (`new StreamReader(csvStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true)`). If a provider exports in Windows-1252/ANSI, symbols like `€` or `₹` can get corrupted into `?` or `â‚¹`.
* **Ambiguous `$` symbol:** `$` defaults to `USD` above. If you process providers where `$` means `CAD` or `AUD`, add an optional `DefaultCurrencySymbolOverride` (e.g., `"$": "CAD"`) to `ProviderColumnMap` in `appsettings.json` and check it before falling back to `CurrencyNormalizer`.
* **Currency symbols inside the Amount column:** If a CSV has `$120.50` or `₹1,500.00` in the amount column, `decimal.TryParse` with `NumberStyles.Number` will fail. Strip non-numeric currency prefixes or pass `NumberStyles.Currency` with a cleaned string before parsing.

---

## Turn 3

### User
as of now only two currencies I am considering USD and Euro, remove all the extra ones, and possible way it can come in transaction report is EUR € EURO USD $ US DOLLAR

### Assistant
Here is the streamlined `CurrencyNormalizer` restricted strictly to `USD` and `EUR`:

```csharp
using System.Collections.Frozen;

public static class CurrencyNormalizer
{
    private static readonly FrozenDictionary<string, string> CurrencyMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // USD
            ["USD"] = "USD",
            ["$"] = "USD",
            ["US DOLLAR"] = "USD",

            // EUR
            ["EUR"] = "EUR",
            ["€"] = "EUR",
            ["EURO"] = "EUR"
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static bool TryNormalize(string? rawCurrency, out string isoCode)
    {
        isoCode = string.Empty;

        if (string.IsNullOrWhiteSpace(rawCurrency))
            return false;

        return CurrencyMap.TryGetValue(rawCurrency.Trim(), out isoCode!);
    }
}
```

#### Usage in `CsvTransactionService`
No changes are needed to the service call—anything outside those 6 values (case-insensitive) will automatically be rejected and logged in `errors` with the row number:

```csharp
if (!CurrencyNormalizer.TryNormalize(rawCurrency, out var normalizedCurrency))
{
    rowErrors.Add(new CsvValidationError(
        rowNumber,
        nameof(map.Currency),
        $"Unsupported currency: '{rawCurrency}'. Only USD and EUR are allowed."));
}
```

---

## Turn 4

### User
One method I need help, where in input user can write provider name as any case, you can define enum and  
whatver user given input take that input ignore its case pass it enum and check whether provider is accepted or not, if yes then give the standard provider name from enum to save it in db

### Assistant
Use `Enum.TryParse` with `ignoreCase: true` paired with `Enum.IsDefined`—without `Enum.IsDefined`, numeric strings like `"99"` or `"1"` will silently parse as valid enum values in C#.

#### 1. Define the Enum & Normalizer
```csharp
public enum PaymentProvider
{
    Stripe,
    Razorpay
}

public static class ProviderNormalizer
{
    public static bool TryNormalize(string? rawProvider, out string standardProviderName)
    {
        standardProviderName = string.Empty;

        if (string.IsNullOrWhiteSpace(rawProvider))
            return false;

        var cleaned = rawProvider.Trim();

        // Guard against numeric strings (e.g. "0", "99") passing Enum.TryParse
        if (Enum.TryParse<PaymentProvider>(cleaned, ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed))
        {
            standardProviderName = parsed.ToString(); // Returns exact enum name: "Stripe" or "Razorpay"
            return true;
        }

        return false;
    }
}
```

#### 2. Usage in `CsvTransactionService`
Validate and normalize the provider right at the start of `ProcessCsvAsync`, then use `standardProvider` for both the config lookup and the DB record:

```csharp
if (!ProviderNormalizer.TryNormalize(provider, out var standardProvider))
{
    throw new ArgumentException($"Unsupported payment provider: '{provider}'.", nameof(provider));
}

if (!_mappings.TryGetValue(standardProvider, out var map))
{
    throw new KeyNotFoundException($"No CSV mapping configured for provider '{standardProvider}'.");
}

// Later, when creating the record for DB:
transactions.Add(new StandardTransaction(
    Provider: standardProvider, // Always "Stripe" or "Razorpay"
    Id: rawId!,
    Date: parsedDate,
    Amount: parsedAmount,
    Currency: normalizedCurrency,
    Description: string.IsNullOrWhiteSpace(rawDescription) ? null : rawDescription
));
```

#### Examples
| User Input | `TryNormalize` Result | `standardProviderName` |
|---|---|---|
| `"stripe"` | `true` | `"Stripe"` |
| `"  RAZORPAY "` | `true` | `"Razorpay"` |
| `"PayPal"` | `false` | `""` |
| `"0"` or `"99"` | `false` (blocked by `Enum.IsDefined` / numeric check*) | `""` |

*\*Note: If you also want to block `"0"` and `"1"` (which are technically defined underlying `int` values of the enum), add `&& !int.TryParse(cleaned, out _)` to the `if` condition:*
```csharp
if (!int.TryParse(cleaned, out _)
    && Enum.TryParse<PaymentProvider>(cleaned, ignoreCase: true, out var parsed)
    && Enum.IsDefined(parsed))
```

---

## Turn 5

### User
Help me create a table names as transaction table  
where I will save the above csv columns data

### Assistant
Avoid naming the table literally `Transaction`—it is a reserved SQL keyword and requires escaping (`[Transaction]` / `"Transaction"`). Use **`Transactions`** instead.

#### 1. SQL Schema (SQL Server / T-SQL)
This schema uses a surrogate primary key (`Id`) and enforces a **unique composite index** on `(Provider, ProviderTransactionId)` so re-uploading the same CSV won't create duplicate records.

```sql
CREATE TABLE dbo.Transactions (
    Id                    BIGINT IDENTITY(1,1) NOT NULL,
    Provider              VARCHAR(50)          NOT NULL,
    ProviderTransactionId VARCHAR(100)         NOT NULL,
    TransactionDate       DATETIMEOFFSET       NOT NULL,
    Amount                DECIMAL(18, 2)       NOT NULL,
    Currency              CHAR(3)              NOT NULL,
    Description           NVARCHAR(500)        NULL,
    CreatedAtUtc          DATETIMEOFFSET       NOT NULL DEFAULT SYSUTCDATETIME(),

    CONSTRAINT PK_Transactions PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_Transactions_Provider_TxId UNIQUE (Provider, ProviderTransactionId),
    CONSTRAINT CK_Transactions_Currency CHECK (Currency IN ('USD', 'EUR'))
);

-- Speeds up date-range and provider reporting queries
CREATE NONCLUSTERED INDEX IX_Transactions_Date_Provider
    ON dbo.Transactions (TransactionDate DESC, Provider);
```

*(If you are using **PostgreSQL**, swap `BIGINT IDENTITY(1,1)` for `BIGINT GENERATED ALWAYS AS IDENTITY`, `DATETIMEOFFSET` for `TIMESTAMPTZ`, `NVARCHAR` for `VARCHAR`, and `SYSUTCDATETIME()` for `NOW()`.)*

#### 2. EF Core Entity & Configuration (.NET 10)
If you are saving via Entity Framework Core, map your `StandardTransaction` record to this entity:

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public sealed class Transaction
{
    public long Id { get; set; }
    public required string Provider { get; set; }
    public required string ProviderTransactionId { get; set; }
    public DateTimeOffset TransactionDate { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("Transactions", t =>
            t.HasCheckConstraint("CK_Transactions_Currency", "Currency IN ('USD', 'EUR')"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Provider)
            .HasMaxLength(50)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.ProviderTransactionId)
            .HasMaxLength(100)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Currency)
            .HasMaxLength(3)
            .IsFixedLength()
            .IsUnicode(false)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(500);

        // Prevents duplicate inserts if the same CSV is uploaded twice
        builder.HasIndex(x => new { x.Provider, x.ProviderTransactionId })
            .IsUnique()
            .HasDatabaseName("UQ_Transactions_Provider_TxId");

        builder.HasIndex(x => new { x.TransactionDate, x.Provider })
            .HasDatabaseName("IX_Transactions_Date_Provider");
    }
}
```

#### Key Design Decisions
* **`DECIMAL(18, 2)` for Amount:** Never use `FLOAT` or `REAL` for money—they introduce binary rounding errors.
* **`UQ_Transactions_Provider_TxId`:** Keeps imports idempotent. Different providers could theoretically share an ID format, so scoping uniqueness to `(Provider, ProviderTransactionId)` is safer than making `ProviderTransactionId` unique alone.
* **`CHAR(3)` + `CHECK` constraint:** Guarantees at the database layer that only standardized `USD` or `EUR` codes ever land in the table, even if someone inserts data outside your C# service.
* **`CreatedAtUtc`:** Separates when the transaction happened (`TransactionDate` from the CSV) from when your system ingested it (`CreatedAtUtc`).

---

## Turn 6

### User
I will use ADO. net, in async i will open DB give configurable connection string and call SP to insert the csv list data in one batch using SP  
In SP i can make sure to not add duplicates in table

### Assistant
Use a **Table-Valued Parameter (TVP)** with `Microsoft.Data.SqlClient`. It lets you send the entire `List<StandardTransaction>` to a Stored Procedure in a single database round-trip, and handle deduplication cleanly inside SQL Server.

#### 1. SQL Server: Table Type & Stored Procedure
First, define a User-Defined Table Type matching your CSV columns, then create the SP. The SP deduplicates both **within the uploaded CSV** (via `ROW_NUMBER()`) and **against existing rows** in `dbo.Transactions` (via `NOT EXISTS`).

```sql
-- 1. User-Defined Table Type for batch input
CREATE TYPE dbo.TransactionBatchType AS TABLE (
    Provider              VARCHAR(50)    NOT NULL,
    ProviderTransactionId VARCHAR(100)   NOT NULL,
    TransactionDate       DATETIMEOFFSET NOT NULL,
    Amount                DECIMAL(18, 2) NOT NULL,
    Currency              CHAR(3)        NOT NULL,
    Description           NVARCHAR(500)  NULL
);
GO

-- 2. Stored Procedure for idempotent batch insert
CREATE OR ALTER PROCEDURE dbo.usp_InsertTransactionsBatch
    @Transactions dbo.TransactionBatchType READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    ;WITH DeduplicatedInput AS (
        SELECT
            Provider,
            ProviderTransactionId,
            TransactionDate,
            Amount,
            Currency,
            Description,
            ROW_NUMBER() OVER (
                PARTITION BY Provider, ProviderTransactionId
                ORDER BY TransactionDate DESC
            ) AS RowNum
        FROM @Transactions
    )
    INSERT INTO dbo.Transactions (
        Provider,
        ProviderTransactionId,
        TransactionDate,
        Amount,
        Currency,
        Description
    )
    SELECT
        src.Provider,
        src.ProviderTransactionId,
        src.TransactionDate,
        src.Amount,
        src.Currency,
        src.Description
    FROM DeduplicatedInput src
    WHERE src.RowNum = 1
      AND NOT EXISTS (
          SELECT 1
          FROM dbo.Transactions tgt WITH (UPDLOCK, HOLDLOCK)
          WHERE tgt.Provider = src.Provider
            AND tgt.ProviderTransactionId = src.ProviderTransactionId
      );

    -- Return how many new rows were actually inserted
    SELECT @@ROWCOUNT AS InsertedCount;

    COMMIT TRANSACTION;
END;
GO
```

#### 2. Configuration (`appsettings.json`)
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=YOUR_SERVER;Database=YOUR_DB;Trusted_Connection=True;TrustServerCertificate=True;"
  }
}
```

#### 3. ADO.NET Repository (.NET 10)
Install the **`Microsoft.Data.SqlClient`** NuGet package.

```csharp
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

public interface ITransactionRepository
{
    Task<int> InsertBatchAsync(IReadOnlyCollection<StandardTransaction> transactions, CancellationToken ct = default);
}

public sealed class TransactionRepository(IConfiguration configuration) : ITransactionRepository
{
    private readonly string _connectionString =
        configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

    public async Task<int> InsertBatchAsync(
        IReadOnlyCollection<StandardTransaction> transactions,
        CancellationToken ct = default)
    {
        if (transactions.Count == 0)
            return 0;

        using var tvpTable = CreateTransactionDataTable(transactions);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);

        await using var command = new SqlCommand("dbo.usp_InsertTransactionsBatch", connection)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = 60 // Adjust if batches are very large
        };

        var tvpParam = command.Parameters.AddWithValue("@Transactions", tvpTable);
        tvpParam.SqlDbType = SqlDbType.Structured;
        tvpParam.TypeName = "dbo.TransactionBatchType";

        var result = await command.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result);
    }

    private static DataTable CreateTransactionDataTable(IReadOnlyCollection<StandardTransaction> transactions)
    {
        var table = new DataTable();

        // Column order and types MUST match dbo.TransactionBatchType exactly
        table.Columns.Add("Provider", typeof(string));
        table.Columns.Add("ProviderTransactionId", typeof(string));
        table.Columns.Add("TransactionDate", typeof(DateTimeOffset));
        table.Columns.Add("Amount", typeof(decimal));
        table.Columns.Add("Currency", typeof(string));
        table.Columns.Add("Description", typeof(string));

        foreach (var tx in transactions)
        {
            table.Rows.Add(
                tx.Provider,
                tx.Id,
                tx.Date,
                tx.Amount,
                tx.Currency,
                (object?)tx.Description ?? DBNull.Value
            );
        }

        return table;
    }
}
```

#### 4. DI Registration (`Program.cs`)
```csharp
builder.Services.AddScoped<ITransactionRepository, TransactionRepository>();
```

#### Key Details
* **Concurrency safety:** `WITH (UPDLOCK, HOLDLOCK)` on the `NOT EXISTS` check prevents a race condition if two users upload the same CSV at the exact same time.
* **Column order matters:** In `CreateTransactionDataTable`, the column order must match `dbo.TransactionBatchType` identically—SQL Server maps TVP columns by ordinal position, not by name.
* **Null handling:** Always pass `(object?)tx.Description ?? DBNull.Value` for nullable columns in a `DataTable`, otherwise ADO.NET throws an exception.