using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;

namespace Factory.Wpf
{
    internal sealed class Accounts
    {
        private const int Iterations = 600000;
        private readonly Database database;

        public Accounts(Database database)
        {
            this.database = database;
        }

        public bool IsEmpty()
        {
            return database.Run(s => !s.Value<bool>("SELECT EXISTS (SELECT 1 FROM app_user)"));
        }

        public User SignIn(string login, string password)
        {
            return database.Run(s =>
            {
                var rows = s.Read(@"SELECT u.id,u.login,u.salt,u.password_hash,r.role_code
                    FROM app_user u LEFT JOIN user_role r ON r.user_id=u.id
                    WHERE u.login=$1 AND u.active", login.Trim().ToLowerInvariant()).Rows;
                if (rows.Count == 0)
                    throw new InvalidOperationException("Проверьте логин и пароль.");

                var row = rows[0];
                byte[] expected = (byte[])row["password_hash"];
                byte[] actual = Hash(password, (byte[])row["salt"]);
                var difference = 0;
                for (int i = 0; i < expected.Length; i++)
                    difference |= actual[i] ^ expected[i];
                if (difference != 0)
                    throw new InvalidOperationException("Проверьте логин и пароль.");
                return new User((int)row["id"], (string)row["login"],
                    rows.Cast<DataRow>().Select(r => r.Field<string>("role_code")));
            });
        }

        public void Bootstrap(string login, string password)
        {
            Save(null, login, password, new[] { "admin" }, true, null);
        }

        public void Save(User actor, string login, string password, string[] roles, bool active, int? id)
        {
            login = login.Trim().ToLowerInvariant();
            if (login.Length < 3 || (!id.HasValue && password.Length < 8) ||
                (password.Length > 0 && password.Length < 8) || roles.Length == 0)
                throw new InvalidOperationException("Укажите логин от 3 символов, пароль от 8 символов и хотя бы одну роль.");
            if (actor == null && (id.HasValue || !active || !roles.SequenceEqual(new[] { "admin" })))
                throw new InvalidOperationException("Первой создаётся учётная запись администратора.");

            byte[] salt = null;
            byte[] hash = null;
            if (password.Length > 0)
            {
                salt = new byte[16];
                using (var random = RandomNumberGenerator.Create())
                    random.GetBytes(salt);
                hash = Hash(password, salt);
            }
            database.Run(s =>
            {
                s.Write("SELECT pg_advisory_xact_lock(810420)");
                if (actor == null)
                {
                    if (s.Value<bool>("SELECT EXISTS (SELECT 1 FROM app_user)"))
                        throw new InvalidOperationException("Администратор уже создан. Войдите в систему.");
                }
                else
                {
                    actor.Require(s, "admin");
                    if (id == actor.Id && (!active || !roles.Contains("admin")))
                        throw new InvalidOperationException("Сохраните свою учётную запись активной с ролью администратора.");
                }

                int userId;
                if (id.HasValue)
                {
                    userId = id.Value;
                    if (s.Write("UPDATE app_user SET login=$1,active=$2 WHERE id=$3", login, active, userId) == 0)
                        throw new InvalidOperationException("Учётная запись отсутствует.");
                    if (hash != null)
                        s.Write("UPDATE app_user SET password_hash=$1,salt=$2 WHERE id=$3", hash, salt, userId);
                    s.Write("DELETE FROM user_role WHERE user_id=$1", userId);
                }
                else
                    userId = s.Value<int>(@"INSERT INTO app_user(login,password_hash,salt,active)
                        VALUES ($1,$2,$3,$4) RETURNING id", login, hash, salt, active);

                foreach (var role in roles)
                    s.Write("INSERT INTO user_role(user_id,role_code) VALUES ($1,$2)", userId, role);
                return userId;
            }, true);
        }

        private static byte[] Hash(string password, byte[] salt)
        {
            using (var derive = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256))
                return derive.GetBytes(32);
        }
    }

    internal sealed class User
    {
        private readonly HashSet<string> roles;

        public User(int id, string login, IEnumerable<string> roles)
        {
            Id = id;
            Login = login;
            this.roles = new HashSet<string>(roles);
        }

        public int Id { get; }
        public string Login { get; }

        public bool Can(string role)
        {
            return roles.Contains("admin") || roles.Contains(role);
        }

        public void Require(Database.Session session, string role)
        {
            if (!session.Value<bool>(@"SELECT EXISTS (SELECT 1 FROM app_user u JOIN user_role r ON r.user_id=u.id
                WHERE u.id=$1 AND u.active AND r.role_code IN ('admin',$2))", Id, role))
                throw new InvalidOperationException("Эта операция недоступна вашей учётной записи.");
        }
    }
}
