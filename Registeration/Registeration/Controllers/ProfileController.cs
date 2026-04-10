using Microsoft.AspNetCore.Mvc;
using Registration.Services;

namespace Registration.Controllers
{
    public class ProfileController : Controller
    {
        private readonly IStudentService _students;

        public ProfileController(IStudentService students)
        {
            _students = students;
        }

        // POST /Profile/UploadPhoto
        // Receives { "photoData": "data:image/jpeg;base64,..." }
        [HttpPost]
        public async Task<IActionResult> UploadPhoto([FromBody] PhotoUploadRequest request)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId is null)
                return Unauthorized();

            if (string.IsNullOrWhiteSpace(request?.PhotoData))
                return BadRequest("No photo data received.");

            // Basic validation — must be a base64 image data URL
            if (!request.PhotoData.StartsWith("data:image/"))
                return BadRequest("Invalid image format.");

            // Limit size (~2 MB base64 ≈ 1.5 MB actual)
            if (request.PhotoData.Length > 2_800_000)
                return BadRequest("Image too large. Please use an image under 2 MB.");

            await _students.UpdatePhotoAsync(userId.Value, request.PhotoData);

            // Refresh session so the banner updates on next page load too
            HttpContext.Session.SetString("UserPhoto", request.PhotoData);

            return Ok();
        }
    }

    public class PhotoUploadRequest
    {
        public string? PhotoData { get; set; }
    }
}
