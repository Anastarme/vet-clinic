USE VetClinic;
GO

CREATE TABLE Clients (
    clientId INT IDENTITY(1,1) PRIMARY KEY,
    fullName NVARCHAR(150) NOT NULL,
    Address NVARCHAR(255) NOT NULL
);

CREATE TABLE ClientPhones (
    phoneId INT IDENTITY(1,1) PRIMARY KEY,
    clientId INT NOT NULL FOREIGN KEY REFERENCES Clients(clientId),
    phone NVARCHAR(30) NOT NULL
);

CREATE TABLE Species (
    speciesId INT IDENTITY(1,1) PRIMARY KEY,
    Name NVARCHAR(80) NOT NULL
);

CREATE TABLE Pets (
    petId INT IDENTITY(1,1) PRIMARY KEY,
    clientId INT NOT NULL FOREIGN KEY REFERENCES Clients(clientId),
    speciesId INT NOT NULL FOREIGN KEY REFERENCES Species(speciesId),
    name NVARCHAR(100) NOT NULL,
    breed NVARCHAR(100) NOT NULL
);

CREATE TABLE Vets (
    vetId INT IDENTITY(1,1) PRIMARY KEY,
    fullName NVARCHAR(150) NOT NULL,
    specialization NVARCHAR(100) NOT NULL
);

CREATE TABLE Services (
    serviceId INT IDENTITY(1,1) PRIMARY KEY,
    title NVARCHAR(150) NOT NULL,
    price DECIMAL(10, 2) NOT NULL
);

CREATE TABLE Visits (
    visitId INT IDENTITY(1,1) PRIMARY KEY,
    petId INT NOT NULL FOREIGN KEY REFERENCES Pets(petId),
    vetId INT NOT NULL FOREIGN KEY REFERENCES Vets(vetId),
    visitDate DATE NOT NULL,
    paymentStatus NVARCHAR(50) NOT NULL
);

CREATE TABLE VisitServices (
    visitServiceId INT IDENTITY(1,1) PRIMARY KEY,
    visitId INT NOT NULL FOREIGN KEY REFERENCES Visits(visitId),
    serviceId INT NOT NULL FOREIGN KEY REFERENCES Services(serviceId),
    factPrice DECIMAL(10, 2) NOT NULL
);

CREATE TABLE Users (
    userId INT IDENTITY(1,1) PRIMARY KEY,
    clientId INT NULL FOREIGN KEY REFERENCES Clients(clientId),
    login NVARCHAR(100) NOT NULL UNIQUE,
    passwordHash NVARCHAR(256) NOT NULL,
    role NVARCHAR(30) NOT NULL DEFAULT N'User'
        CHECK (role IN (N'Admin', N'Vet', N'User'))
);

CREATE TABLE CartItems (
    cartItemId INT IDENTITY(1,1) PRIMARY KEY,
    userId INT NOT NULL FOREIGN KEY REFERENCES Users(userId) ON DELETE CASCADE,
    petId INT NULL,
    serviceId INT NOT NULL,
    visitId INT NULL,
    visitServiceId INT NULL,
    quantity INT NOT NULL DEFAULT 1 CHECK (quantity > 0),
    CONSTRAINT UQ_CartItems_User_Pet_Service UNIQUE (userId, petId, serviceId)
);
GO

INSERT INTO Clients (fullName, Address) VALUES
(N'Петров Иван', N'ул. Ленина, 10'),
(N'Ташкинова Екатерина', N'ул. Мира, 22'),
(N'Зайцев Александер', N'ул. Космонавтов, 15'),
(N'Ковалев Олег', N'ул. Тверская, 5');

INSERT INTO ClientPhones (clientId, phone) VALUES
(1, N'+7-999-222-3344'),
(2, N'+7-222-333-4455'),
(3, N'+7-878-211-6644'),
(4, N'+7-666-555-6677');

INSERT INTO Species (Name) VALUES
(N'кот'),
(N'собака'),
(N'кошка'),
(N'попугай');

INSERT INTO Pets (clientId, speciesId, name, breed) VALUES
(1, 1, N'Барсик', N'британская'),
(2, 2, N'Рекс', N'овчарка'),
(3, 3, N'Мурка', N'сфинкс'),
(4, 4, N'Кеша', N'волнистый');

INSERT INTO Vets (fullName, specialization) VALUES
(N'Орлов А.В.', N'терапевт'),
(N'Морозова Е.С.', N'хирург'),
(N'Соколова Д.И.', N'орнитолог');

INSERT INTO Services (title, price) VALUES
(N'Осмотр', 1500.00),
(N'Вакцинация', 2000.00),
(N'УЗИ', 2500.00),
(N'Чистка ушей', 700.00),
(N'Осмотр (экзотика)', 1200.00);

INSERT INTO Visits (petId, vetId, visitDate, paymentStatus) VALUES
(1, 1, '2026-02-01', N'Оплачен'),
(2, 2, '2026-02-01', N'Оплачен'),
(3, 1, '2026-02-02', N'Оплачен'),
(4, 3, '2026-02-03', N'Ожидание');

INSERT INTO VisitServices (visitId, serviceId, factPrice) VALUES
(1, 1, 1500.00),
(1, 2, 2000.00),
(2, 3, 2500.00),
(3, 4, 700.00),
(4, 5, 1200.00);

INSERT INTO Users (clientId, login, passwordHash, role) VALUES
(NULL, N'admin', N'demo_hash_admin', N'Admin'),
(1, N'petrov', N'demo_hash_user', N'User');

INSERT INTO CartItems (userId, petId, serviceId, visitId, visitServiceId, quantity)
SELECT 
    u.userId,
    p.petId,
    vs.serviceId,
    v.visitId,
    vs.visitServiceId,
    1
FROM Users u
JOIN Pets p ON p.clientId = u.clientId
JOIN Visits v ON v.petId = p.petId
JOIN VisitServices vs ON vs.visitId = v.visitId
WHERE u.userId = 2
  AND vs.visitServiceId = 2;
GO