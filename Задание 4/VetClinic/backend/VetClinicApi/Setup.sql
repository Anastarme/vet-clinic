SET XACT_ABORT ON;
IF COL_LENGTH('dbo.Visits', 'visitTime') IS NULL
    THROW 50001, N'Выберите базу VetClinic после выполнения заданий 1 и 2.', 1;

BEGIN TRANSACTION;

IF OBJECT_ID('dbo.CK_Users_Role4', 'C') IS NULL
BEGIN
    DECLARE @name sysname;

    SELECT @name = name
    FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.Users')
      AND COL_NAME(parent_object_id, parent_column_id) = 'role'
      AND is_system_named = 1;

    IF @name IS NOT NULL
    BEGIN
        DECLARE @sql nvarchar(300) = N'ALTER TABLE dbo.Users DROP CONSTRAINT ' + QUOTENAME(@name);
        EXEC(@sql);
    END;

    ALTER TABLE dbo.Users ADD CONSTRAINT CK_Users_Role4
        CHECK (role IN ('Admin', 'Vet', 'User', 'Manager'));
END;

IF OBJECT_ID('dbo.Orders','U') IS NULL
    CREATE TABLE dbo.Orders (
        orderId INT IDENTITY PRIMARY KEY,
        userId INT NOT NULL REFERENCES dbo.Users(userId),
        createdAt DATETIME2 NOT NULL DEFAULT SYSDATETIME(),
        status NVARCHAR(30) NOT NULL DEFAULT N'Новый'
            CHECK (status IN (N'Новый',N'В работе',N'Выполнен'))
    );

IF OBJECT_ID('dbo.OrderItems','U') IS NULL
    CREATE TABLE dbo.OrderItems (
        orderItemId INT IDENTITY PRIMARY KEY,
        orderId INT NOT NULL REFERENCES dbo.Orders(orderId),
        visitServiceId INT NOT NULL UNIQUE REFERENCES dbo.VisitServices(visitServiceId),
        title NVARCHAR(150) NOT NULL,
        price DECIMAL(10,2) NOT NULL,
        quantity INT NOT NULL CHECK(quantity > 0)
    );

COMMIT;
