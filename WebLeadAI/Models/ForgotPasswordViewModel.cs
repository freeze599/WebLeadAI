
using System.ComponentModel.DataAnnotations;

namespace WebLeadAI.Models;

public class ForgotPasswordViewModel
{
    [Required]
    [EmailAddress]
    [StringLength(254)]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;
}
