// Класс для проверки введённых данных
public static class Validation
{
    // Проверка заполнения логина и пароля
    public static bool CheckLogin(string login, string password)
    {
        return !string.IsNullOrWhiteSpace(login) &&
               !string.IsNullOrWhiteSpace(password);
    }

    // Проверка названия и стоимости услуги
    public static bool CheckService(string title, decimal price)
    {
        return !string.IsNullOrWhiteSpace(title) && price > 0;
    }
}