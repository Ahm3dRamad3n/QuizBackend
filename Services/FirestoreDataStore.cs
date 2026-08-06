using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Mvc;
using QuizBackend.DTOs;
using System.Globalization;

namespace QuizBackend.Services;

public sealed class FirestoreDataStore
{
    private const string QuizzesCollectionName = "quizzes";

    private readonly FirestoreDb _db;

    public FirestoreDataStore(FirestoreDb db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<QuizDto>> GetPublicQuizzesAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = await _db.Collection(QuizzesCollectionName).GetSnapshotAsync(cancellationToken);
        return snapshot.Documents
            .Where(document => document.Exists && GetBool(document.ToDictionary(), "isPublic"))
            .Select(MapQuiz)
            .OrderByDescending(quiz => quiz.CreatedAt)
            .ToList();
    }
    public async Task<IReadOnlyList<QuizDto>> GetPublicUserQuizzes(string userId, CancellationToken cancellationToken = default)
    {
        var snapshot = await _db.Collection(QuizzesCollectionName).GetSnapshotAsync(cancellationToken);
        return snapshot.Documents
            .Where(document => document.Exists && string.Equals(GetString(document.ToDictionary(), "userId"), userId, StringComparison.Ordinal) && GetBool(document.ToDictionary(), "isPublic"))
            .Select(MapQuiz)
            .OrderByDescending(quiz => quiz.UpdatedAt)
            .ToList();
    }

    public async Task<IReadOnlyList<QuizDto>> GetUserQuizzesAsync(string userId, CancellationToken cancellationToken = default)
    {
        var snapshot = await _db.Collection(QuizzesCollectionName).GetSnapshotAsync(cancellationToken);
        return snapshot.Documents
            .Where(document => document.Exists && string.Equals(GetString(document.ToDictionary(), "userId"), userId, StringComparison.Ordinal))
            .Select(MapQuiz)
            .OrderByDescending(quiz => quiz.UpdatedAt)
            .ToList();
    }
    
    public async Task<int> GetUserQuizzesCountAsync(string userId, CancellationToken cancellationToken = default)
    {
        var snapshot = await _db.Collection(QuizzesCollectionName).GetSnapshotAsync(cancellationToken);
        return snapshot.Documents
            .Count(document => document.Exists && string.Equals(GetString(document.ToDictionary(), "userId"), userId, StringComparison.Ordinal));
    }

    public async Task<QuizDto?> GetQuizAsync(string quizId, CancellationToken cancellationToken = default)
    {
        var snapshot = await _db.Collection(QuizzesCollectionName).Document(quizId).GetSnapshotAsync(cancellationToken);
        return snapshot.Exists ? MapQuiz(snapshot) : null;
    }

