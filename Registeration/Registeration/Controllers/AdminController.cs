using Microsoft.AspNetCore.Mvc;
using Registration.Models;
using Registration.Services;

namespace Registration.Controllers
{
    public class AdminController : Controller
    {
        private readonly IAdminService   _admins;
        private readonly ISitInService   _sitIns;
        private readonly IStudentService _students;

        public AdminController(IAdminService admins, ISitInService sitIns, IStudentService students)
        {
            _admins   = admins;
            _sitIns   = sitIns;
            _students = students;
        }

        // GET: /Admin/Login
        [HttpGet]
        public IActionResult Login()
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") != null)
                return RedirectToAction("Dashboard");

            return View("Login_Admin", new AdminLoginModel());
        }

        // POST: /Admin/Login
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(AdminLoginModel model)
        {
            if (!ModelState.IsValid)
                return View("Login_Admin", model);

            var admin = await _admins.AuthenticateAsync(model.EmployeeId, model.Password);

            if (admin is null)
            {
                ModelState.AddModelError(string.Empty, "Invalid Employee ID or password.");
                return View("Login_Admin", model);
            }

            HttpContext.Session.SetString("AdminEmployeeId", admin.EmployeeId);
            HttpContext.Session.SetString("AdminName", $"{admin.FirstName} {admin.LastName}");
            HttpContext.Session.SetInt32("AdminId", admin.Id);

            if (model.RememberMe)
            {
                Response.Cookies.Append("AdminRememberMe", admin.EmployeeId, new CookieOptions
                {
                    Expires  = DateTimeOffset.UtcNow.AddDays(30),
                    HttpOnly = true,
                    Secure   = false
                });
            }

            return RedirectToAction("Dashboard");
        }

        // GET: /Admin/Dashboard
        [HttpGet]
        public IActionResult Dashboard()
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return RedirectToAction("Login");

