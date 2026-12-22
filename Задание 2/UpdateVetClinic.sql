USE VetClinic;
GO

IF COL_LENGTH('dbo.Visits', 'visitTime') IS NULL
BEGIN
    ALTER TABLE dbo.Visits
    ADD visitTime TIME(0) NULL;
END;
GO

UPDATE Users
SET passwordHash = CONVERT(VARCHAR(64),
    HASHBYTES('SHA2_256', 'AdminTest2027'), 2)
WHERE login = 'admin'
AND passwordHash = 'demo_hash_admin';

UPDATE Users
SET login = 'glukhanova',
    passwordHash = CONVERT(VARCHAR(64),
    HASHBYTES('SHA2_256', 'UserTest2027'), 2)
WHERE login = 'petrov'
AND passwordHash = 'demo_hash_user';
GO