using Microsoft.AspNetCore.Mvc;
using Registration.Models;
using Registration.Services;

namespace Registration.Controllers
{
    public class HomeController : Controller
    {
        private readonly IStudentService _students;
        private readonly ISitInService   _sitIns;

        public HomeController(IStudentService students, ISitInService sitIns)
        {
            _students = students;
            _sitIns   = sitIns;
        }

        // GET /
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            // If logged in → show dashboard
            if (HttpContext.Session.GetString("UserEmail") != null)
            {
                var userId = HttpContext.Session.GetInt32("UserId") ?? 0;
                ViewBag.SessionsLeft = await _students.GetSessionsLeftAsync(userId);
                return View("Dashboard");
            }

            // Otherwise → show public landing page
            var model = new LandingPageModel
            {
                EmploymentRate = "98%",
                PartnerCount   = "42+",
                StudentCount   = 2400,

                Programs = new List<ProgramModel>
                {
                    new() {
                        Icon = "💻", Tag = "★ Most Popular", IsFeatured = true,
                        Name = "B.S. Computer Science",
                        Description = "Master algorithms, systems design, and software engineering fundamentals.",
                        Years = 4, Units = 142
                    },
                    new() {
                        Icon = "🤖", Tag = "New Track",
                        Name = "B.S. Artificial Intelligence",
                        Description = "Dive deep into machine learning, neural networks, and intelligent systems.",
                        Years = 4, Units = 148
                    },
                    new() {
                        Icon = "📊", Tag = "High Demand",
                        Name = "B.S. Data Science",
                        Description = "Transform raw data into actionable insights using statistics and analytics.",
                        Years = 4, Units = 136
                    },
                    new() {
                        Icon = "🔐", Tag = "DICT Aligned",
                        Name = "B.S. Cybersecurity",
                        Description = "Defend digital infrastructure and master ethical hacking.",
                        Years = 4, Units = 140
                    },
                    new() {
                        Icon = "🌐", Tag = "Industry Ready",
                        Name = "B.S. Information Technology",
                        Description = "Bridge business and technology — manage systems and enterprise software.",
                        Years = 4, Units = 130
                    },
                    new() {
                        Icon = "📱", Tag = "2-Year Track",
                        Name = "Associate in Computing",
                        Description = "A fast-track practical program for aspiring developers.",
                        Years = 2, Units = 72
                    },
                },

                Faculty = new List<FacultyModel>
                {
                    new() { Avatar = "👩‍💻", Name = "Dr. Ana Reyes, Ph.D.",
                            Role = "Dean, College of Computer Studies",
                            Specialization = "Machine Learning · AI Ethics" },
                    new() { Avatar = "👨‍🔬", Name = "Prof. Marco Santos",
                            Role = "Head, Software Engineering Dept.",
                            Specialization = "Systems Architecture · DevOps" },
                    new() { Avatar = "👩‍🏫", Name = "Dr. Lena Cruz, Ph.D.",
                            Role = "Lead, Data Science Program",
                            Specialization = "Big Data · Statistical Modeling" },
                    new() { Avatar = "🧑‍💼", Name = "Prof. James Tan",
                            Role = "Head, Cybersecurity Program",
                            Specialization = "Ethical Hacking · Network Security" },
                },

                Events = new List<EventModel>
                {
                    new() { Day = "15", Month = "Mar", Type = "Competition", Icon = "🏆",
                            Title = "CCS Hackathon 2025: Build for Impact",
                            Description = "48-hour hackathon open to all CCS students. ₱50K+ in prizes." },
                    new() { Day = "22", Month = "Mar", Type = "Seminar", Icon = "🎤",
                            Title = "Tech Talk: AI in the Philippine Workforce",
                            Description = "Industry leaders from Google, Globe, and Accenture share insights." },
                    new() { Day = "05", Month = "Apr", Type = "Career Fair", Icon = "🎓",
                            Title = "CCS Job Fair & Internship Expo",
                            Description = "Connect with 40+ tech companies actively hiring fresh grads." },
                }
            };

            return View(model);
        }

        // GET /Home/Leaderboard?topN=10
        // Accessible to logged-in students
        [HttpGet]
        public async Task<IActionResult> Leaderboard(int topN = 10)
        {
            if (HttpContext.Session.GetString("UserEmail") == null)
                return Unauthorized();

            var entries = await _sitIns.GetLeaderboardAsync(topN);
            return Json(entries);
        }
    }
}
