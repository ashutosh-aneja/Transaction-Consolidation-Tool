using TransactionManagement.Models;

namespace TransactionManagement.Service
{
    public interface ITransactionService
    {
        bool IsProviderSupported(string provider);
        Task<UploadResult> ProcessCsvAsync(string provider, Stream fileStream);
        Task<object> GetMonthlySummaryAsync(int year, int month);
    }
}
