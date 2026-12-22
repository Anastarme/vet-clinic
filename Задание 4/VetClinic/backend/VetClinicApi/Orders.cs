using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using System.Security.Claims;

public static class Orders
{
    static string connectionString = "";

    public static async Task Setup(string connection)
    {
        using var db = new SqlConnection(connection);
        await db.OpenAsync();
        string sql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Setup.sql"));
        using var command = new SqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();

        command.CommandText = "SELECT COUNT(*) FROM Users WHERE role='Manager'";
        if (Convert.ToInt32(await command.ExecuteScalarAsync()) != 0) return;
        var password = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));
        var hash = new PasswordHasher<string>().HashPassword("manager", password);
        command.CommandText = "INSERT INTO Users(login,passwordHash,role) VALUES('manager',@hash,'Manager')";
        command.Parameters.AddWithValue("@hash", hash);
        await command.ExecuteNonQueryAsync();
        Console.WriteLine("Новая учебная учётная запись manager. Сохраните пароль: " + password);
    }

    public static void Register(WebApplication app)
    {
        connectionString = app.Configuration.GetConnectionString("VetClinic")!;
        app.MapPost("/services", AddService).RequireAuthorization(p => p.RequireRole("Admin"));
        app.MapPost("/orders", Checkout).RequireAuthorization(p => p.RequireRole("User"));
        app.MapGet("/orders", ListOrders).RequireAuthorization(p => p.RequireRole("Admin", "Manager"));
        app.MapPut("/orders/{id:int}", Update).RequireAuthorization(p => p.RequireRole("Admin", "Manager"));
    }

    static async Task<IResult> AddService(UpdateServiceRequest service)
    {
        if (!Validation.CheckService(service.Title, service.Price))
            return Results.BadRequest("Проверьте название и цену услуги");
        using var db = new SqlConnection(connectionString);
        await db.OpenAsync();
        using var command = new SqlCommand("INSERT INTO Services(title,price) VALUES(@title,@price)",db);
        command.Parameters.AddWithValue("@title",service.Title.Trim());
        command.Parameters.AddWithValue("@price",service.Price);
        await command.ExecuteNonQueryAsync();
        return Results.Ok("Услуга добавлена");
    }

    static async Task<IResult> Checkout(ClaimsPrincipal user, int[] cartIds)
    {
        int userId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (cartIds.Length == 0) return Results.BadRequest("Корзина пуста");
        using var db = new SqlConnection(connectionString);
        await db.OpenAsync();
        using var tx = db.BeginTransaction(System.Data.IsolationLevel.Serializable);
        using var cmd = new SqlCommand(@"SELECT c.cartItemId, c.visitServiceId, s.title, vs.factPrice, c.quantity
            FROM CartItems c WITH (UPDLOCK)
            JOIN Services s ON s.serviceId=c.serviceId
            JOIN VisitServices vs ON vs.visitServiceId=c.visitServiceId AND vs.visitId=c.visitId AND vs.serviceId=c.serviceId
            JOIN Visits v ON v.visitId=vs.visitId AND v.petId=c.petId
            JOIN Pets p ON p.petId=v.petId JOIN Users u ON u.clientId=p.clientId AND u.userId=c.userId
            WHERE c.userId=@user AND v.visitTime IS NOT NULL
            AND (v.visitDate>@today OR (v.visitDate=@today AND v.visitTime>@time))", db, tx);
        var now = DateTime.Now;
        cmd.Parameters.AddWithValue("@user",userId);
        cmd.Parameters.AddWithValue("@today",now.Date);
        cmd.Parameters.AddWithValue("@time",now.TimeOfDay);
        var items = new List<(int Id,int Visit,string Title,decimal Price,int Quantity)>();
        using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync())
                items.Add((r.GetInt32(0),r.GetInt32(1),r.GetString(2),r.GetDecimal(3),r.GetInt32(4)));

        if (items.Count == 0 || !items.Select(i=>i.Id).Order().SequenceEqual(cartIds.Order()))
            return Results.Conflict("Корзина изменилась. Откройте её заново.");

        cmd.CommandText = "INSERT INTO Orders(userId) OUTPUT INSERTED.orderId VALUES(@user)";
        int id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        foreach (var item in items)
        {
            cmd.Parameters.Clear();
            cmd.CommandText = @"INSERT INTO OrderItems(orderId,visitServiceId,title,price,quantity)
                VALUES(@order,@visit,@title,@price,@quantity)";
            cmd.Parameters.AddWithValue("@order",id);
            cmd.Parameters.AddWithValue("@visit",item.Visit);
            cmd.Parameters.AddWithValue("@title",item.Title);
            cmd.Parameters.AddWithValue("@price",item.Price);
            cmd.Parameters.AddWithValue("@quantity",item.Quantity);
            await cmd.ExecuteNonQueryAsync();
            cmd.CommandText = "DELETE FROM CartItems WHERE cartItemId=@item AND userId=@user";
            cmd.Parameters.AddWithValue("@item",item.Id);
            cmd.Parameters.AddWithValue("@user",userId);
            await cmd.ExecuteNonQueryAsync();
        }
        tx.Commit();
        return Results.Ok(new { orderId=id, total=items.Sum(i=>i.Price*i.Quantity) });
    }

    static async Task<IResult> ListOrders()
    {
        using var db = new SqlConnection(connectionString);
        await db.OpenAsync();
        using var cmd = new SqlCommand(@"SELECT o.orderId, o.status, c.fullName, i.title, i.price, i.quantity,
            p.name, d.fullName, v.visitDate, v.visitTime, v.visitId
            FROM Orders o JOIN Users u ON u.userId=o.userId JOIN Clients c ON c.clientId=u.clientId
            JOIN OrderItems i ON i.orderId=o.orderId JOIN VisitServices vs ON vs.visitServiceId=i.visitServiceId
            JOIN Visits v ON v.visitId=vs.visitId JOIN Pets p ON p.petId=v.petId JOIN Vets d ON d.vetId=v.vetId
            ORDER BY o.orderId DESC, i.orderItemId",db);
        using var r = await cmd.ExecuteReaderAsync();
        var rows = new List<object>();
        while (await r.ReadAsync())
            rows.Add(new {
                id=r.GetInt32(0), status=r.GetString(1), client=r.GetString(2), title=r.GetString(3),
                price=r.GetDecimal(4), quantity=r.GetInt32(5), pet=r.GetString(6), vet=r.GetString(7),
                date=r.GetDateTime(8).ToString("yyyy-MM-dd"), time=r.GetTimeSpan(9).ToString(@"hh\:mm"),
                visitId=r.GetInt32(10)
            });
        return Results.Ok(rows);
    }

    public record Change(string Status, int? VisitId, DateTime? Start);

    static async Task<IResult> Update(int id, Change change, ClaimsPrincipal user)
    {
        if (change.Status is not ("Новый" or "В работе" or "Выполнен"))
            return Results.BadRequest("Выберите статус заказа");
        using var db = new SqlConnection(connectionString);
        await db.OpenAsync();
        using var tx = db.BeginTransaction();
        using var cmd = new SqlCommand("UPDATE Orders SET status=@status WHERE orderId=@id",db,tx);
        cmd.Parameters.AddWithValue("@id",id);
        cmd.Parameters.AddWithValue("@status",change.Status);
        if (await cmd.ExecuteNonQueryAsync()==0) return Results.NotFound("Заказ не найден");
        if (change.VisitId != null || change.Start != null)
        {
            if (!user.IsInRole("Admin")) return Results.Forbid();
            if (change.VisitId == null || change.Start is not DateTime start || start <= DateTime.Now ||
                start.Ticks % TimeSpan.TicksPerMinute != 0)
                return Results.BadRequest("Выберите будущую дату и время");
            cmd.Parameters.AddWithValue("@visit",change.VisitId.Value);
            cmd.Parameters.AddWithValue("@date",start.Date);
            cmd.Parameters.AddWithValue("@time",start.TimeOfDay);
            cmd.CommandText = @"SELECT v.vetId FROM Visits v JOIN VisitServices vs ON vs.visitId=v.visitId
                JOIN OrderItems i ON i.visitServiceId=vs.visitServiceId WHERE i.orderId=@id AND v.visitId=@visit";
            var vet = await cmd.ExecuteScalarAsync();
            if (vet == null) return Results.NotFound("Запись не найдена в этом заказе");
            cmd.Parameters.AddWithValue("@vet",vet);
            cmd.CommandText = @"SELECT COUNT(*) FROM Visits WITH (UPDLOCK,HOLDLOCK)
                WHERE vetId=@vet AND visitDate=@date AND visitTime=@time AND visitId<>@visit";
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync())>0)
                return Results.Conflict("Время занято. Выберите другое.");
            cmd.CommandText = "UPDATE Visits SET visitDate=@date,visitTime=@time WHERE visitId=@visit";
            await cmd.ExecuteNonQueryAsync();
        }
        tx.Commit();
        return Results.Ok("Заказ изменён");
    }
}
