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
        public int    Id           { get; set; }
        public string IdNumber     { get; set; } = "";
        public string FullName     { get; set; } = "";
        public string Course       { get; set; } = "";
        public string YearLevel    { get; set; } = "";
        public string Email        { get; set; } = "";
        public bool   IsActive     { get; set; }
        public int    SessionsLeft { get; set; }
    }

    public class LeaderboardEntry
    {
        public int    Rank         { get; set; }
        public int    StudentId    { get; set; }
        public string IdNumber     { get; set; } = "";
        public string FullName     { get; set; } = "";
        public string Course       { get; set; } = "";
        public string YearLevel    { get; set; } = "";
        public int    TotalMinutes { get; set; }
        public string TotalTime    { get; set; } = "";   // "Xh Ym" formatted
        public int    SessionCount { get; set; }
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
        Task<List<LeaderboardEntry>>                                 GetLeaderboardAsync(int topN = 10);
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

            // 5. Decrement sessions
            await _students.DecrementSessionsAsync(studentId);

            return (true, string.Empty);
        }

        // ── End an active session ─────────────────────────────────────────────
        public async Task<(bool ok, string error)> EndSessionAsync(int sitInId)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();

            // Fetch the session to compute duration
            var fetch = conn.CreateCommand();
            fetch.CommandText = @"
                SELECT student_id, started_at, status FROM sit_ins WHERE id = $id LIMIT 1";
            fetch.Parameters.AddWithValue("$id", sitInId);

            await using var r = await fetch.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return (false, "Session not found.");
            var studentId  = r.GetInt32(0);
            var startedStr = r.GetString(1);
            var status     = r.GetString(2);
            await r.CloseAsync();

            if (status != "active") return (false, "Session is already completed.");

            // Compute duration
            var endedAt  = DateTime.Now;
            var started  = DateTime.TryParse(startedStr, out var dt) ? dt : endedAt;
            var elapsed  = endedAt - started;
            var durStr   = elapsed.TotalHours >= 1
                ? $"{(int)elapsed.TotalHours}h {elapsed.Minutes}m"
                : $"{elapsed.Minutes}m";

            var update = conn.CreateCommand();
            update.CommandText = @"
                UPDATE sit_ins
                SET status   = 'completed',
                    ended_at = $ended,
                    duration = $dur
                WHERE id = $id";
            update.Parameters.AddWithValue("$ended", endedAt.ToString("yyyy-MM-dd HH:mm:ss"));
            update.Parameters.AddWithValue("$dur",   durStr);
            update.Parameters.AddWithValue("$id",    sitInId);
            await update.ExecuteNonQueryAsync();

            return (true, string.Empty);
        }

        // ── Active sessions ───────────────────────────────────────────────────
        public async Task<List<SitInRecord>> GetActiveSessionsAsync()
            => await QueryRecordsAsync("WHERE si.status = 'active'");

        // ── All records with optional filters ────────────────────────────────
        public async Task<List<SitInRecord>> GetAllRecordsAsync(string? date = null, string? status = null)
        {
            // NOTE: parameterized separately to avoid SQL injection
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();

            var whereParts = new List<string>();
            if (!string.IsNullOrEmpty(date))
            {
                whereParts.Add("DATE(si.started_at) = $date");
                cmd.Parameters.AddWithValue("$date", date);
            }
            if (!string.IsNullOrEmpty(status))
            {
                whereParts.Add("si.status = $status");
                cmd.Parameters.AddWithValue("$status", status);
            }

            var where = whereParts.Count > 0 ? "WHERE " + string.Join(" AND ", whereParts) : "";

            cmd.CommandText = $@"
                SELECT si.id, si.student_id,
                       s.id_number,
                       s.first_name || ' ' || s.last_name AS student_name,
                       s.course, s.year_level,
                       si.lab, si.pc_number, si.purpose,
                       si.status, si.started_at, si.ended_at, si.duration
                FROM   sit_ins si
                JOIN   students s ON s.id = si.student_id
                {where}
                ORDER  BY si.started_at DESC";

            var list = new List<SitInRecord>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(MapRecord(r));
            return list;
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
                list.Add(MapRecord(r));
            return list;
        }

        // ── Leaderboard: top N students by total completed sit-in time ────────
        public async Task<List<LeaderboardEntry>> GetLeaderboardAsync(int topN = 10)
        {
            await using var conn = new SqliteConnection($"Data Source={_dbPath}");
            await conn.OpenAsync();

            // We store duration as text (e.g. "1h 30m" or "45m").
            // The most reliable approach is to use started_at / ended_at timestamps
            // and compute total minutes in SQLite using strftime.
            var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT s.id,
                       s.id_number,
                       s.first_name || ' ' || s.last_name AS full_name,
                       s.course,
                       s.year_level,
                       COUNT(si.id)                                              AS session_count,
                       COALESCE(SUM(
                           CAST((julianday(si.ended_at) - julianday(si.started_at)) * 1440 AS INTEGER)
                       ), 0)                                                     AS total_minutes
                FROM   students s
                LEFT JOIN sit_ins si
                       ON si.student_id = s.id
                      AND si.status     = 'completed'
                      AND si.ended_at   IS NOT NULL
                WHERE  s.is_active = 1
                GROUP  BY s.id
                ORDER  BY total_minutes DESC, session_count DESC
                LIMIT  $topN";
            cmd.Parameters.AddWithValue("$topN", topN);

            var list = new List<LeaderboardEntry>();
            int rank = 1;
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var minutes = r.GetInt32(6);
                list.Add(new LeaderboardEntry
                {
                    Rank         = rank++,
                    StudentId    = r.GetInt32(0),
                    IdNumber     = r.GetString(1),
                    FullName     = r.GetString(2),
                    Course       = r.GetString(3),
                    YearLevel    = r.GetString(4),
                    SessionCount = r.GetInt32(5),
                    TotalMinutes = minutes,
                    TotalTime    = FormatMinutes(minutes)
                });
            }
            return list;
        }

        private static string FormatMinutes(int minutes)
        {
            if (minutes <= 0) return "0m";
            var h = minutes / 60;
            var m = minutes % 60;
            return h > 0 ? $"{h}h {m}m" : $"{m}m";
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
                       course, year_level, email, is_active, sessions_left
                FROM   students
                ORDER  BY last_name, first_name";

            var list = new List<StudentSummary>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new StudentSummary
                {
                    Id           = r.GetInt32(0),
                    IdNumber     = r.GetString(1),
                    FullName     = r.GetString(2),
                    Course       = r.GetString(3),
                    YearLevel    = r.GetString(4),
                    Email        = r.GetString(5),
                    IsActive     = r.GetInt32(6) == 1,
                    SessionsLeft = r.IsDBNull(7) ? 20 : r.GetInt32(7)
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

                var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    DELETE FROM sit_ins;
                    DELETE FROM students;
                    DELETE FROM announcements;";
                await cmd.ExecuteNonQueryAsync();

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

        // ── Shared record mapper ──────────────────────────────────────────────
        private static SitInRecord MapRecord(System.Data.Common.DbDataReader r) => new()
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
        };

        // ── Shared query helper (for simple WHERE strings) ────────────────────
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
                list.Add(MapRecord(r));
            return list;
        }
    }
}
