
using System.ComponentModel.DataAnnotations;

namespace SIMS.Models.ViewModels
{
    public class ForgotPasswordViewModel
    {
        [Required(ErrorMessage = "Please enter your email or account identifier.")]
        [StringLength(100, ErrorMessage = "The account identifier is too long.")]
        [RegularExpression(@"[^\p{C}]+",
            ErrorMessage = "Please enter a valid account identifier.")]
        [Display(Name = "Email or Account Identifier")]
        public string Identifier { get; set; } = string.Empty;
    }
}
