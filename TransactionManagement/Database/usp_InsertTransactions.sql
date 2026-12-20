CREATE OR ALTER PROCEDURE dbo.usp_InsertTransactions
	@Transactions dbo.TransactionInputType READONLY
AS
BEGIN
	SET NOCOUNT ON;

	INSERT INTO dbo.Transactions
		(TransactionId, ProviderName, TransactionDate, Amount, Currency, Description)
	SELECT
		incoming.TransactionId,
		incoming.ProviderName,
		incoming.TransactionDate,
		incoming.Amount,
		incoming.Currency,
		incoming.Description
	FROM @Transactions AS incoming
	WHERE NOT EXISTS
	(
		SELECT 1
		FROM dbo.Transactions AS existing
		WHERE existing.ProviderName = incoming.ProviderName
		  AND existing.TransactionId = incoming.TransactionId
	);

	SELECT @@ROWCOUNT AS Inserted;
END
