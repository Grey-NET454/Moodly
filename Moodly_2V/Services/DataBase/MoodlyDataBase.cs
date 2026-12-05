using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using Moodly_2V.Models;

namespace Moodly_2V.Services.DataBase
{
    /// <summary>
    /// Единая локальная база SQLite для всего приложения.
    /// Открыта как статический синхронный слой, потому что все существующие
    /// сервисы (UserService, ThemeService, Motion, StorageService) обращаются к
    /// данным синхронно из конструкторов страниц.
    /// </summary>
    public static class MoodlyDataBase
    {
        private static readonly object _lock = new();

        private static bool _isInitialized;

        public static string DatabasePath => Path.Combine(
            FileSystem.AppDataDirectory,
            "Moodly.db"
        );

        // Создание и первоначальная настройка базы. Идемпотентна: реально
        // выполняется один раз за запуск процесса.
        public static void Initialize()
        {
            if (_isInitialized)
                return;

            lock (_lock)
            {
                if (_isInitialized)
                    return;

                using var connection = OpenConnection();

                var command = connection.CreateCommand();

                command.CommandText = @"

            CREATE TABLE IF NOT EXISTS Users
            (
                UserId INTEGER PRIMARY KEY AUTOINCREMENT,
                UserName TEXT NOT NULL DEFAULT 'Пользователь',
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
            );

            CREATE TABLE IF NOT EXISTS MoodEntries
            (
                MoodId INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId INTEGER NOT NULL,
                MoodType TEXT NOT NULL,
                MoodEmoji TEXT,
                MoodLevel INTEGER,
                Description TEXT,
                PhotoPath TEXT,
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,

                FOREIGN KEY (UserId)
                    REFERENCES Users(UserId),

                CHECK (
                    MoodLevel IS NULL OR
                    MoodLevel BETWEEN 1 AND 10
                )
            );

            CREATE TABLE IF NOT EXISTS DiaryEntries
            (
                DiaryId INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId INTEGER NOT NULL,
                Title TEXT,
                Content TEXT NOT NULL,
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                UpdatedAt TEXT,

                FOREIGN KEY (UserId)
                    REFERENCES Users(UserId)
            );

            CREATE TABLE IF NOT EXISTS DiaryPhotos
            (
                PhotoId INTEGER PRIMARY KEY AUTOINCREMENT,
                DiaryId INTEGER NOT NULL,
                FilePath TEXT NOT NULL,
                AddedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,

                FOREIGN KEY (DiaryId)
                    REFERENCES DiaryEntries(DiaryId)
                    ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS ChatMessages
            (
                MessageId INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId INTEGER NOT NULL,
                SessionId TEXT NOT NULL,
                Sender TEXT NOT NULL,
                MessageText TEXT NOT NULL,
                Emotion TEXT,
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,

                FOREIGN KEY (UserId)
                    REFERENCES Users(UserId),

                CHECK (Sender IN ('User', 'Visya'))
            );

            CREATE TABLE IF NOT EXISTS VisyaMemory
            (
                MemoryId INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId INTEGER NOT NULL,
                MemoryType TEXT NOT NULL,
                MemoryText TEXT NOT NULL,
                Importance INTEGER NOT NULL DEFAULT 5,
                SourceDiaryId INTEGER,
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                LastUsedAt TEXT,
                IsActive INTEGER NOT NULL DEFAULT 1,

                FOREIGN KEY (UserId)
                    REFERENCES Users(UserId),

                FOREIGN KEY (SourceDiaryId)
                    REFERENCES DiaryEntries(DiaryId),

                CHECK (Importance BETWEEN 1 AND 10)
            );

            CREATE TABLE IF NOT EXISTS DiaryAnalysis
            (
                AnalysisId INTEGER PRIMARY KEY AUTOINCREMENT,
                DiaryId INTEGER NOT NULL,
                Summary TEXT,
                DetectedEmotions TEXT,
                Recommendations TEXT,
                CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,

                FOREIGN KEY (DiaryId)
                    REFERENCES DiaryEntries(DiaryId)
                    ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS VisyaSettings
            (
                VisyaSettingsId INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId INTEGER NOT NULL UNIQUE,
                Personality TEXT NOT NULL DEFAULT 'Friendly',
                ResponseStyle TEXT NOT NULL DEFAULT 'Natural',
                UseMemory INTEGER NOT NULL DEFAULT 1,
                AnalyzeDiary INTEGER NOT NULL DEFAULT 1,
                AllowSuggestions INTEGER NOT NULL DEFAULT 1,
                UpdatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,

                FOREIGN KEY (UserId)
                    REFERENCES Users(UserId)
            );

            CREATE TABLE IF NOT EXISTS AppSettings
            (
                SettingId INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId INTEGER NOT NULL,
                SettingKey TEXT NOT NULL,
                SettingValue TEXT NOT NULL,

                FOREIGN KEY (UserId)
                    REFERENCES Users(UserId),

                UNIQUE (UserId, SettingKey)
            );

            CREATE INDEX IF NOT EXISTS
                IX_MoodEntries_User_Created
            ON MoodEntries(UserId, CreatedAt);

            CREATE INDEX IF NOT EXISTS
                IX_DiaryEntries_User_Created
            ON DiaryEntries(UserId, CreatedAt);

            CREATE INDEX IF NOT EXISTS
                IX_ChatMessages_User_Created
            ON ChatMessages(UserId, CreatedAt);

            CREATE INDEX IF NOT EXISTS
                IX_VisyaMemory_User_Active
            ON VisyaMemory(UserId, IsActive);

            CREATE INDEX IF NOT EXISTS
                IX_DiaryAnalysis_Diary
            ON DiaryAnalysis(DiaryId);

            ";

                command.ExecuteNonQuery();

                // Создаём первоначальный профиль,
                // если база ещё не содержит пользователей.

                command.CommandText = @"
                INSERT INTO Users (UserName)
                SELECT 'Пользователь'
                WHERE NOT EXISTS (
                    SELECT 1 FROM Users
                );
            ";

                command.ExecuteNonQuery();

                command.CommandText = @"
                INSERT OR IGNORE INTO VisyaSettings (UserId)
                SELECT UserId FROM Users;
            ";

                command.ExecuteNonQuery();

                command.CommandText = @"
                INSERT OR IGNORE INTO AppSettings
                    (UserId, SettingKey, SettingValue)
                SELECT UserId, 'Theme', 'Dark'
                FROM Users;

                INSERT OR IGNORE INTO AppSettings
                    (UserId, SettingKey, SettingValue)
                SELECT UserId, 'Language', 'ru-RU'
                FROM Users;

                INSERT OR IGNORE INTO AppSettings
                    (UserId, SettingKey, SettingValue)
                SELECT UserId, 'Animations', 'True'
                FROM Users;

                INSERT OR IGNORE INTO AppSettings
                    (UserId, SettingKey, SettingValue)
                SELECT UserId, 'BackgroundMusic', 'True'
                FROM Users;
            ";

                command.ExecuteNonQuery();

                // Миграция старых баз, где у MoodEntries ещё нет колонки PhotoPath.
                EnsureColumn(connection, "MoodEntries", "PhotoPath", "TEXT");

                _isInitialized = true;
            }
        }

        private static SqliteConnection OpenConnection()
        {
            var connection = new SqliteConnection(
                $"Data Source={DatabasePath};Foreign Keys=True"
            );
            connection.Open();
            return connection;
        }

        private static void EnsureColumn(
            SqliteConnection connection, string table, string column, string type)
        {
            var check = connection.CreateCommand();
            check.CommandText = $"PRAGMA table_info({table});";
            bool exists = false;
            using (var reader = check.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (string.Equals(reader.GetString(1), column,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
            }

            if (!exists)
            {
                var add = connection.CreateCommand();
                add.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {type};";
                add.ExecuteNonQuery();
            }
        }

        // Получает ID первичного (единственного) профиля приложения.
        private static long GetUserId(SqliteConnection connection)
        {
            var command = connection.CreateCommand();
            command.CommandText = "SELECT UserId FROM Users ORDER BY UserId LIMIT 1;";
            object? result = command.ExecuteScalar();
            if (result != null && result != DBNull.Value)
                return Convert.ToInt64(result);

            // На случай, если профиль ещё не создан.
            command.CommandText = "INSERT INTO Users (UserName) VALUES ('Пользователь'); SELECT last_insert_rowid();";
            return Convert.ToInt64(command.ExecuteScalar());
        }

        // ---------------- Профиль пользователя ----------------

        public static string GetUserName()
        {
            Initialize();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = "SELECT UserName FROM Users ORDER BY UserId LIMIT 1;";
            return command.ExecuteScalar() as string ?? string.Empty;
        }

        public static void SetUserName(string name)
        {
            Initialize();
            using var connection = OpenConnection();
            long userId = GetUserId(connection);

            var command = connection.CreateCommand();
            command.CommandText = "UPDATE Users SET UserName = @name WHERE UserId = @id;";
            command.Parameters.AddWithValue("@name", name ?? string.Empty);
            command.Parameters.AddWithValue("@id", userId);
            command.ExecuteNonQuery();
        }

        // ---------------- Настройки ----------------

        public static string GetSetting(string key, string fallback = "")
        {
            Initialize();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = "SELECT SettingValue FROM AppSettings WHERE SettingKey = @key LIMIT 1;";
            command.Parameters.AddWithValue("@key", key);
            return command.ExecuteScalar() as string ?? fallback;
        }

        public static void SetSetting(string key, string value)
        {
            Initialize();
            using var connection = OpenConnection();
            long userId = GetUserId(connection);

            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO AppSettings (UserId, SettingKey, SettingValue)
                VALUES (@id, @key, @value)
                ON CONFLICT (UserId, SettingKey)
                DO UPDATE SET SettingValue = excluded.SettingValue;";
            command.Parameters.AddWithValue("@id", userId);
            command.Parameters.AddWithValue("@key", key);
            command.Parameters.AddWithValue("@value", value ?? string.Empty);
            command.ExecuteNonQuery();
        }

        // ---------------- Заметки (настроения) ----------------

        public static List<Note> GetNotes()
        {
            Initialize();
            var notes = new List<Note>();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT MoodId, MoodType, Description, PhotoPath, CreatedAt
                FROM MoodEntries
                ORDER BY CreatedAt DESC;";

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                notes.Add(new Note
                {
                    Id = ReadGuid(reader.GetInt64(0)),
                    Mood = reader.GetString(1),
                    Text = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    PhotoPath = reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                    Timestamp = ParseDate(reader.GetString(4))
                });
            }

            return notes;
        }

        public static Note? GetLatestNote()
        {
            Initialize();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT MoodId, MoodType, Description, PhotoPath, CreatedAt
                FROM MoodEntries
                ORDER BY CreatedAt DESC
                LIMIT 1;";

            using var reader = command.ExecuteReader();
            if (!reader.Read())
                return null;

            return new Note
            {
                Id = ReadGuid(reader.GetInt64(0)),
                Mood = reader.GetString(1),
                Text = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                PhotoPath = reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                Timestamp = ParseDate(reader.GetString(4))
            };
        }

        public static void AddNote(Note note)
        {
            Initialize();
            using var connection = OpenConnection();
            long userId = GetUserId(connection);

            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO MoodEntries (UserId, MoodType, MoodEmoji, Description, PhotoPath, CreatedAt)
                VALUES (@id, @mood, @emoji, @text, @photo, @created);";
            command.Parameters.AddWithValue("@id", userId);
            command.Parameters.AddWithValue("@mood", note.Mood ?? string.Empty);
            command.Parameters.AddWithValue("@emoji", note.Mood ?? string.Empty);
            command.Parameters.AddWithValue("@text", note.Text ?? string.Empty);
            command.Parameters.AddWithValue("@photo", note.PhotoPath ?? string.Empty);
            command.Parameters.AddWithValue("@created", note.Timestamp.ToString("o", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
        }

        public static bool DeleteNote(Guid id)
        {
            Initialize();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM MoodEntries WHERE MoodId = @id;";
            command.Parameters.AddWithValue("@id", id.ToInt64());
            return command.ExecuteNonQuery() > 0;
        }

        public static void ClearNotes()
        {
            Initialize();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM MoodEntries;";
            command.ExecuteNonQuery();
        }

        // ---------------- Визя: диалог ----------------

        public static void AddChatMessage(string sessionId, string sender, string text, string? emotion)
        {
            Initialize();
            using var connection = OpenConnection();
            long userId = GetUserId(connection);

            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO ChatMessages (UserId, SessionId, Sender, MessageText, Emotion, CreatedAt)
                VALUES (@id, @session, @sender, @text, @emotion, @created);";
            command.Parameters.AddWithValue("@id", userId);
            command.Parameters.AddWithValue("@session", sessionId ?? string.Empty);
            command.Parameters.AddWithValue("@sender", sender == "Visya" ? "Visya" : "User");
            command.Parameters.AddWithValue("@text", text ?? string.Empty);
            command.Parameters.AddWithValue("@emotion", (object?)emotion ?? DBNull.Value);
            command.Parameters.AddWithValue("@created",
                DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
        }

        // История одного диалога в хронологическом порядке (последние limit реплик).
        public static List<(string Sender, string Text)> GetChatHistory(string sessionId, int limit = 40)
        {
            Initialize();
            var messages = new List<(string, string)>();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT Sender, MessageText FROM (
                    SELECT Sender, MessageText, CreatedAt
                    FROM ChatMessages
                    WHERE SessionId = @session
                    ORDER BY CreatedAt DESC
                    LIMIT @limit
                )
                ORDER BY CreatedAt ASC;";
            command.Parameters.AddWithValue("@session", sessionId ?? string.Empty);
            command.Parameters.AddWithValue("@limit", limit);

            using var reader = command.ExecuteReader();
            while (reader.Read())
                messages.Add((reader.GetString(0), reader.GetString(1)));

            return messages;
        }

        public static void ClearChatHistory()
        {
            Initialize();
            using (var connection = OpenConnection())
            {
                var command = connection.CreateCommand();
                command.CommandText = "DELETE FROM ChatMessages;";
                command.ExecuteNonQuery();
            }

            // Начинаем чистую беседу с новым идентификатором.
            SetSetting(SessionIdKey, Guid.NewGuid().ToString("N"));
        }

        // Последний использованный идентификатор диалога. Нужен, чтобы беседа
        // продолжалась после перезапуска приложения, а не начиналась заново.
        public static string GetLastChatSessionId()
        {
            Initialize();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT SessionId FROM ChatMessages
                ORDER BY CreatedAt DESC, MessageId DESC
                LIMIT 1;";
            return command.ExecuteScalar() as string ?? string.Empty;
        }

        private const string SessionIdKey = "VizyaSessionId";

        /// <summary>
        /// Идентификатор беседы Визи. Он один и тот же между входами на
        /// страницу и перезапусками приложения: без этого диалог терялся
        /// при каждом уходе с экрана.
        /// </summary>
        public static string GetVizyaSessionId()
        {
            var stored = GetSetting(SessionIdKey);
            if (!string.IsNullOrWhiteSpace(stored)) return stored;

            // Продолжаем последнюю реальную беседу, если она была.
            var last = GetLastChatSessionId();
            if (string.IsNullOrWhiteSpace(last))
                last = Guid.NewGuid().ToString("N");

            SetSetting(SessionIdKey, last);
            return last;
        }

        // ---------------- Визя: память ----------------

        // Долгосрочные факты о пользователе; дубликаты по тексту не сохраняются.
        public static void AddVisyaMemory(string memoryType, string text, int importance = 5)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            Initialize();
            using var connection = OpenConnection();
            long userId = GetUserId(connection);

            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT INTO VisyaMemory (UserId, MemoryType, MemoryText, Importance)
                SELECT @id, @type, @text, @importance
                WHERE NOT EXISTS (
                    SELECT 1 FROM VisyaMemory
                    WHERE UserId = @id AND MemoryText = @text AND IsActive = 1
                );";
            command.Parameters.AddWithValue("@id", userId);
            command.Parameters.AddWithValue("@type", memoryType ?? "fact");
            command.Parameters.AddWithValue("@text", text.Trim());
            command.Parameters.AddWithValue("@importance",
                Math.Clamp(importance, 1, 10));
            command.ExecuteNonQuery();
        }

        public static List<string> GetVisyaMemories(int limit = 6)
        {
            Initialize();
            var memories = new List<string>();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT MemoryText FROM VisyaMemory
                WHERE IsActive = 1
                ORDER BY Importance DESC, CreatedAt DESC
                LIMIT @limit;";
            command.Parameters.AddWithValue("@limit", limit);

            using var reader = command.ExecuteReader();
            while (reader.Read())
                memories.Add(reader.GetString(0));

            return memories;
        }

        public static void ClearVisyaMemories()
        {
            Initialize();
            using var connection = OpenConnection();
            var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM VisyaMemory;";
            command.ExecuteNonQuery();
        }


        // Note.Id — это Guid в UI, но в базе строки адресуются числовым MoodId.
        // Сохраняем соответствие, кодируя MoodId в детерминированный Guid,
        // чтобы существующие страницы удаляли запись по известному Id.
        private static Guid ReadGuid(long moodId)
        {
            // Детерминированный Guid из MoodId: первые 8 байт = moodId.
            byte[] bytes = new byte[16];
            long value = moodId;
            for (int i = 0; i < 8; i++)
            {
                bytes[i] = (byte)(value & 0xFF);
                value >>= 8;
            }
            return new Guid(bytes);
        }

        private static long ToInt64(this Guid guid)
        {
            byte[] bytes = guid.ToByteArray();
            long value = 0;
            for (int i = 7; i >= 0; i--)
                value = (value << 8) | bytes[i];
            return value;
        }

        private static DateTime ParseDate(string value)
        {
            // CURRENT_TIMESTAMP отдаёт 'yyyy-MM-dd HH:mm:ss' в UTC;
            // наше собственное значение приходит в формате round-trip ('o').
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var parsed))
                return parsed;
            return DateTime.UtcNow;
        }
    }
}
