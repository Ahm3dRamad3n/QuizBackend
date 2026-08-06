using System.ComponentModel.DataAnnotations;

namespace QuizBackend.DTOs;

public class BanUserDto
{
    public string Identifier { get; set; }

    public int ViolationCount { get; set; }

    public DateTime BannedUntil { get; set; }
}