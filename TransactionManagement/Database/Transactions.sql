CREATE TABLE dbo.Transactions
(
    Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
    TransactionId   NVARCHAR(100)  NOT NULL,
    ProviderName    NVARCHAR(50)   NOT NULL,
    TransactionDate DATETIME2      NOT NULL,
    Amount          DECIMAL(18,2)  NOT NULL,
    Currency        NVARCHAR(10)   NOT NULL,
    Description     NVARCHAR(500)  NULL,
    CreatedAtUtc    DATETIME2      NOT NULL DEFAULT SYSUTCDATETIME(),

    CONSTRAINT UQ_Provider_TransactionId UNIQUE (ProviderName, TransactionId)
);