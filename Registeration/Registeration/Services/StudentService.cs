using Microsoft.Data.Sqlite;
using Registration.Models;

namespace Registration.Services
{
    public interface IStudentService
    {
        Task<(bool success, string error)> RegisterAsync(StudentRegistrationModel model);
        Task<StudentRecord?> AuthenticateAsync(string email, string password);
        Task<bool> EmailExistsAsync(string email);
        Task<bool> IdNumberExistsAsync(string idNumber);
        Task UpdatePhotoAsync(int studentId, string photoDataUrl);
        Task<string?> GetPhotoAsync(int studentId);
        Task<int> GetSessionsLeftAsync(int studentId);
        Task DecrementSessionsAsync(int studentId);
        Task<(bool ok, string error)> RewardSessionsAsync(int studentId, int sessions);
    }

    public class StudentService : IStudentService
    {
        private readonly string _dbPath;

        public StudentService(IConfiguration cfg)
        {
            _dbPath = cfg["SqliteDbPath"] ?? "ccs_sitin.db";
            InitializeDatabase();
        }

        // ── Create / migrate tables on first run ──────────────────────────────
        private void InitializeDatabase()
        {
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            // Main students table
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS students (
                    id            INTEGER PRIMARY KEY AUTOINCREMENT,
                    id_number     TEXT    NOT NULL UNIQUE,
                    last_name     TEXT    NOT NULL,
                    first_name    TEXT    NOT NULL,
                    middle_name   TEXT,
                    address       TEXT    NOT NULL,
                    course        TEXT    NOT NULL,
                    year_level    TEXT    NOT NULL,
                    email         TEXT    NOT NULL UNIQUE,
                    password_hash TEXT    NOT NULL,
                    photo         TEXT,
                    is_active     INTEGER NOT NULL DEFAULT 1,
                    created_at    TEXT    NOT NULL DEFAULT (datetime('now'))
                );";
            cmd.ExecuteNonQuery();

            // Add photo column if it doesn't exist yet (for existing databases)
            try
            {
                var alter = conn.CreateCommand();
                alter.CommandText = "ALTER TABLE students ADD COLUMN photo TEXT;";
                alter.ExecuteNonQuery();
            }
            catch { /* column already exists — safe to ignore */ }

            // Add sessions_left column if it doesn't exist yet (default 20)
            try
            {
                var alter = conn.CreateCommand();
                alter.CommandText = "ALTER TABLE students ADD COLUMN sessions_left INTEGER NOT NULL DEFAULT 20;";
                alter.ExecuteNonQuery();
            }
            catch { /* column already exists — safe to ignore */ }
        }

        // ── Register ──────────────────────────────────────────────────────────
        public async Task<(bool success, string error)> RegisterAsync(StudentRegistrationModel model)
        {
            if (await EmailExistsAsync(model.Email))
                return (false, "An account with that e-mail already exists.");

            if (await IdNumberExistsAsync(model.IdNumber))
                return (false, "That ID number is already registered.");

            string hash = BCrypt.Net.BCrypt.HashPassword(model.Password, workFactor: 11);

            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO students
                    (id_number, last_name, first_name, middle_name,
                     address, course, year_level, email, password_hash)
                VALUES
                    ($id_number, $last_name, $first_name, $middle_name,
                     $address, $course, $year_level, $email, $password_hash)";

            cmd.Parameters.AddWithValue("$id_number",     model.IdNumber);
            cmd.Parameters.AddWithValue("$last_name",     model.LastName);
            cmd.Parameters.AddWithValue("$first_name",    model.FirstName);
            cmd.Parameters.AddWithValue("$middle_name",   (object?)model.MiddleName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$address",       model.Address);
            cmd.Parameters.AddWithValue("$course",        model.Course);
            cmd.Parameters.AddWithValue("$year_level",    model.YearLevel);
            cmd.Parameters.AddWithValue("$email",         model.Email);
            cmd.Parameters.AddWithValue("$password_hash", hash);
            await cmd.ExecuteNonQueryAsync();

            return (true, string.Empty);
        }

        // ── Authenticate (login) ──────────────────────────────────────────────
        public async Task<StudentRecord?> AuthenticateAsync(string email, string password)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT id, id_number, first_name, last_name, email, password_hash, is_active, photo
                FROM   students
                WHERE  id_number = $id_number
                LIMIT  1";
            cmd.Parameters.AddWithValue("$id_number", email); // login form sends ID number

            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return null;

            var record = new StudentRecord
            {
                Id           = reader.GetInt32(0),
                IdNumber     = reader.GetString(1),
                FirstName    = reader.GetString(2),
                LastName     = reader.GetString(3),
                Email        = reader.GetString(4),
                PasswordHash = reader.GetString(5),
                IsActive     = reader.GetInt32(6) == 1,
                Photo        = reader.IsDBNull(7) ? null : reader.GetString(7)
            };

            if (!record.IsActive) return null;
            if (!BCrypt.Net.BCrypt.Verify(password, record.PasswordHash)) return null;

            return record;
        }

