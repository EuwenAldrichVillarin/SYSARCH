using Microsoft.AspNetCore.Mvc;
using Registration.Models;
using Registration.Services;

namespace Registration.Controllers
{
    public class RegistrationController : Controller
    {
        private readonly IStudentService _students;

        public RegistrationController(IStudentService students)
        {
            _students = students;
        }

        // GET /Registration
        [HttpGet]
        public IActionResult Index()
        {
            return View(new StudentRegistrationModel());
        }

        // POST /Registration
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(StudentRegistrationModel model)
        {
            // Re-populate dropdown options (not posted back by the browser)
            model.YearLevelOptions = new StudentRegistrationModel().YearLevelOptions;

            if (!ModelState.IsValid)
                return View(model);

            // Extra server-side duplicate checks (fast DB round-trips)
            if (await _students.EmailExistsAsync(model.Email))
            {
                ModelState.AddModelError(nameof(model.Email), "That e-mail is already registered.");
                return View(model);
            }

            if (await _students.IdNumberExistsAsync(model.IdNumber))
            {
                ModelState.AddModelError(nameof(model.IdNumber), "That ID number is already registered.");
                return View(model);
            }

            var (success, error) = await _students.RegisterAsync(model);

            if (!success)
            {
                ModelState.AddModelError(string.Empty, error);
                return View(model);
            }

            TempData["SuccessMessage"] = "🎉 Account created! You can now log in.";
            return RedirectToAction(nameof(Success));
        }

        // GET /Registration/Success
        [HttpGet]
        public IActionResult Success()
        {
            return View();
        }
    }
}
