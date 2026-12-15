using System;
using System.Data;
using System.Linq;
using Npgsql;

namespace Factory.Wpf
{
    internal sealed class Database
    {
        private readonly string connectionString;

        public Database(string connectionString)
        {
            this.connectionString = connectionString;
        }

        public DataTable Read(string sql, params object[] values)
        {
            return Run(session => session.Read(sql, values));
        }

        public void Write(string sql, params object[] values)
        {
            Run(session => session.Write(sql, values));
        }

        public T Run<T>(Func<Session, T> action, bool transactional = false)
        {
            using (var connection = new NpgsqlConnection(connectionString))
            {
                connection.Open();
                if (!transactional)
                    return action(new Session(connection, null));

                using (var transaction = connection.BeginTransaction())
                {
                    var result = action(new Session(connection, transaction));
                    transaction.Commit();
                    return result;
                }
            }
        }

        internal sealed class Session
        {
            private readonly NpgsqlConnection connection;
            private readonly NpgsqlTransaction transaction;

            public Session(NpgsqlConnection connection, NpgsqlTransaction transaction)
            {
                this.connection = connection;
                this.transaction = transaction;
            }

            private NpgsqlCommand Command(string sql, object[] values)
            {
                var command = new NpgsqlCommand(sql, connection, transaction);
                foreach (var value in values)
                    command.Parameters.Add(new NpgsqlParameter { Value = value ?? DBNull.Value });
                return command;
            }

            public DataTable Read(string sql, params object[] values)
            {
                using (var command = Command(sql, values))
                using (var reader = command.ExecuteReader())
                {
                    var table = new DataTable();
                    table.Load(reader);
                    return table;
                }
            }

            public DataRow One(string sql, params object[] values)
            {
                return Read(sql, values).AsEnumerable().SingleOrDefault()
                    ?? throw new InvalidOperationException("Запись больше недоступна. Обновите список.");
            }

            public int Write(string sql, params object[] values)
            {
                using (var command = Command(sql, values))
                    return command.ExecuteNonQuery();
            }

            public T Value<T>(string sql, params object[] values)
            {
                using (var command = Command(sql, values))
                    return (T)command.ExecuteScalar();
            }
        }
    }
}
