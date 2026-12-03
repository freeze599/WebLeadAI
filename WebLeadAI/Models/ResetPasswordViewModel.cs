
using System.ComponentModel.DataAnnotations;

namespace WebLeadAI.Models;

public class ResetPasswordViewModel
{
    [Required]
    [StringLength(256)]
    public string UserId { get; set; } = string.Empty;

    [Required]
    [StringLength(4096)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(128, MinimumLength = 10)]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string Password { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [Compare(nameof(Password))]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
