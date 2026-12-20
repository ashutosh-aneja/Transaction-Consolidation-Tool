CREATE OR ALTER PROCEDURE dbo.usp_GetMonthlySummary
    @Year  INT,
    @Month INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @StartDate DATETIME2 = DATETIME2FROMPARTS(@Year, @Month, 1, 0, 0, 0, 0, 0);
    DECLARE @EndDate   DATETIME2 = DATEADD(MONTH, 1, @StartDate);

    SELECT
        Currency,
        ProviderName,
        COUNT(*)    AS TransactionCount,
        SUM(Amount) AS TotalAmount
    FROM dbo.Transactions
    WHERE TransactionDate >= @StartDate
      AND TransactionDate < @EndDate
    GROUP BY Currency, ProviderName
    ORDER BY Currency, ProviderName;
END