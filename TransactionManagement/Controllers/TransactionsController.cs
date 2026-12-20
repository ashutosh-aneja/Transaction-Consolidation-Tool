using Microsoft.AspNetCore.Mvc;
using TransactionManagement.Service;

namespace TransactionManagement.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TransactionsController : ControllerBase
    {
        private readonly ITransactionService _service;

        public TransactionsController(ITransactionService service)
        {
            _service = service;
        }

        [HttpPost("upload")]
        public async Task<IActionResult> Upload([FromForm] string provider, IFormFile? file)
        {
            if (string.IsNullOrWhiteSpace(provider))
                return BadRequest("Provider name is required (e.g., Stripe, Razorpay).");

            if (!_service.IsProviderSupported(provider))
                return BadRequest($"Unsupported provider '{provider}'. Check appsettings.json.");

            if (file == null || file.Length == 0)
                return BadRequest("Please upload a non-empty CSV file.");

            if (!Path.GetExtension(file.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
                return BadRequest("Only .csv files are supported.");

            try
            {
                await using var stream = file.OpenReadStream();
                var result = await _service.ProcessCsvAsync(provider, stream);
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpGet("monthly-summary")]
        public async Task<IActionResult> GetMonthlySummary([FromQuery] int year, [FromQuery] int month)
        {
            if (year < 2000 || year > 2100)
                return BadRequest("Invalid year.");

            if (month < 1 || month > 12)
                return BadRequest("Month must be between 1 and 12.");

            var summary = await _service.GetMonthlySummaryAsync(year, month);
            return Ok(summary);
        }
    }
}
