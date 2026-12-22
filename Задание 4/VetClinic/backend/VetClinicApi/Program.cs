using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;

// Создание приложения
var builder = WebApplication.CreateBuilder(args);

// Настройка авторизации через Cookie
builder.Services.AddAuthentication(
    CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "VetClinic4";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode=401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode=403; return Task.CompletedTask; };
});

// Подключение системы проверки прав пользователей
builder.Services.AddAuthorization();

var app = builder.Build();

if (args.Contains("--setup"))
{
    await Orders.Setup(builder.Configuration.GetConnectionString("VetClinic")!);
    Console.WriteLine("База готова");
    return;
}

app.Use(async (context, next) =>
{
    try { await next(); }
    catch (SqlException ex) when (!context.Response.HasStarted)
    {
        Console.WriteLine(ex.Message);
        context.Response.StatusCode = 500;
        await context.Response.WriteAsJsonAsync("Ошибка базы данных. Проверьте подключение и настройку задания 4.");
    }
});

Orders.Register(app);
app.MapPost("/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok();
});

// Подключение пользовательского интерфейса
app.UseDefaultFiles();
app.UseStaticFiles();

// Проверка авторизации и прав пользователя
app.UseAuthentication();
app.UseAuthorization();


// Проверка подключения к базе данных
app.MapGet("/db-check", async () =>
{
    // Получение строки подключения из appsettings.json
    string connectionString = builder.Configuration.GetConnectionString("VetClinic")!;

    try
    {
        // Создание подключения к SQL Server
        using (SqlConnection connection = new SqlConnection(connectionString))
        {
            await connection.OpenAsync();
        }

        return (IResult)Results.Ok("Подключение к VetClinic успешно!");
    }
    catch (Exception)
    {
        return (IResult)Results.Problem("Ошибка подключения");
    }
});

// Получение списка услуг, поиск, фильтрация и сортировка
app.MapGet("/services", async (string? search, decimal? minPrice, decimal? maxPrice) =>
{
    // Получение строки подключения
    string connectionString = builder.Configuration.GetConnectionString("VetClinic")!;

    List<object> services = new List<object>(); // Список для хранения услуг

    try
    {
        // Создание подключения к SQL Server
        using (SqlConnection connection = new SqlConnection(connectionString))
        {
            await connection.OpenAsync();

            // SQL-запрос для получения, поиска, фильтрации и сортировки услуг
            string query = "SELECT serviceId, title, price FROM Services " +
                           "WHERE (@search IS NULL OR title LIKE @search) " +
                           "AND (@minPrice IS NULL OR price >= @minPrice) " +
                           "AND (@maxPrice IS NULL OR price <= @maxPrice) " +
                           "ORDER BY price ASC";

            // Создание SQL-команды
            using (SqlCommand command = new SqlCommand(query, connection))
            {
                // Передача поискового значения в SQL-запрос
                command.Parameters.Add("@search", System.Data.SqlDbType.NVarChar, 150).Value =
                    string.IsNullOrWhiteSpace(search) ? (object)DBNull.Value : "%" + search + "%";

                // Минимальная цена
                var minParameter = command.Parameters.Add("@minPrice", System.Data.SqlDbType.Decimal);
                minParameter.Precision = 10;
                minParameter.Scale = 2;
                minParameter.Value = minPrice.HasValue ? (object)minPrice.Value : DBNull.Value;

                // Максимальная цена
                var maxParameter = command.Parameters.Add("@maxPrice", System.Data.SqlDbType.Decimal);
                maxParameter.Precision = 10;
                maxParameter.Scale = 2;
                maxParameter.Value = maxPrice.HasValue ? (object)maxPrice.Value : DBNull.Value;

                // Выполнение запроса и получение результатов
                using (SqlDataReader reader = await command.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync()) // Чтение записей из таблицы Services
                    {
                        // Добавление полученной услуги в список
                        services.Add(new
                        {
                            serviceId = reader.GetInt32(0),
                            title = reader.GetString(1),
                            price = reader.GetDecimal(2)
                        });
                    }
                }
            }
        }

        return (IResult)Results.Ok(services);
    }
    catch (Exception)
    {
        return (IResult)Results.Problem("Ошибка получения услуг");
    }
});

