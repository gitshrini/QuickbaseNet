CREATE TABLE dbo.Projects
(
    Rid       BIGINT         NOT NULL PRIMARY KEY,
    Name      NVARCHAR(400)  NULL,
    Status    NVARCHAR(100)  NULL,
    Budget    DECIMAL(18, 2) NULL,
    Due       DATE           NULL,
    Modified  DATETIMEOFFSET NOT NULL
);

CREATE TABLE dbo.SyncState
(
    TableId      VARCHAR(32)    NOT NULL PRIMARY KEY,
    LastModified DATETIMEOFFSET NOT NULL
);

-- Run as an Entra admin on the database. Replace the name with your Function App's.
CREATE USER [func-quickbase-sync] FROM EXTERNAL PROVIDER;
ALTER ROLE db_datareader ADD MEMBER [func-quickbase-sync];
ALTER ROLE db_datawriter ADD MEMBER [func-quickbase-sync];
