using System.ComponentModel.DataAnnotations;

namespace Registration.Models
{
    public class StudentRegistrationModel
    {
        [Required(ErrorMessage = "Last name is required.")]
        [Display(Name = "Last Name")]
        public string LastName { get; set; } = "";

        [Required(ErrorMessage = "First name is required.")]
        [Display(Name = "First Name")]
        public string FirstName { get; set; } = "";

        [Display(Name = "Middle Name")]
        public string? MiddleName { get; set; }

        [Required(ErrorMessage = "ID number is required.")]
        [Display(Name = "ID Number")]
        public string IdNumber { get; set; } = "";

        [Required(ErrorMessage = "Address is required.")]
        [Display(Name = "Address")]
        public string Address { get; set; } = "";

        [Required(ErrorMessage = "Course is required.")]
        [Display(Name = "Course")]
        public string Course { get; set; } = "";

        [Required(ErrorMessage = "Please select your year level.")]
        [Display(Name = "Year Level")]
        public string YearLevel { get; set; } = "";

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        [Display(Name = "Email")]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "Password is required.")]
        [MinLength(8, ErrorMessage = "Password must be at least 8 characters.")]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        public string Password { get; set; } = "";

        [Required(ErrorMessage = "Please confirm your password.")]
        [Compare("Password", ErrorMessage = "Passwords do not match.")]
        [DataType(DataType.Password)]
        [Display(Name = "Confirm Password")]
        public string ConfirmPassword { get; set; } = "";

        // Dropdown options — populated by Controller
        public List<string> YearLevelOptions { get; set; } = new()
        {
            "1st Year", "2nd Year", "3rd Year", "4th Year",
        };
    }
}
