CREATE TYPE [dbo].[TransactionInputType] AS TABLE
(
	TransactionId NVARCHAR(100) NOT NULL,
	ProviderName NVARCHAR(50) NOT NULL,
	TransactionDate DATETIME2 NOT NULL,
	Amount DECIMAL(18,2) NOT NULL,
	Currency NVARCHAR(10) NOT NULL,
	Description NVARCHAR(500) NULL
);