// Авторизация пользователя
app.MapPost("/login", async (LoginRequest request, HttpContext context) =>
{
    // Проверка заполнения полей
    if (!Validation.CheckLogin(request.Name, request.Password))
    {
        return Results.BadRequest("Заполните все поля");
    }

    // Получение строки подключения
    string connectionString = builder.Configuration.GetConnectionString("VetClinic")!;

    try
    {
        // Создание хеша пароля
        string passwordHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(request.Password)));

        using SqlConnection connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        // Поиск пользователя в базе данных по логину
        string query = "SELECT userId, login, role, passwordHash FROM Users " + "WHERE login = @login";
        
        using SqlCommand command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@login", request.Name);
        
        using SqlDataReader reader = await command.ExecuteReaderAsync();
        
        if (!await reader.ReadAsync())
        {
            return Results.Json(
                new { message = "Пользователь не найден" }, statusCode: 401); 
        }

        // Получение хеша пароля из базы данных
        string savedPasswordHash = reader.GetString(3);

        bool valid = savedPasswordHash.Length == 64
            ? string.Equals(savedPasswordHash, passwordHash, StringComparison.OrdinalIgnoreCase)
            : !savedPasswordHash.StartsWith("demo_hash_") &&
              new PasswordHasher<string>().VerifyHashedPassword(request.Name, savedPasswordHash, request.Password)
                != PasswordVerificationResult.Failed;
        if (!valid)
            return Results.Json(new { message = "Неверный пароль" }, statusCode: 401);

        // Получение данных пользователя
        int userId = reader.GetInt32(0);
        string login = reader.GetString(1);
        string role = reader.GetString(2);

        // Сохранение информации о пользователе
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Name, login),
            new Claim(ClaimTypes.Role, role)
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        await context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

        return Results.Ok(new
        {
            message = "Авторизация успешна!",
            userId,
            login,
            role
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine(ex.Message);
        return Results.Problem("Ошибка авторизации");
    }
});

// Получение информации об авторизованном пользователе
app.MapGet("/me", (HttpContext context) =>
{
    // Проверка авторизации
    if (context.User.Identity?.IsAuthenticated != true)
    {
        return Results.Unauthorized();
    }

    // Получение данных пользователя из Cookie
    return Results.Ok(new
    {
        userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier),
        login = context.User.Identity.Name,
        role = context.User.FindFirstValue(ClaimTypes.Role)
    });
});

