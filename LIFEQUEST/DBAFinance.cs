using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace LIFEQUEST
{
    public static class DBAFinance
    {
        private static readonly string DbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LifeQuest", "lifequest.db");

        private static string ConnectionString => $"Data Source={DbPath}";

        private static SqliteConnection Open()
        {
            var conn = new SqliteConnection(ConnectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;";
            cmd.ExecuteNonQuery();
            return conn;
        }

        private static void Exec(SqliteConnection conn, string sql)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        private static long Scalar(SqliteConnection conn, string sql)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar());
        }

        // ---------- Правила финансов: единое место проверок ----------
        private static InvalidOperationException Rule(string message) => new(message);

        private static void CheckAmount(long cents)
        {
            if (cents <= 0) throw Rule("Сумма должна быть больше нуля.");
            if (cents > 100_000_000_000L) throw Rule("Сумма слишком большая.");
        }

        // Единое правило дат: не позже сегодняшнего дня (и для создания, и для правки)
        private static void CheckDate(DateTime date)
        {
            if (date.Date > DateTime.Today)
                throw Rule("Дата не может быть в будущем. Выбери сегодняшнюю или более раннюю дату.");
        }

        private static long CountOf(SqliteConnection conn, SqliteTransaction tx, string sql, long id)
        {
            using var c = conn.CreateCommand();
            c.Transaction = tx;
            c.CommandText = sql;
            c.Parameters.AddWithValue("$id", id);
            return Convert.ToInt64(c.ExecuteScalar());
        }

        private static void RequireEnvelope(SqliteConnection conn, SqliteTransaction tx, int? id, string role)
        {
            if (id is not int i ||
                CountOf(conn, tx, "SELECT COUNT(*) FROM Envelopes WHERE Id = $id AND IsArchived = 0", i) == 0)
                throw Rule($"{role}: конверт не найден или уже закрыт.");
        }

        private static void RequireAccount(SqliteConnection conn, SqliteTransaction tx, int? id, string role,
                                           bool allowHidden = false)
        {
            string sql = allowHidden
                ? "SELECT COUNT(*) FROM Accounts WHERE Id = $id"
                : "SELECT COUNT(*) FROM Accounts WHERE Id = $id AND IsHidden = 0";
            if (id is not int i || CountOf(conn, tx, sql, i) == 0)
                throw Rule($"{role}: счёт не найден или скрыт.");
        }

        private static void RequireCategory(SqliteConnection conn, SqliteTransaction tx, int? id)
        {
            if (id is int i && CountOf(conn, tx, "SELECT COUNT(*) FROM Categories WHERE Id = $id", i) == 0)
                throw Rule("Категория не найдена.");
        }

        // Кто сейчас в минусе (конверты и счета). Сравниваем «до» и «после»,
        // чтобы старые проблемы в данных не блокировали новые операции.
        private static HashSet<string> NegativeSet(SqliteConnection conn, SqliteTransaction tx)
        {
            var set = new HashSet<string>();
            using var c = conn.CreateCommand();
            c.Transaction = tx;
            c.CommandText = @"
                SELECT 'конверт «' || e.Name || '»' FROM Envelopes e
                WHERE COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE ToEnvelopeId = e.Id), 0)
                    - COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE FromEnvelopeId = e.Id), 0) < 0
                UNION ALL
                SELECT 'счёт «' || a.Name || '»' FROM Accounts a
                WHERE a.OpeningCents
                    + COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE AccountId = a.Id AND Type = 0), 0)
                    - COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE AccountId = a.Id AND Type IN (1, 3)), 0)
                    + COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE ToAccountId = a.Id AND Type = 3), 0) < 0";
            using var r = c.ExecuteReader();
            while (r.Read()) set.Add(r.GetString(0));
            return set;
        }

        // template содержит {0}: название того, что ушло бы в минус
        private static void EnsureNoNewNegative(SqliteConnection conn, SqliteTransaction tx,
                                                HashSet<string> before, string template)
        {
            foreach (var n in NegativeSet(conn, tx))
                if (!before.Contains(n)) throw Rule(string.Format(template, n));
        }

        private static void InsertTx(SqliteConnection conn, SqliteTransaction tx, FinanceTransaction t)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"INSERT INTO Transactions
                (Date, AmountCents, Type, FromEnvelopeId, ToEnvelopeId, CategoryId, Comment, AccountId, ToAccountId)
                VALUES ($d, $a, $t, $f, $to, $c, $m, $acc, $toacc)";
            bool hasAccount = t.Type is TransactionType.Income or TransactionType.Expense;
            cmd.Parameters.AddWithValue("$d", t.Date.ToString("s"));
            cmd.Parameters.AddWithValue("$a", t.AmountCents);
            cmd.Parameters.AddWithValue("$t", (int)t.Type);
            cmd.Parameters.AddWithValue("$f", (object?)t.FromEnvelopeId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$to", (object?)t.ToEnvelopeId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$c", (object?)t.CategoryId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$m", t.Comment ?? "");
            cmd.Parameters.AddWithValue("$acc", hasAccount ? (object?)t.AccountId ?? DBNull.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$toacc", DBNull.Value);
            cmd.ExecuteNonQuery();
        }

        // ---------- Инициализация ----------
        public static void Init()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);
            BackupCopy("lifequest.backup-before-income.db");
            BackupCopy("lifequest.backup-before-accounts.db");

            using var conn = Open();

            Exec(conn, @"
                CREATE TABLE IF NOT EXISTS Envelopes (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL,
                    Icon TEXT NOT NULL,
                    Color TEXT NOT NULL,
                    GoalCents INTEGER NULL,
                    IsSystem INTEGER NOT NULL DEFAULT 0,
                    IsArchived INTEGER NOT NULL DEFAULT 0
                );
                CREATE TABLE IF NOT EXISTS Categories (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL UNIQUE
                );
                CREATE TABLE IF NOT EXISTS Transactions (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Date TEXT NOT NULL,
                    AmountCents INTEGER NOT NULL,
                    Type INTEGER NOT NULL,
                    FromEnvelopeId INTEGER NULL REFERENCES Envelopes(Id),
                    ToEnvelopeId INTEGER NULL REFERENCES Envelopes(Id),
                    CategoryId INTEGER NULL REFERENCES Categories(Id),
                    Comment TEXT NOT NULL DEFAULT ''
                );");

            if (Scalar(conn, "SELECT COUNT(*) FROM Envelopes") == 0)
            {
                Exec(conn, @"
                    INSERT INTO Envelopes (Name, Icon, Color, IsSystem) VALUES
                        ('Нераспределённое', 'box-arrow-left', '#9AA0A6', 1),
                        ('Расходы', 'finance', '#3AC4FF', 1);");
            }

            Exec(conn, @"
                INSERT OR IGNORE INTO Categories (Name) VALUES
                    ('Еда'), ('Продукты'), ('Магазин'), ('Вкусняшки'), ('Рестораны и кафе'),
                    ('Транспорт'), ('Такси'), ('Бензин'), ('Авто'),
                    ('Жильё'), ('Коммунальные услуги'), ('Интернет'), ('Мобильная связь'), ('Дом и быт'),
                    ('Одежда'), ('Обувь'), ('Красота'), ('Техника'),
                    ('Аптека'), ('Лекарства'), ('Здоровье'), ('Спорт'),
                    ('Развлечения'), ('Подписки'), ('Путешествия'), ('Подарки'),
                    ('Образование'), ('Дети'), ('Животные'), ('Кредиты и долги'),
                    ('Другое');");

            Exec(conn, @"
                UPDATE Envelopes SET Icon='box-arrow-left' WHERE IsSystem=1 AND Name='Нераспределённое' AND Icon NOT GLOB '[a-z]*';
                UPDATE Envelopes SET Icon='finance' WHERE IsSystem=1 AND Name='Расходы' AND Icon NOT GLOB '[a-z]*';
                UPDATE Envelopes SET Icon='piggy-bank-fill' WHERE IsSystem=0 AND Icon NOT GLOB '[a-z]*';");

            Migrate(conn);
        }

        // ---------- Резервная копия и миграции ----------
        private static void BackupCopy(string fileName)
        {
            if (!File.Exists(DbPath)) return;
            var bak = Path.Combine(Path.GetDirectoryName(DbPath)!, fileName);
            if (!File.Exists(bak)) File.Copy(DbPath, bak);
        }

        private static bool HasColumn(SqliteConnection conn, string table, string column) =>
            Scalar(conn, $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'") > 0;

        // Миграции только добавляют. Каждый шаг безопасно повторяется.
        private static void Migrate(SqliteConnection conn)
        {
            long version = Scalar(conn, "PRAGMA user_version");

            // v1: источники дохода
            if (version < 1)
            {
                if (!HasColumn(conn, "Transactions", "SourceId"))
                    Exec(conn, "ALTER TABLE Transactions ADD COLUMN SourceId INTEGER NULL");
                if (!HasColumn(conn, "Transactions", "IncomeId"))
                    Exec(conn, "ALTER TABLE Transactions ADD COLUMN IncomeId INTEGER NULL");

                Exec(conn, @"CREATE TABLE IF NOT EXISTS IncomeSources (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL,
                    Icon TEXT NOT NULL,
                    Color TEXT NOT NULL,
                    IsHidden INTEGER NOT NULL DEFAULT 0,
                    SortOrder INTEGER NOT NULL DEFAULT 0
                );");

                if (Scalar(conn, "SELECT COUNT(*) FROM IncomeSources") == 0)
                {
                    Exec(conn, @"INSERT INTO IncomeSources (Name, Icon, Color, SortOrder) VALUES
                        ('Зарплата',       'finance',         '#3AFF78', 1),
                        ('Подработка',     'diagram-3-fill',  '#3AC4FF', 2),
                        ('Подарок',        'gift-fill',       '#FF3AA8', 3),
                        ('Возврат',        'arrow-clockwise', '#FCFF3A', 4),
                        ('Продажа вещей',  'gold',            '#FF8A3A', 5),
                        ('Другое',         'star-fill',       '#9AA0A6', 6);");
                }
                Exec(conn, "PRAGMA user_version = 1");
            }

            // v2: счета (Карта, Наличные)
            if (version < 2)
            {
                if (!HasColumn(conn, "Transactions", "AccountId"))
                    Exec(conn, "ALTER TABLE Transactions ADD COLUMN AccountId INTEGER NULL");
                if (!HasColumn(conn, "Transactions", "ToAccountId"))
                    Exec(conn, "ALTER TABLE Transactions ADD COLUMN ToAccountId INTEGER NULL");

                Exec(conn, @"CREATE TABLE IF NOT EXISTS Accounts (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL,
                    Kind TEXT NOT NULL,
                    Color TEXT NOT NULL,
                    IsHidden INTEGER NOT NULL DEFAULT 0,
                    IsDefault INTEGER NOT NULL DEFAULT 0,
                    SortOrder INTEGER NOT NULL DEFAULT 0,
                    OpeningCents INTEGER NOT NULL DEFAULT 0
                );");

                if (Scalar(conn, "SELECT COUNT(*) FROM Accounts") == 0)
                {
                    // Все существующие деньги (операции без счёта) кладутся на «Карту».
                    // Это не новые деньги: сумма по счетам = сумма по конвертам.
                    Exec(conn, @"
                        INSERT INTO Accounts (Name, Kind, Color, IsDefault, SortOrder, OpeningCents) VALUES
                            ('Карта', 'card', '#3AC4FF', 1, 1,
                             (SELECT COALESCE(SUM(CASE Type WHEN 0 THEN AmountCents WHEN 1 THEN -AmountCents ELSE 0 END), 0)
                              FROM Transactions WHERE AccountId IS NULL));
                        INSERT INTO Accounts (Name, Kind, Color, IsDefault, SortOrder, OpeningCents) VALUES
                            ('Наличные', 'cash', '#3AFF78', 0, 2, 0);");
                }
                Exec(conn, "PRAGMA user_version = 2");
            }
        }

        // ---------- Конверты ----------
        public static List<Envelope> GetEnvelopes(bool includeArchived = false)
        {
            var list = new List<Envelope>();
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT e.Id, e.Name, e.Icon, e.Color, e.GoalCents, e.IsSystem, e.IsArchived,
                    COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE ToEnvelopeId = e.Id), 0)
                  - COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE FromEnvelopeId = e.Id), 0)
                FROM Envelopes e
                WHERE $all = 1 OR e.IsArchived = 0
                ORDER BY e.IsSystem DESC, e.Id";
            cmd.Parameters.AddWithValue("$all", includeArchived ? 1 : 0);

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new Envelope
                {
                    Id = r.GetInt32(0),
                    Name = r.GetString(1),
                    Icon = r.GetString(2),
                    Color = r.GetString(3),
                    GoalCents = r.IsDBNull(4) ? null : r.GetInt64(4),
                    IsSystem = r.GetInt32(5) == 1,
                    IsArchived = r.GetInt32(6) == 1,
                    BalanceCents = r.GetInt64(7)
                });
            }
            return list;
        }

        public static List<Category> GetCategories()
        {
            var list = new List<Category>();
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, Name FROM Categories ORDER BY (Name = 'Другое'), Name";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new Category { Id = r.GetInt32(0), Name = r.GetString(1) });
            return list;
        }

        public static void AddEnvelope(string name, string icon, string color, long? goalCents)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO Envelopes (Name, Icon, Color, GoalCents)
                                VALUES ($n, $i, $c, $g)";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$i", icon);
            cmd.Parameters.AddWithValue("$c", color);
            cmd.Parameters.AddWithValue("$g", (object?)goalCents ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }

        public static void UpdateEnvelope(int id, string name, string icon, string color, long? goalCents)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"UPDATE Envelopes SET Name = $n, Icon = $i, Color = $c, GoalCents = $g
                                WHERE Id = $id AND IsSystem = 0";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$i", icon);
            cmd.Parameters.AddWithValue("$c", color);
            cmd.Parameters.AddWithValue("$g", (object?)goalCents ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        public static void SetGoal(int id, long? goalCents)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Envelopes SET GoalCents = $g WHERE Id = $id";
            cmd.Parameters.AddWithValue("$g", (object?)goalCents ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        public static void ArchiveEnvelope(int id)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Envelopes SET IsArchived = 1 WHERE Id = $id AND IsSystem = 0";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        // ---------- Операции ----------
        private const string TxCols =
            "Id, Date, AmountCents, Type, FromEnvelopeId, ToEnvelopeId, CategoryId, Comment, SourceId, IncomeId, AccountId, ToAccountId";

        private static FinanceTransaction ReadTx(SqliteDataReader r) => new()
        {
            Id = r.GetInt32(0),
            Date = DateTime.Parse(r.GetString(1)),
            AmountCents = r.GetInt64(2),
            Type = (TransactionType)r.GetInt32(3),
            FromEnvelopeId = r.IsDBNull(4) ? null : r.GetInt32(4),
            ToEnvelopeId = r.IsDBNull(5) ? null : r.GetInt32(5),
            CategoryId = r.IsDBNull(6) ? null : r.GetInt32(6),
            Comment = r.GetString(7),
            SourceId = r.IsDBNull(8) ? null : r.GetInt32(8),
            IncomeId = r.IsDBNull(9) ? null : r.GetInt32(9),
            AccountId = r.IsDBNull(10) ? null : r.GetInt32(10),
            ToAccountId = r.IsDBNull(11) ? null : r.GetInt32(11)
        };

        public static void AddTransaction(FinanceTransaction t)
        {
            CheckAmount(t.AmountCents);
            CheckDate(t.Date);

            using var conn = Open();
            using var tx = conn.BeginTransaction();

            switch (t.Type)
            {
                case TransactionType.Expense:
                    RequireEnvelope(conn, tx, t.FromEnvelopeId, "Откуда списать");
                    RequireAccount(conn, tx, t.AccountId, "Чем оплачено");
                    RequireCategory(conn, tx, t.CategoryId);
                    if (t.ToEnvelopeId != null) throw Rule("У расхода не бывает конверта назначения.");
                    break;

                case TransactionType.Transfer:
                    RequireEnvelope(conn, tx, t.FromEnvelopeId, "Откуда");
                    RequireEnvelope(conn, tx, t.ToEnvelopeId, "Куда");
                    if (t.FromEnvelopeId == t.ToEnvelopeId) throw Rule("Откуда и куда должны отличаться.");
                    break;

                default:
                    throw Rule("Доход и перевод между счетами сохраняются отдельными методами.");
            }

            var before = NegativeSet(conn, tx);
            InsertTx(conn, tx, t);
            EnsureNoNewNegative(conn, tx, before, "Не хватает денег: {0} ушёл бы в минус. Операция не сохранена.");
            tx.Commit();
        }

        // История конверта
        public static List<FinanceTransaction> GetHistory(int envelopeId)
        {
            var list = new List<FinanceTransaction>();
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"SELECT {TxCols} FROM Transactions
                                 WHERE FromEnvelopeId = $id OR ToEnvelopeId = $id
                                 ORDER BY Date DESC, Id DESC";
            cmd.Parameters.AddWithValue("$id", envelopeId);
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(ReadTx(r));
            return list;
        }

        // Все операции (включая переводы между счетами)
        public static List<FinanceTransaction> GetAllHistory()
        {
            var list = new List<FinanceTransaction>();
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {TxCols} FROM Transactions ORDER BY Date DESC, Id DESC";
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(ReadTx(r));
            return list;
        }

        // ---------- Правка и удаление операций ----------
        public static FinanceTransaction? GetTransaction(int id)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {TxCols} FROM Transactions WHERE Id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            using var r = cmd.ExecuteReader();
            return r.Read() ? ReadTx(r) : null;
        }

        // Меняет дату, сумму, категорию, комментарий и счёт. Либо всё, либо ничего.
        public static void UpdateTransaction(FinanceTransaction t)
        {
            CheckAmount(t.AmountCents);
            CheckDate(t.Date);

            using var conn = Open();
            using var tx = conn.BeginTransaction();

            TransactionType kind;
            bool isAllocation;
            using (var c = conn.CreateCommand())
            {
                c.Transaction = tx;
                c.CommandText = "SELECT Type, IncomeId FROM Transactions WHERE Id = $id";
                c.Parameters.AddWithValue("$id", t.Id);
                using var r = c.ExecuteReader();
                if (!r.Read()) throw Rule("Операция не найдена: возможно, она уже удалена.");
                kind = (TransactionType)r.GetInt32(0);
                isAllocation = !r.IsDBNull(1);
            }

            if (isAllocation)
                throw Rule("Это распределение дохода. Его нельзя менять отдельно: измени сам доход или удали эту операцию.");

            if (kind == TransactionType.Expense)
            {
                RequireAccount(conn, tx, t.AccountId, "Чем оплачено", allowHidden: true);
                RequireCategory(conn, tx, t.CategoryId);
            }
            else if (kind == TransactionType.Income)
            {
                RequireAccount(conn, tx, t.AccountId, "Куда зачислено", allowHidden: true);

                using var c = conn.CreateCommand();
                c.Transaction = tx;
                c.CommandText = "SELECT COALESCE(SUM(AmountCents), 0) FROM Transactions WHERE IncomeId = $id";
                c.Parameters.AddWithValue("$id", t.Id);
                long allocated = Convert.ToInt64(c.ExecuteScalar());
                if (t.AmountCents < allocated)
                    throw Rule($"Сумма дохода не может быть меньше уже распределённой ({Money.Format(allocated)}).");
            }

            var before = NegativeSet(conn, tx);

            using (var u = conn.CreateCommand())
            {
                u.Transaction = tx;
                u.CommandText = @"UPDATE Transactions
                                  SET Date = $d, AmountCents = $a, Comment = $m,
                                      CategoryId = CASE WHEN Type = 1 THEN $c ELSE CategoryId END,
                                      AccountId = CASE WHEN Type IN (0, 1) THEN $acc ELSE AccountId END
                                  WHERE Id = $id";
                u.Parameters.AddWithValue("$d", t.Date.ToString("s"));
                u.Parameters.AddWithValue("$a", t.AmountCents);
                u.Parameters.AddWithValue("$m", t.Comment ?? "");
                u.Parameters.AddWithValue("$c", (object?)t.CategoryId ?? DBNull.Value);
                u.Parameters.AddWithValue("$acc", (object?)t.AccountId ?? DBNull.Value);
                u.Parameters.AddWithValue("$id", t.Id);
                u.ExecuteNonQuery();
            }

            EnsureNoNewNegative(conn, tx, before, "После изменения {0} ушёл бы в минус. Изменение не сохранено.");
            tx.Commit();
        }

        // Удаляет операцию. У дохода удаляются и связанные переводы-распределения.
        public static void DeleteTransaction(int id)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();

            if (CountOf(conn, tx, "SELECT COUNT(*) FROM Transactions WHERE Id = $id", id) == 0)
                throw Rule("Операция не найдена: возможно, она уже удалена.");

            var before = NegativeSet(conn, tx);

            using (var d = conn.CreateCommand())
            {
                d.Transaction = tx;
                d.CommandText = "DELETE FROM Transactions WHERE IncomeId = $id; DELETE FROM Transactions WHERE Id = $id";
                d.Parameters.AddWithValue("$id", id);
                d.ExecuteNonQuery();
            }

            EnsureNoNewNegative(conn, tx, before, "После удаления {0} ушёл бы в минус. Операция не удалена.");
            tx.Commit();
        }

        // ---------- Счета ----------
        // Баланс = старт + доходы − расходы − переводы со счёта + переводы на счёт.
        // Переводы между конвертами (Type 2) счета не затрагивают.
        public static List<Account> GetAccounts(bool includeHidden)
        {
            var list = new List<Account>();
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT a.Id, a.Name, a.Kind, a.Color, a.IsHidden, a.IsDefault, a.OpeningCents,
                    a.OpeningCents
                  + COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE AccountId = a.Id AND Type = 0), 0)
                  - COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE AccountId = a.Id AND Type IN (1, 3)), 0)
                  + COALESCE((SELECT SUM(AmountCents) FROM Transactions WHERE ToAccountId = a.Id AND Type = 3), 0)
                FROM Accounts a
                WHERE $all = 1 OR a.IsHidden = 0
                ORDER BY a.SortOrder, a.Id";
            cmd.Parameters.AddWithValue("$all", includeHidden ? 1 : 0);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new Account
                {
                    Id = r.GetInt32(0),
                    Name = r.GetString(1),
                    Kind = r.GetString(2),
                    Color = r.GetString(3),
                    IsHidden = r.GetInt32(4) == 1,
                    IsDefault = r.GetInt32(5) == 1,
                    OpeningCents = r.GetInt64(6),
                    BalanceCents = r.GetInt64(7)
                });
            return list;
        }

        // Сколько денег было до включения счетов (то, что должно сойтись со стартовыми остатками)
        public static long RequiredOpeningCents()
        {
            using var conn = Open();
            return Scalar(conn, @"SELECT COALESCE(SUM(CASE Type WHEN 0 THEN AmountCents WHEN 1 THEN -AmountCents ELSE 0 END), 0)
                                  FROM Transactions WHERE AccountId IS NULL");
        }

        public static void SaveAccounts(List<(int Id, string Name, long Opening)> items)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            foreach (var (id, name, opening) in items)
            {
                using var c = conn.CreateCommand();
                c.Transaction = tx;
                c.CommandText = "UPDATE Accounts SET Name = $n, OpeningCents = $o WHERE Id = $id";
                c.Parameters.AddWithValue("$n", name);
                c.Parameters.AddWithValue("$o", opening);
                c.Parameters.AddWithValue("$id", id);
                c.ExecuteNonQuery();
            }
            tx.Commit();
        }

        public static void AddAccount(string name, string kind, string color)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO Accounts (Name, Kind, Color, SortOrder)
                                VALUES ($n, $k, $c, COALESCE((SELECT MAX(SortOrder) FROM Accounts), 0) + 1)";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$k", kind);
            cmd.Parameters.AddWithValue("$c", color);
            cmd.ExecuteNonQuery();
        }

        public static void SetAccountHidden(int id, bool hidden)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Accounts SET IsHidden = $h WHERE Id = $id AND IsDefault = 0";
            cmd.Parameters.AddWithValue("$h", hidden ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        // Перевод между счетами: конверты не меняются, это не доход и не расход
        public static void AddAccountTransfer(DateTime date, long cents, int fromAccountId, int toAccountId, string note)
        {
            CheckAmount(cents);
            CheckDate(date);
            if (fromAccountId == toAccountId) throw Rule("Откуда и куда должны отличаться.");

            using var conn = Open();
            using var tx = conn.BeginTransaction();

            RequireAccount(conn, tx, fromAccountId, "Откуда");
            RequireAccount(conn, tx, toAccountId, "Куда");

            var before = NegativeSet(conn, tx);

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT INTO Transactions
                    (Date, AmountCents, Type, FromEnvelopeId, ToEnvelopeId, CategoryId, Comment, AccountId, ToAccountId)
                    VALUES ($d, $a, $t, NULL, NULL, NULL, $m, $f, $to)";
                cmd.Parameters.AddWithValue("$d", date.ToString("s"));
                cmd.Parameters.AddWithValue("$a", cents);
                cmd.Parameters.AddWithValue("$t", (int)TransactionType.AccountTransfer);
                cmd.Parameters.AddWithValue("$m", note ?? "");
                cmd.Parameters.AddWithValue("$f", fromAccountId);
                cmd.Parameters.AddWithValue("$to", toAccountId);
                cmd.ExecuteNonQuery();
            }

            EnsureNoNewNegative(conn, tx, before, "Не хватает денег: {0} ушёл бы в минус. Перевод не сохранён.");
            tx.Commit();
        }

        // ---------- Источники дохода ----------
        public static List<IncomeSource> GetIncomeSources(bool includeHidden)
        {
            var list = new List<IncomeSource>();
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT Id, Name, Icon, Color, IsHidden FROM IncomeSources
                                WHERE $all = 1 OR IsHidden = 0 ORDER BY SortOrder, Id";
            cmd.Parameters.AddWithValue("$all", includeHidden ? 1 : 0);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new IncomeSource
                {
                    Id = r.GetInt32(0),
                    Name = r.GetString(1),
                    Icon = r.GetString(2),
                    Color = r.GetString(3),
                    IsHidden = r.GetInt32(4) == 1
                });
            return list;
        }

        public static void AddIncomeSource(string name, string icon, string color)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT INTO IncomeSources (Name, Icon, Color, SortOrder)
                                VALUES ($n, $i, $c, COALESCE((SELECT MAX(SortOrder) FROM IncomeSources), 0) + 1)";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$i", icon);
            cmd.Parameters.AddWithValue("$c", color);
            cmd.ExecuteNonQuery();
        }

        public static void UpdateIncomeSource(int id, string name, string icon, string color)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE IncomeSources SET Name = $n, Icon = $i, Color = $c WHERE Id = $id";
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$i", icon);
            cmd.Parameters.AddWithValue("$c", color);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        public static void SetIncomeSourceHidden(int id, bool hidden)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE IncomeSources SET IsHidden = $h WHERE Id = $id";
            cmd.Parameters.AddWithValue("$h", hidden ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        // ---------- Доход с распределением ----------
        // Одна транзакция SQLite. Доход записывается один раз и один раз попадает на выбранный счёт.
        // Переводы-распределения счёт не трогают.
        public static void AddIncome(DateTime date, long cents, IncomeSource source, string note,
                             List<(int EnvelopeId, long Cents)> allocations, int accountId)
        {
            CheckAmount(cents);
            CheckDate(date);

            long allocSum = 0;
            foreach (var (_, a) in allocations)
            {
                if (a < 0) throw Rule("Сумма распределения не может быть отрицательной.");
                allocSum += a;
            }
            if (allocSum > cents)
                throw Rule($"Распределено больше, чем сумма дохода, на {Money.Format(allocSum - cents)}.");

            using var conn = Open();
            using var tx = conn.BeginTransaction();

            long Run(string sql, Action<SqliteCommand> bind)
            {
                using var c = conn.CreateCommand();
                c.Transaction = tx;
                c.CommandText = sql;
                bind(c);
                return Convert.ToInt64(c.ExecuteScalar());
            }

            if (CountOf(conn, tx, "SELECT COUNT(*) FROM IncomeSources WHERE Id = $id", source.Id) == 0)
                throw Rule("Источник дохода не найден.");
            RequireAccount(conn, tx, accountId, "Куда зачислить");

            long unassignedId = Run(
                "SELECT Id FROM Envelopes WHERE IsSystem = 1 AND Name = 'Нераспределённое'", _ => { });

            foreach (var (envId, amount) in allocations)
                if (amount > 0 && envId != unassignedId)
                    RequireEnvelope(conn, tx, envId, "Конверт распределения");

            var before = NegativeSet(conn, tx);

            long incomeId = Run(@"INSERT INTO Transactions
                    (Date, AmountCents, Type, FromEnvelopeId, ToEnvelopeId, CategoryId, Comment, SourceId, AccountId)
                    VALUES ($d, $a, $t, NULL, $to, NULL, $m, $s, $acc);
                    SELECT last_insert_rowid();",
                c =>
                {
                    c.Parameters.AddWithValue("$d", date.ToString("s"));
                    c.Parameters.AddWithValue("$a", cents);
                    c.Parameters.AddWithValue("$t", (int)TransactionType.Income);
                    c.Parameters.AddWithValue("$to", unassignedId);
                    c.Parameters.AddWithValue("$m", note ?? "");
                    c.Parameters.AddWithValue("$s", source.Id);
                    c.Parameters.AddWithValue("$acc", accountId);
                });

            foreach (var (envId, amount) in allocations)
            {
                if (amount <= 0 || envId == unassignedId) continue;

                Run(@"INSERT INTO Transactions
                        (Date, AmountCents, Type, FromEnvelopeId, ToEnvelopeId, CategoryId, Comment, IncomeId)
                        VALUES ($d, $a, $t, $f, $to, NULL, $m, $i);
                        SELECT last_insert_rowid();",
                    c =>
                    {
                        c.Parameters.AddWithValue("$d", date.ToString("s"));
                        c.Parameters.AddWithValue("$a", amount);
                        c.Parameters.AddWithValue("$t", (int)TransactionType.Transfer);
                        c.Parameters.AddWithValue("$f", unassignedId);
                        c.Parameters.AddWithValue("$to", envId);
                        c.Parameters.AddWithValue("$m", "Распределение дохода: " + source.Name);
                        c.Parameters.AddWithValue("$i", incomeId);
                    });
            }

            EnsureNoNewNegative(conn, tx, before, "Доход не сохранён: {0} ушёл бы в минус.");
            tx.Commit();
        }

        public static Dictionary<int, long> GetAllocatedByIncome()
        {
            var d = new Dictionary<int, long>();
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT IncomeId, SUM(AmountCents) FROM Transactions
                                WHERE IncomeId IS NOT NULL GROUP BY IncomeId";
            using var r = cmd.ExecuteReader();
            while (r.Read()) d[r.GetInt32(0)] = r.GetInt64(1);
            return d;
        }

        public static List<(string Name, long Cents)> GetAllocations(int incomeId)
        {
            var list = new List<(string, long)>();
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT e.Name, t.AmountCents FROM Transactions t
                                JOIN Envelopes e ON e.Id = t.ToEnvelopeId
                                WHERE t.IncomeId = $id ORDER BY t.Id";
            cmd.Parameters.AddWithValue("$id", incomeId);
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add((r.GetString(0), r.GetInt64(1)));
            return list;
        }
    }
}