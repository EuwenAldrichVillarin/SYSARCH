using Microsoft.Data.Sqlite;

namespace Registration.Services
{
    public interface IAdminService
    {
        Task<AdminRecord?> AuthenticateAsync(string employeeId, string password);
        Task<List<AnnouncementRecord>> GetAnnouncementsAsync();
        Task<AnnouncementRecord> PostAnnouncementAsync(string title, string body, string postedBy);
        Task<bool> DeleteAnnouncementAsync(int id);
    }

    public class AdminService : IAdminService
    {
        private readonly string _dbPath;

        // ── Default admin credentials (seeded on first run) ───────────────────
        private const string SeedEmployeeId = "EMP-12345678";
        private const string SeedPassword   = "admin123";
        private const string SeedFirstName  = "CCS";
        private const string SeedLastName   = "Admin";
        private const string SeedEmail      = "admin@ccs.uc.edu.ph";

        public AdminService(IConfiguration cfg)
        {
            _dbPath = cfg["SqliteDbPath"] ?? "ccs_sitin.db";
            InitializeDatabase();
            SeedDefaultAdmin();
        }

        // ── Create admins table on first run ──────────────────────────────────
        private void InitializeDatabase()
        {
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS admins (
                    id            INTEGER PRIMARY KEY AUTOINCREMENT,
                    employee_id   TEXT    NOT NULL UNIQUE,
                    first_name    TEXT    NOT NULL,
                    last_name     TEXT    NOT NULL,
                    email         TEXT    NOT NULL UNIQUE,
                    password_hash TEXT    NOT NULL,
                    is_active     INTEGER NOT NULL DEFAULT 1,
                    created_at    TEXT    NOT NULL DEFAULT (datetime('now'))
                );
                CREATE TABLE IF NOT EXISTS announcements (
                    id         INTEGER PRIMARY KEY AUTOINCREMENT,
                    title      TEXT    NOT NULL,
                    body       TEXT    NOT NULL,
                    posted_by  TEXT    NOT NULL,
                    created_at TEXT    NOT NULL DEFAULT (datetime('now','localtime'))
                );";
            cmd.ExecuteNonQuery();
        }

        // ── Insert default admin, clean up any old seed accounts ─────────────
        private void SeedDefaultAdmin()
        {
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();

            // Remove the old EMP-855252 account if it was previously seeded
            var cleanup = conn.CreateCommand();
            cleanup.CommandText = "DELETE FROM admins WHERE employee_id = 'EMP-855252'";
            cleanup.ExecuteNonQuery();

            // Check if the new account already exists
            var check = conn.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM admins WHERE employee_id = $eid";
            check.Parameters.AddWithValue("$eid", SeedEmployeeId);
            var count = Convert.ToInt32(check.ExecuteScalar());
            if (count > 0) return; // already seeded

            string hash = BCrypt.Net.BCrypt.HashPassword(SeedPassword, workFactor: 11);

            var insert = conn.CreateCommand();
            insert.CommandText = @"
                INSERT INTO admins (employee_id, first_name, last_name, email, password_hash)
                VALUES ($eid, $first, $last, $email, $hash)";
            insert.Parameters.AddWithValue("$eid",   SeedEmployeeId);
            insert.Parameters.AddWithValue("$first",  SeedFirstName);
            insert.Parameters.AddWithValue("$last",   SeedLastName);
            insert.Parameters.AddWithValue("$email",  SeedEmail);
            insert.Parameters.AddWithValue("$hash",   hash);
            insert.ExecuteNonQuery();
        }

        // ── Authenticate ──────────────────────────────────────────────────────
        public async Task<AdminRecord?> AuthenticateAsync(string employeeId, string password)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT id, employee_id, first_name, last_name, email, password_hash, is_active
                FROM   admins
                WHERE  employee_id = $employee_id
                LIMIT  1";
            cmd.Parameters.AddWithValue("$employee_id", employeeId);

            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return null;

            var record = new AdminRecord
            {
                Id           = reader.GetInt32(0),
                EmployeeId   = reader.GetString(1),
                FirstName    = reader.GetString(2),
                LastName     = reader.GetString(3),
                Email        = reader.GetString(4),
                PasswordHash = reader.GetString(5),
                IsActive     = reader.GetInt32(6) == 1
            };

            if (!record.IsActive) return null;
            if (!BCrypt.Net.BCrypt.Verify(password, record.PasswordHash)) return null;

            return record;
        }

        // ── Announcements ─────────────────────────────────────────────────────
        public async Task<List<AnnouncementRecord>> GetAnnouncementsAsync()
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, title, body, posted_by, created_at FROM announcements ORDER BY created_at DESC";
            var list = new List<AnnouncementRecord>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new AnnouncementRecord
                {
                    Id        = r.GetInt32(0),
                    Title     = r.GetString(1),
                    Body      = r.GetString(2),
                    PostedBy  = r.GetString(3),
                    CreatedAt = r.GetString(4)
                });
            return list;
        }

        public async Task<AnnouncementRecord> PostAnnouncementAsync(string title, string body, string postedBy)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO announcements (title, body, posted_by)
                VALUES ($title, $body, $postedBy);
                SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$title",    title.Trim());
            cmd.Parameters.AddWithValue("$body",     body.Trim());
            cmd.Parameters.AddWithValue("$postedBy", postedBy);
            var newId = Convert.ToInt32(await cmd.ExecuteScalarAsync());

            var fetch = conn.CreateCommand();
            fetch.CommandText = "SELECT id, title, body, posted_by, created_at FROM announcements WHERE id = $id";
            fetch.Parameters.AddWithValue("$id", newId);
            await using var r = await fetch.ExecuteReaderAsync();
            await r.ReadAsync();
            return new AnnouncementRecord
            {
                Id        = r.GetInt32(0),
                Title     = r.GetString(1),
                Body      = r.GetString(2),
                PostedBy  = r.GetString(3),
                CreatedAt = r.GetString(4)
            };
        }

        public async Task<bool> DeleteAnnouncementAsync(int id)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM announcements WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id);
            return await cmd.ExecuteNonQueryAsync() > 0;
        }
    }

    public class AdminRecord
    {
        public int    Id           { get; set; }
        public string EmployeeId   { get; set; } = "";
        public string FirstName    { get; set; } = "";
        public string LastName     { get; set; } = "";
        public string Email        { get; set; } = "";
        public string PasswordHash { get; set; } = "";
        public bool   IsActive     { get; set; }
    }

    public class AnnouncementRecord
    {
        public int    Id        { get; set; }
        public string Title     { get; set; } = "";
        public string Body      { get; set; } = "";
        public string PostedBy  { get; set; } = "";
        public string CreatedAt { get; set; } = "";
    }
}
