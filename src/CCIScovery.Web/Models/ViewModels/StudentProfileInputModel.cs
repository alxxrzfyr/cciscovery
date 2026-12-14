using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CCIScovery.Web.Models.ViewModels;

public sealed class StudentProfileInputModel
{
    [Required, StringLength(120), Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [StringLength(32), Display(Name = "Student number")]
    public string? StudentNumber { get; set; }

    [StringLength(32), Display(Name = "Program code")]
    public string? ProgramCode { get; set; }

    [BindNever]
    public string? Email { get; set; }

    [BindNever]
    public int StudentId { get; set; }
}
