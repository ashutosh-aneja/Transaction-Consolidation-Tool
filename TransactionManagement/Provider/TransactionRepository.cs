using Microsoft.Data.SqlClient;
using System.Data;
using TransactionManagement.Models;

namespace TransactionManagement.Provider
{
    public class TransactionRepository : ITransactionRepository
    {
        private readonly string _connectionString;

        public TransactionRepository(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
        }

        public async Task<int> SaveTransactionsAsync(List<Transaction> transactions)
        {
            if (transactions.Count == 0)
                return 0;

            var transactionTable = new DataTable();
            transactionTable.Columns.Add("TransactionId", typeof(string));
            transactionTable.Columns.Add("ProviderName", typeof(string));
            transactionTable.Columns.Add("TransactionDate", typeof(DateTime));
            transactionTable.Columns.Add("Amount", typeof(decimal));
            transactionTable.Columns.Add("Currency", typeof(string));
            transactionTable.Columns.Add("Description", typeof(string));

            foreach (var transaction in transactions)
            {
                transactionTable.Rows.Add(
                    transaction.TransactionId,
                    transaction.ProviderName,
                    transaction.TransactionDateUtc,
                    transaction.Amount,
                    transaction.Currency,
                    (object?)transaction.Description ?? DBNull.Value);
            }

            await using var connection = new SqlConnection(_connectionString);
            await using var command = new SqlCommand("dbo.usp_InsertTransactions", connection)
            {
                CommandType = CommandType.StoredProcedure
            };

            var parameter = command.Parameters.Add("@Transactions", SqlDbType.Structured);
            parameter.TypeName = "dbo.TransactionInputType";
            parameter.Value = transactionTable;

            await connection.OpenAsync();
            var inserted = await command.ExecuteScalarAsync();
            return Convert.ToInt32(inserted);
        }

        public async Task<List<MonthlySummaryRow>> GetMonthlySummaryAsync(int year, int month)
        {
            var results = new List<MonthlySummaryRow>();

            await using var connection = new SqlConnection(_connectionString);
            await using var cmd = new SqlCommand("dbo.usp_GetMonthlySummary", connection)
            {
                CommandType = CommandType.StoredProcedure
            };

            cmd.Parameters.Add("@Year", SqlDbType.Int).Value = year;
            cmd.Parameters.Add("@Month", SqlDbType.Int).Value = month;

            await connection.OpenAsync();
            await using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                results.Add(new MonthlySummaryRow
                {
                    Currency = reader.GetString(0),
                    ProviderName = reader.GetString(1),
                    TransactionCount = reader.GetInt32(2),
                    TotalAmount = reader.GetDecimal(3)
                });
            }

            return results;
        }
    }
}