    public (bool , string) ValidateQuizData(QuizDto dto)
    {
        if (dto is null)
        {
            return (false, "Quiz data is required.");
        }
        int sizeInBytes = System.Text.Encoding.UTF8.GetByteCount(System.Text.Json.JsonSerializer.Serialize(dto));
        if (sizeInBytes > 1_000_000)
        {
            double sizeInMB = sizeInBytes / (1000.0 * 1000.0);
            return (false, "Quiz data exceeds the maximum allowed size of 1 MB. Current size: " + sizeInMB.ToString("F2") + " MB.");
        }
        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            return (false, "Quiz name is required.");
        }
        if (dto.Name.Length > 100)
        {
            return (false, "Quiz name must not exceed 100 characters.");
        }
        if (!string.IsNullOrWhiteSpace(dto.Description) && dto.Description.Length > 250)
        {
            return (false, "Quiz description must not exceed 250 characters.");
        }
        if (dto.Questions is null || !dto.Questions.Any())
        {
            return (false, "At least one question is required.");
        }
        if (dto.Questions.Count > 200)
        {
            return (false, "A maximum of 200 questions is allowed.");
        }
        if (dto.TtlDays != 3 && dto.TtlDays != 7 && dto.TtlDays != 30)
        {
            return (false, "TTL days must be either 3, 7, or 30.");
        }
        if (dto.PrimaryLanguage != "en" && dto.PrimaryLanguage != "ar")
        {
            return (false, "Primary language must be either 'en' or 'ar'.");
        }
        if (dto.Questions.Any(q => q.Type != "choice" && q.Type != "multiple_choice" && q.Type != "true_false"))
        {
            return (false, "Question type must be either 'choice', 'multiple_choice', or 'true_false'.");
        }
        foreach (var question in dto.Questions)
        {
            if (question.Options is null || !question.Options.Any())
            {
                return (false, "Each question must have at least one option.");
            }
            if (question.Options.Count > 10)
            {
                return (false, "A maximum of 10 options is allowed for each question.");
            }
            if (question.Type == "true_false" && question.Options.Count != 2)
            {
                return (false, "True/false questions must have exactly two options.");
            }
            if (question.Type == "multiple_choice" && (question.CorrectAnswers is null || !question.CorrectAnswers.Any()))
            {
                return (false, "Multiple choice questions must have at least one correct answer.");
            }
            if ((question.Type == "choice" || question.Type == "true_false") && question.CorrectAnswer is null)
            {
                return (false, "Choice and true/false questions must have a correct answer.");
            }
        }
        if (dto.Questions.Any(q => !string.IsNullOrWhiteSpace(q.ImageUrl) && !Uri.IsWellFormedUriString(q.ImageUrl, UriKind.Absolute)))
        {
            return (false, "Question image URLs must be valid absolute URLs.");
        }
        if (dto.Questions.Any(q => !string.IsNullOrWhiteSpace(q.ImageUrl) && q.ImageUrl.Length > 1000))
        {
            return (false, "Question image URLs must not exceed 1000 characters.");
        }
        if (dto.EnableTranslation)
        {
            foreach (var question in dto.Questions)
            {
                if (string.IsNullOrWhiteSpace(question.QuestionText) || string.IsNullOrWhiteSpace(question.QuestionTextAr))
                {
                    return (false, "Question text is required in both English and Arabic when translation is enabled.");
                }
                if (question.QuestionText.Length > 1000 || question.QuestionTextAr.Length > 1000)
                {
                    return (false, "Question text must not exceed 1000 characters in either language.");
                }
                if (!string.IsNullOrWhiteSpace(question.Explanation) && question.Explanation.Length > 1000)
                {
                    return (false, "Question explanation must not exceed 1000 characters.");
                }
                if (!string.IsNullOrWhiteSpace(question.ExplanationAr) && question.ExplanationAr.Length > 1000)
                {
                    return (false, "Arabic translation for question explanation must not exceed 1000 characters.");
                }
                foreach (var option in question.Options)
                {
                    if (string.IsNullOrWhiteSpace(option) || option.Length > 300)
                    {
                        return (false, "Question options are required and must not exceed 300 characters.");
                    }
                }
                foreach (var optionAr in question.OptionsAr)
                {
                    if (string.IsNullOrWhiteSpace(optionAr) || optionAr.Length > 300)
                    {
                        return (false, "Arabic translation for question options is required and must not exceed 300 characters.");
                    }
                }
            }
        }
        else
        {
            if (dto.PrimaryLanguage == "ar")
            {
                foreach (var question in dto.Questions)
                {
                    if (string.IsNullOrWhiteSpace(question.QuestionTextAr) || question.QuestionTextAr.Length > 1000)
                    {
                        return (false, "Arabic question text is required and must not exceed 1000 characters.");
                    }
                    if (!string.IsNullOrWhiteSpace(question.ExplanationAr) && question.ExplanationAr.Length > 1000)
                    {
                        return (false, "Arabic question explanation must not exceed 1000 characters.");
                    }
                    foreach (var optionAr in question.OptionsAr)
                    {
                        if (string.IsNullOrWhiteSpace(optionAr) || optionAr.Length > 300)
                        {
                            return (false, "Arabic question options are required and must not exceed 300 characters.");
                        }
                    }
                }
            }
            else
            {
                foreach (var question in dto.Questions)
                {
                    if (string.IsNullOrWhiteSpace(question.QuestionText) || question.QuestionText.Length > 1000)
                    {
                        return (false, "Question text is required and must not exceed 1000 characters.");
                    }
                    if (!string.IsNullOrWhiteSpace(question.Explanation) && question.Explanation.Length > 1000)
                    {
                        return (false, "Question explanation must not exceed 1000 characters.");
                    }
                    foreach (var option in question.Options)
                    {
                        if (string.IsNullOrWhiteSpace(option) || option.Length > 300)
                        {
                            return (false, "Question options are required and must not exceed 300 characters.");
                        }
                    }
                }
            }
        }
        return (true, string.Empty);
    }

    public async Task<QuizDto> CreateQuizAsync(string userId, QuizDto dto, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var calculatedExpireAt = now.AddDays(dto.TtlDays);

        var document = BuildQuizDocument(userId, dto.Name, dto.Description, dto.IsPublic, dto.PrimaryLanguage, dto.EnableTranslation, dto.TtlDays, calculatedExpireAt, now, now, dto.Questions);
        var docRef = await _db.Collection(QuizzesCollectionName).AddAsync(document, cancellationToken);
        var safeDocument = document.ToDictionary(k => k.Key, v => v.Value ?? string.Empty);
        safeDocument.Add("Id", docRef.Id);
        return MapQuiz(safeDocument);
    }

    public async Task<QuizDto?> UpdateQuizAsync(QuizDto existing, string userId, QuizDto dto, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var calculatedExpireAt = now.AddDays(dto.TtlDays);

        var document = BuildQuizDocument(userId, dto.Name, dto.Description, dto.IsPublic, dto.PrimaryLanguage, dto.EnableTranslation, dto.TtlDays, calculatedExpireAt, existing.CreatedAt, now, dto.Questions);
        await _db.Collection(QuizzesCollectionName).Document(existing.Id).SetAsync(document, cancellationToken: cancellationToken);
        var safeDocument = document.ToDictionary(k => k.Key, v => v.Value ?? string.Empty);
        safeDocument.Add("Id", existing.Id);
        return MapQuiz(safeDocument);
    }

    public async Task<bool> DeleteQuizAsync(string quizId, string userId, CancellationToken cancellationToken = default)
    {
        await _db.Collection(QuizzesCollectionName).Document(quizId).DeleteAsync(cancellationToken: cancellationToken);
        return true;
    }

    public async Task DeleteAllQuizzesForUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var snapshot = await _db.Collection(QuizzesCollectionName).GetSnapshotAsync(cancellationToken);
        var deletes = snapshot.Documents
            .Where(document => document.Exists && string.Equals(GetString(document.ToDictionary(), "userId"), userId, StringComparison.Ordinal))
            .Select(document => document.Reference.DeleteAsync(cancellationToken: cancellationToken));

        await Task.WhenAll(deletes);
    }

    public async Task<(bool IsSuccess, string ErrorMessage)> ExtendQuizAsync(string quizId, CancellationToken cancellationToken = default)
    {
        var existing = await GetQuizAsync(quizId, cancellationToken);
        if (existing is null)
        {
            return (false, "NotFound"); 
        }

        var now = DateTime.UtcNow;
        var newExpireAt = now.AddDays(existing.TtlDays);

        if (existing.ExpireAt > newExpireAt)
        {
            return (false, "Cannot extend the quiz as it has already been extended beyond the new expiration date.");
        }

        if (existing.ExpireAt.Date == newExpireAt.Date)
        {
            return (true, string.Empty); 
        }

        var updates = new Dictionary<string, object>
    {
        { "expireAt", Timestamp.FromDateTime(DateTime.SpecifyKind(newExpireAt, DateTimeKind.Utc)) },
        { "updatedAt",Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc)) }
    };

        await _db.Collection(QuizzesCollectionName).Document(quizId).UpdateAsync(updates, cancellationToken: cancellationToken);

        return (true, string.Empty);
    }

    private static Dictionary<string, object?> BuildQuizDocument(
        string userId,
        string name,
        string? description,
        bool isPublic,
        string primaryLanguage,
        bool enableTranslation,
        int ttlDays,
        DateTime expireAt,
        DateTime createdAt,
        DateTime updatedAt,
        IReadOnlyCollection<QuestionDto> questions)
    {
        return new Dictionary<string, object?>
        {
            ["name"] = NormalizeOptionalString(name),
            ["description"] = NormalizeOptionalString(description),
            ["isPublic"] = isPublic,
            ["primaryLanguage"] = primaryLanguage,
            ["enableTranslation"] = enableTranslation,
            ["ttlDays"] = ttlDays,
            ["expireAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(expireAt, DateTimeKind.Utc)),
            ["createdAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(createdAt, DateTimeKind.Utc)),
            ["updatedAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(updatedAt, DateTimeKind.Utc)),
            ["userId"] = userId,
            ["questions"] = questions.Select(BuildQuestionDocument).ToList()
        };
    }

    private static Dictionary<string, object?> BuildQuestionDocument(QuestionDto dto)
    {
        return new Dictionary<string, object?>
        {
            ["type"] = dto.Type,
            ["question"] = NormalizeOptionalString(dto.QuestionText),
            ["question_ar"] = NormalizeOptionalString(dto.QuestionTextAr),
            ["options"] = (dto.Options ?? new List<string>()).Select(NormalizeOptionalString).ToList(),
            ["options_ar"] = (dto.OptionsAr ?? new List<string>()).Select(NormalizeOptionalString).ToList(),
            ["correct_answer"] = dto.CorrectAnswer,
            ["correct_answers"] = (dto.CorrectAnswers ?? new List<int>()).ToList(),
            ["explanation"] = NormalizeOptionalString(dto.Explanation),
            ["explanation_ar"] = NormalizeOptionalString(dto.ExplanationAr),
            ["image"] = NormalizeOptionalString(dto.ImageUrl)
        };
    }

    private static QuizDto MapQuiz(DocumentSnapshot snapshot)
    {
        var safeData = snapshot.ToDictionary();
        safeData.Add("Id", snapshot.Id);
        return MapQuiz(safeData);
    }

    private static QuizDto MapQuiz(IReadOnlyDictionary<string, object> data)
    {
        int ttlDays = GetInt(data, "ttlDays");
        return new QuizDto
        {
            Id = GetString(data, "Id"),
            Name = GetString(data, "name"),
            Description = GetNullableString(data, "description"),
            IsPublic = GetBool(data, "isPublic"),
            PrimaryLanguage = GetString(data, "primaryLanguage", "en"),
            EnableTranslation = GetBool(data, "enableTranslation"),
            TtlDays = ttlDays,
            ExpireAt = GetDateTime(data, "expireAt") ?? DateTime.UtcNow.AddDays(ttlDays),
            CreatedAt = GetDateTime(data, "createdAt") ?? DateTime.UtcNow,
            UpdatedAt = GetDateTime(data, "updatedAt") ?? DateTime.UtcNow,
            UserId = GetString(data, "userId"),
            Questions = GetQuestions(data, "questions")
        };
    }

    private static List<QuestionDto> GetQuestions(IReadOnlyDictionary<string, object> data, string fieldName)
    {
        if (!data.TryGetValue(fieldName, out var rawValue) || rawValue is not IEnumerable<object> rawQuestions)
        {
            return new List<QuestionDto>();
        }

        return rawQuestions
            .Select(question => question as IReadOnlyDictionary<string, object> ?? question as Dictionary<string, object>)
            .Where(question => question is not null)
            .Select(question => MapQuestion(question!))
            .ToList();
    }

    private static QuestionDto MapQuestion(IReadOnlyDictionary<string, object> data)
    {
        return new QuestionDto
        {
            Type = GetString(data, "type", "choice"),
            QuestionText = GetString(data, "question"),
            QuestionTextAr = GetString(data, "question_ar"),
            Options = GetStringList(data, "options"),
            OptionsAr = GetStringList(data, "options_ar"),
            CorrectAnswer = GetNullableInt(data, "correct_answer"),
            CorrectAnswers = GetIntList(data, "correct_answers"),
            Explanation = GetNullableString(data, "explanation"),
            ExplanationAr = GetNullableString(data, "explanation_ar"),
            ImageUrl = GetNullableString(data, "image")
        };
    }

    private static List<string> GetStringList(IReadOnlyDictionary<string, object> data, string fieldName)
    {
        if (!data.TryGetValue(fieldName, out var rawValue) || rawValue is not IEnumerable<object> values)
        {
            return new List<string>();
        }

        return values.Select(item => item?.ToString() ?? string.Empty).ToList();
    }

    private static List<int> GetIntList(IReadOnlyDictionary<string, object> data, string fieldName)
    {
        if (!data.TryGetValue(fieldName, out var rawValue) || rawValue is not IEnumerable<object> values)
        {
            return new List<int>();
        }

        return values
            .Select(item => item switch
            {
                int value => value,
                long value => (int)value,
                double value => (int)value,
                string text when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) => value,
                _ => (int?)null
            })
            .Where(value => value.HasValue)
            .Select(value => value!.Value)
            .ToList();
    }

    private static string GetString(IReadOnlyDictionary<string, object> data, string fieldName, string defaultValue = "")
    {
        return GetNullableString(data, fieldName) ?? defaultValue;
    }

    private static string? GetNullableString(IReadOnlyDictionary<string, object> data, string fieldName)
    {
        if (!data.TryGetValue(fieldName, out var rawValue) || rawValue is null)
        {
            return null;
        }

        return rawValue switch
        {
            string text => string.IsNullOrWhiteSpace(text) ? null : text,
            Timestamp timestamp => timestamp.ToDateTime().ToString("O", CultureInfo.InvariantCulture),
            DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
            _ => rawValue.ToString()
        };
    }

    private static bool GetBool(IReadOnlyDictionary<string, object> data, string fieldName)
    {
        if (!data.TryGetValue(fieldName, out var rawValue) || rawValue is null)
        {
            return false;
        }

        return rawValue switch
        {
            bool value => value,
            string text when bool.TryParse(text, out var value) => value,
            _ => false
        };
    }

    private static int GetInt(IReadOnlyDictionary<string, object> data, string fieldName)
    {
        if (!data.TryGetValue(fieldName, out var rawValue) || rawValue is null)
        {
            return 0;
        }

        return rawValue switch
        {
            int value => value,
            long value => (int)value,
            double value => (int)value,
            string text when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) => value,
            _ => 0
        };
    }

    private static int? GetNullableInt(IReadOnlyDictionary<string, object> data, string fieldName)
    {
        if (!data.TryGetValue(fieldName, out var rawValue) || rawValue is null)
        {
            return null;
        }

        return rawValue switch
        {
            int value => value,
            long value => (int)value,
            double value => (int)value,
            string text when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) => value,
            _ => null
        };
    }

    private static DateTime? GetDateTime(IReadOnlyDictionary<string, object> data, string fieldName)
    {
        if (!data.TryGetValue(fieldName, out var rawValue) || rawValue is null)
        {
            return null;
        }

        return rawValue switch
        {
            Timestamp timestamp => timestamp.ToDateTime(),
            DateTime dateTime => DateTime.SpecifyKind(dateTime, DateTimeKind.Utc),
            string text when DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value) => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            _ => null
        };
    }

    private static string NormalizeOptionalString(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
    }
}