using System.ComponentModel.DataAnnotations;

namespace Registration.Models
{
    public class LoginModel
    {
        [Required(ErrorMessage = "ID Number is required.")]
        [Display(Name = "ID Number")]
        public string Email { get; set; }  // keeps the name "Email" so controllers still work

        [Required(ErrorMessage = "Password is required.")]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        public string Password { get; set; }

        [Display(Name = "Remember Me")]
        public bool RememberMe { get; set; }
    }
}
