using Microsoft.Data.Sqlite;

namespace Registration.Services
{
    // ── DTOs ─────────────────────────────────────────────────────────────────
    public class SitInRecord
    {
        public int     Id          { get; set; }
        public int     StudentId   { get; set; }
        public string  IdNumber    { get; set; } = "";
        public string  StudentName { get; set; } = "";
        public string  Course      { get; set; } = "";
        public string  YearLevel   { get; set; } = "";
        public string  Lab         { get; set; } = "";
        public string  PcNumber    { get; set; } = "";
        public string  Purpose     { get; set; } = "";
        public string  Status      { get; set; } = "active";   // active | completed
        public string  StartedAt   { get; set; } = "";
        public string? EndedAt     { get; set; }
        public string? Duration    { get; set; }
    }

    public class StudentLookupResult
    {
        public bool   Found        { get; set; }
        public int    Id           { get; set; }
        public string IdNumber     { get; set; } = "";
        public string FullName     { get; set; } = "";
        public string Course       { get; set; } = "";
        public string YearLevel    { get; set; } = "";
        public int    SessionsLeft { get; set; }
    }

    public class StudentSummary
    {
        public int    Id        { get; set; }
        public string IdNumber  { get; set; } = "";
        public string FullName  { get; set; } = "";
        public string Course    { get; set; } = "";
        public string YearLevel { get; set; } = "";
        public string Email     { get; set; } = "";
        public bool   IsActive  { get; set; }
    }

    // ── Interface ─────────────────────────────────────────────────────────────
    public interface ISitInService
    {
        Task<StudentLookupResult>                                    LookupStudentAsync(string idNumber);
        Task<(bool ok, string error)>                                LogSitInAsync(int studentId, string lab, string pcNumber, string purpose);
        Task<(bool ok, string error)>                                EndSessionAsync(int sitInId);
        Task<List<SitInRecord>>                                      GetActiveSessionsAsync();
        Task<List<SitInRecord>>                                      GetAllRecordsAsync(string? date = null, string? status = null);
        Task<List<SitInRecord>>                                      GetRecordsByStudentAsync(string query);
        Task<(int active, int today, int completed, int students)>   GetStatsAsync();
        Task<List<StudentSummary>>                                   GetAllStudentsAsync();
        Task<(bool ok, string error)>                                ClearAllDataAsync();
    }

    // ── Implementation ────────────────────────────────────────────────────────
    public class SitInService : ISitInService
    {
        private readonly string          _dbPath;
        private readonly IStudentService _students;

        public SitInService(IConfiguration cfg, IStudentService students)
        {
            _dbPath   = cfg["SqliteDbPath"] ?? "ccs_sitin.db";
            _students = students;
            InitializeDatabase();
        }

        private void InitializeDatabase()
        {
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS sit_ins (
                    id           INTEGER PRIMARY KEY AUTOINCREMENT,
                    student_id   INTEGER NOT NULL REFERENCES students(id),
                    lab          TEXT    NOT NULL,
                    pc_number    TEXT    NOT NULL,
                    purpose      TEXT    NOT NULL DEFAULT '',
                    status       TEXT    NOT NULL DEFAULT 'active',
                    started_at   TEXT    NOT NULL DEFAULT (datetime('now','localtime')),
                    ended_at     TEXT,
                    duration     TEXT
                );";
            cmd.ExecuteNonQuery();
        }

        // ── Look up a student by ID number ────────────────────────────────────
        public async Task<StudentLookupResult> LookupStudentAsync(string idNumber)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT id, id_number, first_name, last_name, course, year_level
                FROM   students
                WHERE  id_number = $id AND is_active = 1
                LIMIT  1";
            cmd.Parameters.AddWithValue("$id", idNumber.Trim());

            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync())
                return new StudentLookupResult { Found = false };

            var sid      = r.GetInt32(0);
            var idNum    = r.GetString(1);
            var fullName = $"{r.GetString(2)} {r.GetString(3)}";
            var course   = r.GetString(4);
            var yearLvl  = r.GetString(5);
            await r.CloseAsync();

            var sessionsLeft = await _students.GetSessionsLeftAsync(sid);