            return View();
        }

        // GET: /Admin/Logout
        [HttpGet]
        public IActionResult Logout()
        {
            HttpContext.Session.Remove("AdminEmployeeId");
            HttpContext.Session.Remove("AdminName");
            HttpContext.Session.Remove("AdminId");
            Response.Cookies.Delete("AdminRememberMe");
            return RedirectToAction("Login");
        }

        // ── Sit-In API endpoints ──────────────────────────────────────────────

        // GET: /Admin/LookupStudent?idNumber=xxx
        [HttpGet]
        public async Task<IActionResult> LookupStudent(string idNumber)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            if (string.IsNullOrWhiteSpace(idNumber))
                return BadRequest("ID number is required.");

            var result = await _sitIns.LookupStudentAsync(idNumber);
            return Json(result);
        }

        // POST: /Admin/LogSitIn
        [HttpPost]
        public async Task<IActionResult> LogSitIn([FromBody] LogSitInRequest req)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            if (req is null || req.StudentId <= 0 || string.IsNullOrWhiteSpace(req.Lab) || string.IsNullOrWhiteSpace(req.PcNumber))
                return BadRequest("Missing required fields.");

            var (ok, error) = await _sitIns.LogSitInAsync(req.StudentId, req.Lab, req.PcNumber, req.Purpose ?? "");
            if (!ok) return BadRequest(new { error });
            return Ok();
        }

        // POST: /Admin/EndSession
        [HttpPost]
        public async Task<IActionResult> EndSession([FromBody] EndSessionRequest req)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            var (ok, error) = await _sitIns.EndSessionAsync(req.SitInId);
            if (!ok) return BadRequest(new { error });
            return Ok();
        }

        // GET: /Admin/ActiveSessions
        [HttpGet]
        public async Task<IActionResult> ActiveSessions()
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            var sessions = await _sitIns.GetActiveSessionsAsync();
            return Json(sessions);
        }

        // GET: /Admin/AllRecords?date=yyyy-MM-dd&status=active
        [HttpGet]
        public async Task<IActionResult> AllRecords(string? date, string? status)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            var records = await _sitIns.GetAllRecordsAsync(date, status);
            return Json(records);
        }

        // GET: /Admin/SearchStudentRecords?query=xxx
        [HttpGet]
        public async Task<IActionResult> SearchStudentRecords(string query)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            if (string.IsNullOrWhiteSpace(query))
                return Json(new List<object>());

            var records = await _sitIns.GetRecordsByStudentAsync(query);
            return Json(records);
        }

        // GET: /Admin/AllStudents
        [HttpGet]
        public async Task<IActionResult> AllStudents()
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            var students = await _sitIns.GetAllStudentsAsync();
            return Json(students);
        }

        // GET: /Admin/Stats
        [HttpGet]
        public async Task<IActionResult> Stats()
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            var (active, today, completed, students) = await _sitIns.GetStatsAsync();
            return Json(new { active, today, completed, students });
        }

        // ── Leaderboard endpoints ─────────────────────────────────────────────

        // GET: /Admin/Leaderboard?topN=10
        [HttpGet]
        public async Task<IActionResult> Leaderboard(int topN = 10)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            var entries = await _sitIns.GetLeaderboardAsync(topN);
            return Json(entries);
        }

        // POST: /Admin/RewardSessions
        [HttpPost]
        public async Task<IActionResult> RewardSessions([FromBody] RewardSessionsRequest req)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            if (req is null || req.StudentId <= 0 || req.Sessions <= 0)
                return BadRequest(new { error = "Invalid student or session count." });

            var (ok, error) = await _students.RewardSessionsAsync(req.StudentId, req.Sessions);
            if (!ok) return BadRequest(new { error });
            return Ok(new { message = $"✓ {req.Sessions} session(s) added successfully." });
        }

        // ── Announcement endpoints ────────────────────────────────────────────

        // GET: /Admin/GetAnnouncements
        [HttpGet]
        public async Task<IActionResult> GetAnnouncements()
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();
            var list = await _admins.GetAnnouncementsAsync();
            return Json(list);
        }

        // POST: /Admin/PostAnnouncement
        [HttpPost]
        public async Task<IActionResult> PostAnnouncement([FromBody] PostAnnouncementRequest req)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();
            if (string.IsNullOrWhiteSpace(req?.Title) || string.IsNullOrWhiteSpace(req?.Body))
                return BadRequest(new { error = "Title and body are required." });

            var postedBy = HttpContext.Session.GetString("AdminName") ?? "CCS Admin";
            var record   = await _admins.PostAnnouncementAsync(req.Title, req.Body, postedBy);
            return Ok(record);
        }

        // POST: /Admin/DeleteAnnouncement/{id}
        [HttpPost]
        [Route("Admin/DeleteAnnouncement/{id:int}")]
        public async Task<IActionResult> DeleteAnnouncement(int id)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();
            var ok = await _admins.DeleteAnnouncementAsync(id);
            return ok ? Ok() : NotFound();
        }

        // ── Clear Data endpoints ──────────────────────────────────────────────

        // GET: /Admin/ClearData
        [HttpGet]
        public IActionResult ClearData()
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return RedirectToAction("Login");

            return View();
        }

        // POST: /Admin/ClearData
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ClearData([FromBody] object? _ = null)
        {
            if (HttpContext.Session.GetString("AdminEmployeeId") == null)
                return Unauthorized();

            var (ok, error) = await _sitIns.ClearAllDataAsync();
            if (!ok) return BadRequest(new { error });
            return Ok();
        }

        // ── Request DTOs ──────────────────────────────────────────────────────

        public class LogSitInRequest
        {
            public int     StudentId { get; set; }
            public string  Lab       { get; set; } = "";
            public string  PcNumber  { get; set; } = "";
            public string? Purpose   { get; set; }
        }

        public class EndSessionRequest
        {
            public int SitInId { get; set; }
        }

        public class PostAnnouncementRequest
        {
            public string Title { get; set; } = "";
            public string Body  { get; set; } = "";
        }

        public class RewardSessionsRequest
        {
            public int StudentId { get; set; }
            public int Sessions  { get; set; }
        }
    }
}
