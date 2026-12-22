using Xunit;

namespace VetClinicTests;

public class UnitTest1
{
    // Тест 1. Проверка авторизации с пустым паролем
    [Fact]
    public void CheckLogin_EmptyPassword_ReturnsFalse()
    {
        string login = "admin";
        string password = "";

        bool result = Validation.CheckLogin(login, password);
        
        Assert.False(result); // Ожидается отрицательный результат
    }

    // Тест 2. Проверка услуги с отрицательной ценой
    [Fact]
    public void CheckService_NegativePrice_ReturnsFalse()
    {
        string title = "Осмотр";
        decimal price = -100;

        bool result = Validation.CheckService(title, price);
        
        Assert.False(result);
    }
}