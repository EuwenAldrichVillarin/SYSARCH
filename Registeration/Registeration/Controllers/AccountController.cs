using Microsoft.AspNetCore.Mvc;
using Registration.Models;
using Registration.Services;

namespace Registration.Controllers
{
    public class AccountController : Controller
    {
        private readonly IStudentService _students;

        public AccountController(IStudentService students)
        {
            _students = students;
        }

        // GET: /Account/Login
        [HttpGet]
        public IActionResult Login()
        {
            if (HttpContext.Session.GetString("UserEmail") != null)
                return RedirectToAction("Index", "Home");

            return View(new LoginModel());
        }

        // POST: /Account/Login
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var student = await _students.AuthenticateAsync(model.Email, model.Password);

            if (student is null)
            {
                ModelState.AddModelError(string.Empty, "Invalid ID number or password.");
                return View(model);
            }

            // Store core info in session
            HttpContext.Session.SetString("UserEmail",    student.Email);
            HttpContext.Session.SetString("UserName",     $"{student.FirstName} {student.LastName}");
            HttpContext.Session.SetString("UserIdNumber", student.IdNumber);
            HttpContext.Session.SetInt32 ("UserId",       student.Id);

            // Store photo in session so dashboard shows it immediately
            if (!string.IsNullOrEmpty(student.Photo))
                HttpContext.Session.SetString("UserPhoto", student.Photo);

            if (model.RememberMe)
            {
                Response.Cookies.Append("RememberMe", student.Email, new CookieOptions
                {
                    Expires  = DateTimeOffset.UtcNow.AddDays(30),
                    HttpOnly = true,
                    Secure   = false
                });
            }

            return RedirectToAction("Index", "Home");
        }

        // GET: /Account/Logout
        [HttpGet]
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            Response.Cookies.Delete("RememberMe");
            return RedirectToAction("Login");
        }

        // GET: /Account/ForgotPassword
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }
    }
}
