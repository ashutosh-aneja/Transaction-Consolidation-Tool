using TransactionManagement.Models;

namespace TransactionManagement.Provider
{
    public interface ITransactionRepository
    {
        Task<int> SaveTransactionsAsync(List<Transaction> transactions);
        Task<List<MonthlySummaryRow>> GetMonthlySummaryAsync(int year, int month);
    }
}
