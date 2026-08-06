using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace QuizBackend.DTOs;

public class QuestionDto
{
    [Required]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("question")]
    public string QuestionText { get; set; } = string.Empty;

    [JsonPropertyName("question_ar")]
    public string QuestionTextAr { get; set; } = string.Empty;

    [Required]
    public List<string> Options { get; set; } = new();

    [Required]
    [JsonPropertyName("options_ar")]
    public List<string> OptionsAr { get; set; } = new();

    [JsonPropertyName("correct_answer")]
    public int? CorrectAnswer { get; set; }

    [JsonPropertyName("correct_answers")]
    public List<int> CorrectAnswers { get; set; } = new();

    public string? Explanation { get; set; }

    [JsonPropertyName("explanation_ar")]
    public string? ExplanationAr { get; set; }

    [JsonPropertyName("image")]
    public string? ImageUrl { get; set; }
}