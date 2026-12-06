
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class ForgotPasswordViewModel
    {
        [Required(ErrorMessage = "Please enter your email address.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        [StringLength(150, ErrorMessage = "Email address cannot exceed 150 characters.")]
        [Display(Name = "Institutional Email")]
        public string Email { get; set; } = string.Empty;
    }
}