            return new StudentLookupResult
            {
                Found        = true,
                Id           = sid,
                IdNumber     = idNum,
                FullName     = fullName,
                Course       = course,
                YearLevel    = yearLvl,
                SessionsLeft = sessionsLeft
            };
        }

        // ── Log a new sit-in ──────────────────────────────────────────────────
        public async Task<(bool ok, string error)> LogSitInAsync(
            int studentId, string lab, string pcNumber, string purpose)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();

            // 1. No sessions remaining
            var sessionsLeft = await _students.GetSessionsLeftAsync(studentId);
            if (sessionsLeft <= 0)
                return (false, "This student has no remaining sit-in sessions.");

            // 2. Student already has an active session
            var dupStudent = conn.CreateCommand();
            dupStudent.CommandText = @"
                SELECT COUNT(*) FROM sit_ins
                WHERE student_id = $sid AND status = 'active'";
            dupStudent.Parameters.AddWithValue("$sid", studentId);
            if (Convert.ToInt32(await dupStudent.ExecuteScalarAsync()) > 0)
                return (false, "This student already has an active sit-in session.");

            // 3. Lab + PC already occupied
            var dupPc = conn.CreateCommand();
            dupPc.CommandText = @"
                SELECT COUNT(*) FROM sit_ins
                WHERE lab = $lab AND pc_number = $pc AND status = 'active'";
            dupPc.Parameters.AddWithValue("$lab", lab.Trim());
            dupPc.Parameters.AddWithValue("$pc",  pcNumber.Trim());
            if (Convert.ToInt32(await dupPc.ExecuteScalarAsync()) > 0)
                return (false, $"PC {pcNumber} in {lab} is already occupied.");

            // 4. Insert
            var insert = conn.CreateCommand();
            insert.CommandText = @"
                INSERT INTO sit_ins (student_id, lab, pc_number, purpose)
                VALUES ($sid, $lab, $pc, $purpose)";
            insert.Parameters.AddWithValue("$sid",     studentId);
            insert.Parameters.AddWithValue("$lab",     lab.Trim());
            insert.Parameters.AddWithValue("$pc",      pcNumber.Trim());
            insert.Parameters.AddWithValue("$purpose", purpose.Trim());
            await insert.ExecuteNonQueryAsync();

            return (true, string.Empty);
        }

        // ── End an active session ─────────────────────────────────────────────
        public async Task<(bool ok, string error)> EndSessionAsync(int sitInId)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();

            var fetch = conn.CreateCommand();
            fetch.CommandText = @"
                SELECT started_at, student_id FROM sit_ins
                WHERE id = $id AND status = 'active'
                LIMIT 1";
            fetch.Parameters.AddWithValue("$id", sitInId);

            await using var fr = await fetch.ExecuteReaderAsync();
            if (!await fr.ReadAsync())
                return (false, "Session not found or already ended.");

            var startedAt = DateTime.Parse(fr.GetString(0));
            var studentId = fr.GetInt32(1);
            await fr.CloseAsync();

            var endedAt  = DateTime.Now;
            var span     = endedAt - startedAt;
            var duration = span.TotalHours >= 1
                ? $"{(int)span.TotalHours}h {span.Minutes}m"
                : $"{span.Minutes}m";

            var update = conn.CreateCommand();
            update.CommandText = @"
                UPDATE sit_ins
                SET status = 'completed', ended_at = $ended, duration = $dur
                WHERE id = $id";
            update.Parameters.AddWithValue("$ended", endedAt.ToString("yyyy-MM-dd HH:mm:ss"));
            update.Parameters.AddWithValue("$dur",   duration);
            update.Parameters.AddWithValue("$id",    sitInId);
            await update.ExecuteNonQueryAsync();

            // Decrement the student's remaining sessions
            await _students.DecrementSessionsAsync(studentId);

            return (true, string.Empty);
        }

        // ── Active sessions ───────────────────────────────────────────────────
        public async Task<List<SitInRecord>> GetActiveSessionsAsync()
            => await QueryRecordsAsync("WHERE si.status = 'active'");

        // ── All records with optional filters ────────────────────────────────
        public async Task<List<SitInRecord>> GetAllRecordsAsync(string? date = null, string? status = null)
        {
            var conditions = new List<string>();
            if (!string.IsNullOrEmpty(date))   conditions.Add($"DATE(si.started_at) = '{date}'");
            if (!string.IsNullOrEmpty(status)) conditions.Add($"si.status = '{status}'");
            var where = conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : "";
            return await QueryRecordsAsync(where);
        }

        // ── Get all sit-in records for a specific student (by name or ID) ────
        public async Task<List<SitInRecord>> GetRecordsByStudentAsync(string query)
        {
            var q = query.Trim().ToLower();
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT si.id, si.student_id,
                       s.id_number,
                       s.first_name || ' ' || s.last_name AS student_name,
                       s.course, s.year_level,
                       si.lab, si.pc_number, si.purpose,
                       si.status, si.started_at, si.ended_at, si.duration
                FROM   sit_ins si
                JOIN   students s ON s.id = si.student_id
                WHERE  LOWER(s.id_number) LIKE $q
                    OR LOWER(s.first_name || ' ' || s.last_name) LIKE $q
                ORDER  BY si.started_at DESC";
            cmd.Parameters.AddWithValue("$q", $"%{q}%");

            var list = new List<SitInRecord>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new SitInRecord
                {
                    Id          = r.GetInt32(0),
                    StudentId   = r.GetInt32(1),
                    IdNumber    = r.GetString(2),
                    StudentName = r.GetString(3),
                    Course      = r.GetString(4),
                    YearLevel   = r.GetString(5),
                    Lab         = r.GetString(6),
                    PcNumber    = r.GetString(7),
                    Purpose     = r.GetString(8),
                    Status      = r.GetString(9),
                    StartedAt   = r.GetString(10),
                    EndedAt     = r.IsDBNull(11) ? null : r.GetString(11),
                    Duration    = r.IsDBNull(12) ? null : r.GetString(12)
                });
            }
            return list;
        }

        // ── Stats ─────────────────────────────────────────────────────────────
        public async Task<(int active, int today, int completed, int students)> GetStatsAsync()
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();

            int Get(string sql)
            {
                var c = conn.CreateCommand();
                c.CommandText = sql;
                return Convert.ToInt32(c.ExecuteScalar());
            }

            var active    = Get("SELECT COUNT(*) FROM sit_ins WHERE status = 'active'");
            var today     = Get("SELECT COUNT(*) FROM sit_ins WHERE DATE(started_at) = DATE('now','localtime')");
            var completed = Get("SELECT COUNT(*) FROM sit_ins WHERE status = 'completed'");
            var students  = Get("SELECT COUNT(*) FROM students WHERE is_active = 1");

            return (active, today, completed, students);
        }

        // ── All registered students ───────────────────────────────────────────
        public async Task<List<StudentSummary>> GetAllStudentsAsync()
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT id, id_number,
                       first_name || ' ' || last_name AS full_name,
                       course, year_level, email, is_active
                FROM   students
                ORDER  BY last_name, first_name";

            var list = new List<StudentSummary>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new StudentSummary
                {
                    Id        = r.GetInt32(0),
                    IdNumber  = r.GetString(1),
                    FullName  = r.GetString(2),
                    Course    = r.GetString(3),
                    YearLevel = r.GetString(4),
                    Email     = r.GetString(5),
                    IsActive  = r.GetInt32(6) == 1
                });
            }
            return list;
        }

        // ── Clear all data (preserves admins table) ───────────────────────────
        public async Task<(bool ok, string error)> ClearAllDataAsync()
        {
            try
            {
                await using var conn = new SqliteConnection($"Data Source={_dbPath}");
                await conn.OpenAsync();

                // Delete in FK-safe order: sit_ins first (references students), then students, then announcements
                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    DELETE FROM sit_ins;
                    DELETE FROM students;
                    DELETE FROM announcements;";
                await cmd.ExecuteNonQueryAsync();

                // Reset auto-increment counters so IDs restart from 1
                var reset = conn.CreateCommand();
                reset.CommandText = @"
                    DELETE FROM sqlite_sequence
                    WHERE name IN ('sit_ins', 'students', 'announcements');";
                await reset.ExecuteNonQueryAsync();

                return (true, string.Empty);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        // ── Shared query helper ───────────────────────────────────────────────
        private async Task<List<SitInRecord>> QueryRecordsAsync(string whereClause)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
                SELECT si.id, si.student_id,
                       s.id_number,
                       s.first_name || ' ' || s.last_name AS student_name,
                       s.course, s.year_level,
                       si.lab, si.pc_number, si.purpose,
                       si.status, si.started_at, si.ended_at, si.duration
                FROM   sit_ins si
                JOIN   students s ON s.id = si.student_id
                {whereClause}
                ORDER  BY si.started_at DESC";

            var list = new List<SitInRecord>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new SitInRecord
                {
                    Id          = r.GetInt32(0),
                    StudentId   = r.GetInt32(1),
                    IdNumber    = r.GetString(2),
                    StudentName = r.GetString(3),
                    Course      = r.GetString(4),
                    YearLevel   = r.GetString(5),
                    Lab         = r.GetString(6),
                    PcNumber    = r.GetString(7),
                    Purpose     = r.GetString(8),
                    Status      = r.GetString(9),
                    StartedAt   = r.GetString(10),
                    EndedAt     = r.IsDBNull(11) ? null : r.GetString(11),
                    Duration    = r.IsDBNull(12) ? null : r.GetString(12)
                });
            }
            return list;
        }
    }
}