// Получение услуги по её идентификатору
app.MapGet("/services/{id:int}", async (int id) =>
{
    // Получение строки подключения
    string connectionString = builder.Configuration.GetConnectionString("VetClinic")!;

    try
    {
        using SqlConnection connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        // Поиск услуги по ID
        string query = "SELECT serviceId, title, price FROM Services " + "WHERE serviceId = @id";

        using SqlCommand command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@id", id);

        using SqlDataReader reader = await command.ExecuteReaderAsync();

        // Проверка существования услуги
        if (!await reader.ReadAsync())
        {
            return Results.NotFound("Услуга не найдена");
        }

        // Возвращение данных услуги
        return Results.Ok(new
        {
            serviceId = reader.GetInt32(0),
            title = reader.GetString(1),
            price = reader.GetDecimal(2)
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine(ex.Message);
        return Results.Problem("Ошибка получения услуги");
    }
});

// Обновление услуги
app.MapPut("/services/{id:int}", async (int id, UpdateServiceRequest request) =>
{
    if (!Validation.CheckService(request.Title, request.Price))
    {
        return Results.BadRequest("Введите название и корректную цену услуги");
    }

    // Получение строки подключения
    string connectionString = builder.Configuration.GetConnectionString("VetClinic")!;

    try
    {
        using SqlConnection connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        // SQL-запрос для обновления услуги
        string query = "UPDATE Services SET title = @title, price = @price " + "WHERE serviceId = @id";

        using SqlCommand command = new SqlCommand(query, connection);

        // Передача новых данных
        command.Parameters.AddWithValue("@title", request.Title.Trim());
        command.Parameters.AddWithValue("@price", request.Price);
        command.Parameters.AddWithValue("@id", id);

        // Выполнение запроса
        int rows = await command.ExecuteNonQueryAsync();

        if (rows == 0)
        {
            return Results.NotFound("Услуга не найдена");
        }

        return Results.Ok("Услуга успешно обновлена");
    }
    catch (Exception ex)
    {
        Console.WriteLine(ex.Message);
        return Results.Problem("Ошибка обновления услуги");
    }
})
.RequireAuthorization(p => p.RequireRole("Admin"));

// Получение животных авторизованного пользователя
app.MapGet("/pets", async (HttpContext context) =>
{
    // Получение идентификатора пользователя
    int userId = int.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // Получение строки подключения
    string connectionString = builder.Configuration.GetConnectionString("VetClinic")!;

    try
    {
        using SqlConnection connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        // Поиск животных текущего пользователя
        string query = "SELECT p.petId, p.name, p.breed FROM Pets p " +
                       "JOIN Users u ON p.clientId = u.clientId " +
                       "WHERE u.userId = @userId";

        using SqlCommand command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@userId", userId);

        List<object> pets = new List<object>();

        using SqlDataReader reader = await command.ExecuteReaderAsync();

        // Добавление животных в список
        while (await reader.ReadAsync())
        {
            pets.Add(new
            {
                petId = reader.GetInt32(0),
                name = reader.GetString(1),
                breed = reader.GetString(2)
            });
        }

        return Results.Ok(pets);
    }
    catch (Exception ex)
    {
        Console.WriteLine(ex.Message);
        return Results.Problem("Ошибка получения животных");
    }
})
.RequireAuthorization(p => p.RequireRole("User"));

// Получение списка ветеринаров
app.MapGet("/vets", async () =>
{
    // Получение строки подключения
    string connectionString = builder.Configuration.GetConnectionString("VetClinic")!;

    try
    {
        using SqlConnection connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        // Получение ветеринаров из базы данных
        string query = "SELECT vetId, fullName, specialization FROM Vets";

        using SqlCommand command = new SqlCommand(query, connection);
        using SqlDataReader reader = await command.ExecuteReaderAsync();

        List<object> vets = new List<object>();

        // Добавление ветеринаров в список
        while (await reader.ReadAsync())
        {
            vets.Add(new
            {
                vetId = reader.GetInt32(0),
                fullName = reader.GetString(1),
                specialization = reader.GetString(2)
            });
        }

        return Results.Ok(vets);
    }
    catch (Exception ex)
    {
        Console.WriteLine(ex.Message);
        return Results.Problem("Ошибка получения ветеринаров");
    }
})
.RequireAuthorization(p => p.RequireRole("User"));

// Проверка свободного времени ветеринара
app.MapGet("/check-time", async (int vetId, DateOnly date, TimeOnly time) =>
{
    // Получение строки подключения
    string connectionString = builder.Configuration.GetConnectionString("VetClinic")!;

    try
    {
        using SqlConnection connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        // Поиск записи на выбранную дату и время
        string query = "SELECT COUNT(*) FROM Visits " +
                       "WHERE vetId = @vetId AND visitDate = @date " +
                       "AND visitTime = @time";

        using SqlCommand command = new SqlCommand(query, connection);

        command.Parameters.AddWithValue("@vetId", vetId);
        command.Parameters.AddWithValue("@date", date.ToDateTime(TimeOnly.MinValue));
        command.Parameters.AddWithValue("@time", time.ToTimeSpan());

        // Получение количества записей
        int count = Convert.ToInt32(await command.ExecuteScalarAsync());

        if (count > 0)
        {
            return Results.Ok("Время занято. Выберите другое");
        }

        return Results.Ok("Время свободно");
    }
    catch (Exception ex)
    {
        Console.WriteLine(ex.Message);
        return Results.Problem("Ошибка проверки времени");
    }
})
.RequireAuthorization(p => p.RequireRole("User"));

// Добавление услуги в корзину
app.MapPost("/cart", async (AddToCartRequest request, HttpContext context) =>
{
    // Получение идентификатора пользователя
    int userId = int.Parse(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    if (request.PetId <= 0 || request.ServiceId <= 0 || request.VetId <= 0)
    {
        return Results.BadRequest("Выберите животное, услугу и ветеринара");
    }

    if (request.VisitDate.ToDateTime(request.VisitTime) <= DateTime.Now)
    {
        return Results.BadRequest("Выберите будущую дату и время");
    }
    string connectionString = builder.Configuration.GetConnectionString("VetClinic")!;

    try
    {
        using SqlConnection connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        using SqlTransaction transaction = connection.BeginTransaction();

        using SqlCommand command = new SqlCommand();
        command.Connection = connection;
        command.Transaction = transaction;

        // Передача данных
        command.Parameters.AddWithValue("@userId", userId);
        command.Parameters.AddWithValue("@petId", request.PetId);
        command.Parameters.AddWithValue("@serviceId", request.ServiceId);
        command.Parameters.AddWithValue("@vetId", request.VetId);
        command.Parameters.AddWithValue("@date",
            request.VisitDate.ToDateTime(TimeOnly.MinValue));
        command.Parameters.AddWithValue("@time",
            request.VisitTime.ToTimeSpan());

        // Проверка принадлежности животного пользователю
        command.CommandText = @"SELECT COUNT(*) FROM Pets p
            JOIN Users u ON p.clientId = u.clientId
            WHERE p.petId = @petId AND u.userId = @userId";

        if (Convert.ToInt32(await command.ExecuteScalarAsync()) == 0)
        {
            return Results.BadRequest("Животное не найдено");
        }

        // Проверка существования услуги и ветеринара
        command.CommandText = @"SELECT COUNT(*) FROM Services
            WHERE serviceId = @serviceId
            AND EXISTS (SELECT 1 FROM Vets WHERE vetId = @vetId)";

        if (Convert.ToInt32(await command.ExecuteScalarAsync()) == 0)
        {
            return Results.BadRequest("Услуга или ветеринар не найдены");
        }

        // Проверка свободного времени
        command.CommandText = @"SELECT COUNT(*) FROM Visits
            WITH (UPDLOCK, HOLDLOCK)
            WHERE vetId = @vetId AND visitDate = @date
            AND visitTime = @time";

        if (Convert.ToInt32(await command.ExecuteScalarAsync()) > 0)
        {
            return Results.BadRequest("Время занято. Выберите другое");
        }

        // Проверка наличия услуги в корзине
        command.CommandText = @"SELECT COUNT(*) FROM CartItems c WITH (UPDLOCK,HOLDLOCK)
            JOIN Visits v ON v.visitId=c.visitId
            WHERE c.userId = @userId AND c.petId = @petId AND c.serviceId = @serviceId
            AND v.visitTime IS NOT NULL AND (v.visitDate > CAST(GETDATE() AS date) OR
            (v.visitDate = CAST(GETDATE() AS date) AND v.visitTime > CAST(GETDATE() AS time)))";

        if (Convert.ToInt32(await command.ExecuteScalarAsync()) > 0)
        {
            return Results.BadRequest("Услуга уже находится в корзине");
        }

        // Создание записи на приём
        command.CommandText = @"INSERT INTO Visits
            (petId, vetId, visitDate, visitTime, paymentStatus)
            OUTPUT INSERTED.visitId
            VALUES (@petId, @vetId, @date, @time, N'Ожидание')";

        int visitId = Convert.ToInt32(await command.ExecuteScalarAsync());

        command.Parameters.AddWithValue("@visitId", visitId);

        // Добавление услуги к приёму
        command.CommandText = @"INSERT INTO VisitServices
            (visitId, serviceId, factPrice)
            OUTPUT INSERTED.visitServiceId
            SELECT @visitId, serviceId, price
            FROM Services WHERE serviceId = @serviceId";

        int visitServiceId = Convert.ToInt32(
            await command.ExecuteScalarAsync());

        command.Parameters.AddWithValue("@visitServiceId", visitServiceId);

        // Добавление услуги в корзину
        command.CommandText = @"UPDATE CartItems SET visitId=@visitId, visitServiceId=@visitServiceId, quantity=1
            WHERE userId=@userId AND petId=@petId AND serviceId=@serviceId";
        if (await command.ExecuteNonQueryAsync() == 0)
        {
            command.CommandText = @"INSERT INTO CartItems
            (userId, petId, serviceId, visitId, visitServiceId, quantity)
            VALUES (@userId, @petId, @serviceId, @visitId, @visitServiceId, 1)";

            await command.ExecuteNonQueryAsync();
        }

        // Сохранение всех изменений
        transaction.Commit();

        return Results.Ok("Услуга добавлена в корзину");
    }
    catch (Exception ex)
    {
        Console.WriteLine(ex.Message);
        return Results.Problem("Ошибка добавления услуги в корзину");
    }
})
.RequireAuthorization(p => p.RequireRole("User"));

app.MapGet("/cart", async (HttpContext context) =>
{
    if (!int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out int userId))
        return Results.Unauthorized();

    try
    {
        using var connection = new SqlConnection(builder.Configuration.GetConnectionString("VetClinic"));
        await connection.OpenAsync();

        string query = @"SELECT s.title, p.name, d.fullName, v.visitDate, v.visitTime, vs.factPrice, c.quantity, c.cartItemId
            FROM CartItems c
            JOIN Services s ON s.serviceId = c.serviceId
            JOIN Pets p ON p.petId = c.petId
            JOIN Visits v ON v.visitId = c.visitId AND v.petId = p.petId
            JOIN Vets d ON d.vetId = v.vetId
            JOIN VisitServices vs ON vs.visitServiceId = c.visitServiceId AND vs.visitId = v.visitId
            WHERE c.userId = @userId AND v.visitTime IS NOT NULL
              AND (v.visitDate > CAST(GETDATE() AS date) OR
              (v.visitDate = CAST(GETDATE() AS date) AND v.visitTime > CAST(GETDATE() AS time)))
            ORDER BY c.cartItemId DESC";

        using var command = new SqlCommand(query, connection);
        command.Parameters.AddWithValue("@userId", userId);
        using var reader = await command.ExecuteReaderAsync();
        var items = new List<object>();

        while (await reader.ReadAsync())
        {
            items.Add(new
            {
                title = reader.GetString(0),
                pet = reader.GetString(1),
                vet = reader.GetString(2),
                date = reader.GetDateTime(3).ToString("dd.MM.yyyy"),
                time = reader.IsDBNull(4) ? null : reader.GetTimeSpan(4).ToString(@"hh\:mm"),
                price = reader.GetDecimal(5),
                quantity = reader.GetInt32(6),
                cartItemId = reader.GetInt32(7)
            });
        }
        return Results.Ok(items);
    }
    catch (SqlException ex)
    {
        Console.WriteLine(ex.Message);
        return Results.Problem("Не удалось загрузить корзину");
    }
}).RequireAuthorization(p => p.RequireRole("User"));

// Запуск приложения
app.Run();


public class LoginRequest
{
    public string Name { get; set; } = "";
    public string Password { get; set; } = "";
}

public class UpdateServiceRequest
{
    public string Title { get; set; } = "";
    public decimal Price { get; set; }
}

public class AddToCartRequest
{   
    public int PetId { get; set; }
    public int ServiceId { get; set; }
    public int VetId { get; set; }
    public DateOnly VisitDate { get; set; }
    public TimeOnly VisitTime { get; set; }
}