        // ── Update profile photo ──────────────────────────────────────────────
        public async Task UpdatePhotoAsync(int studentId, string photoDataUrl)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE students SET photo = $photo WHERE id = $id";
            cmd.Parameters.AddWithValue("$photo", photoDataUrl);
            cmd.Parameters.AddWithValue("$id",    studentId);
            await cmd.ExecuteNonQueryAsync();
        }

        // ── Get photo for a student ───────────────────────────────────────────
        public async Task<string?> GetPhotoAsync(int studentId)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT photo FROM students WHERE id = $id LIMIT 1";
            cmd.Parameters.AddWithValue("$id", studentId);
            var result = await cmd.ExecuteScalarAsync();
            return result is DBNull || result is null ? null : result.ToString();
        }

        // ── Helpers ───────────────────────────────────────────────────────────
        public async Task<bool> EmailExistsAsync(string email)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM students WHERE email = $email";
            cmd.Parameters.AddWithValue("$email", email);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
        }

        public async Task<bool> IdNumberExistsAsync(string idNumber)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM students WHERE id_number = $id_number";
            cmd.Parameters.AddWithValue("$id_number", idNumber);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
        }

        // ── Sessions left ─────────────────────────────────────────────────────
        public async Task<int> GetSessionsLeftAsync(int studentId)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT sessions_left FROM students WHERE id = $id LIMIT 1";
            cmd.Parameters.AddWithValue("$id", studentId);
            var result = await cmd.ExecuteScalarAsync();
            return result is null or DBNull ? 20 : Convert.ToInt32(result);
        }

        public async Task DecrementSessionsAsync(int studentId)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE students
                SET sessions_left = MAX(0, sessions_left - 1)
                WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", studentId);
            await cmd.ExecuteNonQueryAsync();
        }

        // ── Reward sessions (admin grants additional sit-in sessions) ─────────
        public async Task<(bool ok, string error)> RewardSessionsAsync(int studentId, int sessions)
        {
            if (sessions <= 0 || sessions > 50)
                return (false, "Sessions to add must be between 1 and 50.");

            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();

            // Verify student exists
            var check = conn.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM students WHERE id = $id AND is_active = 1";
            check.Parameters.AddWithValue("$id", studentId);
            if (Convert.ToInt32(await check.ExecuteScalarAsync()) == 0)
                return (false, "Student not found.");

            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE students
                SET sessions_left = sessions_left + $sessions
                WHERE id = $id";
            cmd.Parameters.AddWithValue("$sessions", sessions);
            cmd.Parameters.AddWithValue("$id",       studentId);
            await cmd.ExecuteNonQueryAsync();

            return (true, string.Empty);
        }
    }

    public class StudentRecord
    {
        public int     Id           { get; set; }
        public string  IdNumber     { get; set; } = "";
        public string  FirstName    { get; set; } = "";
        public string  LastName     { get; set; } = "";
        public string  Email        { get; set; } = "";
        public bool    IsActive     { get; set; }
        public string  PasswordHash { get; set; } = "";
        public string? Photo        { get; set; }   // base64 data URL
    }
}
