using System;
using Npgsql;

namespace Factory.Wpf
{
    internal static class Db
    {
        private const string ConnectionString = "Host=localhost;Port=5432;Database=production_logistics;Username=postgres;Password='1011';Timeout=5;Command Timeout=12";

        public static Database Create() => new Database(ConnectionString);

        public static string ErrorMessage(Exception error)
        {
            var postgres = error as PostgresException;
            if (postgres != null)
            {
                switch (postgres.SqlState)
                {
                    case "23505": return "Запись с таким уникальным значением уже существует.";
                    case "23503": return "Запись используется в других данных или связанная запись уже удалена.";
                    case "23514": return "Проверьте значения и допустимые диапазоны. Ограничение PostgreSQL: " + postgres.ConstraintName;
                    case "22003": return "Число выходит за допустимые пределы.";
                    case "42P01": return "В базе отсутствуют таблицы проекта. Выполните Database/01_schema.sql в Query Tool pgAdmin.";
                    case "28P01": return "PostgreSQL отклонил пароль. Проверьте Username и Password в строке подключения Data/Db.cs и пересоберите приложение.";
                    case "3D000": return "Указанная база отсутствует. Создайте её в pgAdmin и выполните скрипт схемы.";
                    case "40P01":
                    case "40001": return "Обнаружено параллельное изменение. Обновите список и повторите операцию.";
                }
                return postgres.MessageText;
            }
            if (error is NpgsqlException)
            {
                if (error.Message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Укажите пароль PostgreSQL в строке подключения Data/Db.cs и пересоберите приложение.";
                return "Связь с PostgreSQL недоступна. Проверьте адрес, порт и состояние сервера.";
            }
            return error.Message;
        }
    }
}
