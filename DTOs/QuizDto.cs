using System.ComponentModel.DataAnnotations;

namespace QuizBackend.DTOs;

public class QuizDto
{
    public string Id { get; set; } = string.Empty;

    [Required]
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    [Required]
    public bool IsPublic { get; set; }

    [Required]
    public string PrimaryLanguage { get; set; } = string.Empty;

    [Required]
    public bool EnableTranslation { get; set; }

    [Required]
    public int TtlDays { get; set; }

    public DateTime ExpireAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public string? UserId { get; set; } = string.Empty;

    [Required]
    public List<QuestionDto> Questions { get; set; } = new();
}