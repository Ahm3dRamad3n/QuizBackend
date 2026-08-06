using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QuizBackend.DTOs;
using QuizBackend.Services;
using System.Security.Claims;
using System.Threading;

namespace QuizBackend.Controllers;

[ApiController]
[Route("api/quizzes")]
[EnableRateLimiting("PerUser")]
public class QuizzesController : ControllerBase
{
    private readonly FirestoreDataStore _store;

    public QuizzesController(FirestoreDataStore store)
    {
        _store = store;
    }

    [AllowAnonymous]
    [HttpGet("public")]
    public async Task<ActionResult<List<QuizDto>>> GetPublicQuizzes(CancellationToken cancellationToken)
    {
        var quizzes = await _store.GetPublicQuizzesAsync(cancellationToken);
        return Ok(quizzes.ToList());
    }

    [AllowAnonymous]
    [HttpGet("userId={id}")]
    public async Task<ActionResult<List<QuizDto>>> GetPublicUserQuizzes(string id, CancellationToken cancellationToken)
    {
        var quizzes = await _store.GetPublicUserQuizzes(id, cancellationToken);
        return Ok(quizzes.ToList());
    }

    [HttpGet("my-quizzes")]
    public async Task<ActionResult<List<QuizDto>>> GetMyQuizzes(CancellationToken cancellationToken)
    {
        var currentUserId = User.GetFirebaseUserId();
        if (currentUserId is null)
        {
            return Unauthorized();
        }

        var quizzes = await _store.GetUserQuizzesAsync(currentUserId, cancellationToken);
        return Ok(quizzes.ToList());
    }

    [HttpPost]
    public async Task<ActionResult<QuizDto>> CreateQuiz([FromBody] QuizDto createQuizDto, CancellationToken cancellationToken)
    {
        var currentUserId = User.GetFirebaseUserId();
        if (currentUserId is null)
        {
            return Unauthorized();
        }

        (bool validateResult, string validationError) =  _store.ValidateQuizData(createQuizDto);
        if (!validateResult)
        {
            return BadRequest(validationError);
        }

        int NumOfQuiziesForUser = await _store.GetUserQuizzesCountAsync(currentUserId, cancellationToken);
        if (NumOfQuiziesForUser >= 10)
        {
            return BadRequest("You have reached the maximum number of quizzes allowed (10).");
        }

        var quiz = await _store.CreateQuizAsync(currentUserId, createQuizDto, cancellationToken);
        return CreatedAtAction(nameof(GetQuizById), new { id = quiz.Id }, quiz);
    }


    [AllowAnonymous]
    [HttpGet("quizId={id}")]
    public async Task<ActionResult<QuizDto>> GetQuizById(string id, CancellationToken cancellationToken)
    {
        var quiz = await _store.GetQuizAsync(id, cancellationToken);

        if (quiz is null)
        {
            return NotFound();
        }

        if (!quiz.IsPublic)
        {
            var currentUserId = User.GetFirebaseUserId();

            if (currentUserId is null)
            {
                return Unauthorized(new { message = "This quiz is private. Please log in." });
            }

            if (!string.Equals(quiz.UserId, currentUserId, StringComparison.Ordinal))
            {
                return Forbid();
            }
        }

        return Ok(quiz);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<QuizDto>> UpdateQuiz(string id, [FromBody] QuizDto updateQuizDto, CancellationToken cancellationToken)
    {
        var currentUserId = User.GetFirebaseUserId();
        if (currentUserId is null)
        {
            return Unauthorized();
        }

        var quiz = await _store.GetQuizAsync(id, cancellationToken);
        if (quiz is null)
        {
            return NotFound();
        }

        if (!string.Equals(quiz.UserId, currentUserId, StringComparison.Ordinal))
        {
            return Forbid();
        }

        (bool validateResult, string validationError) =  _store.ValidateQuizData(updateQuizDto);
        if (!validateResult)
        {
            return BadRequest(validationError);
        }

        var updatedQuiz = await _store.UpdateQuizAsync(quiz, currentUserId, updateQuizDto, cancellationToken);
        if (updatedQuiz is null)
        {
            return NotFound();
        }

        return Ok(updatedQuiz);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteQuiz(string id, CancellationToken cancellationToken)
    {
        var currentUserId = User.GetFirebaseUserId();
        if (currentUserId is null)
        {
            return Unauthorized();
        }

        var quiz = await _store.GetQuizAsync(id, cancellationToken);
        if (quiz is null)
        {
            return NotFound();
        }

        if (!string.Equals(quiz.UserId, currentUserId, StringComparison.Ordinal))
        {
            return Forbid();
        }

        await _store.DeleteQuizAsync(id, currentUserId, cancellationToken);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpPost("{id}/extend")]
    public async Task<IActionResult> ExtendQuiz(string id, CancellationToken cancellationToken)
    {
        var quiz = await _store.GetQuizAsync(id, cancellationToken);
        if (quiz is null)
        {
            return NotFound();
        }

        (bool IsSuccess, string ErrorMessage) = await _store.ExtendQuizAsync(id, cancellationToken);
        if (!IsSuccess)
        {
            return BadRequest(ErrorMessage);
        }
        return NoContent();
    }
}