using Google.Cloud.Firestore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace QuizBackend.Services
{
    public class ExpiredQuizCleanupService : BackgroundService
    {
        private readonly FirestoreDb _firestoreDb;
        private readonly ILogger<ExpiredQuizCleanupService> _logger;

        public ExpiredQuizCleanupService(FirestoreDb firestoreDb, ILogger<ExpiredQuizCleanupService> logger)
        {
            _firestoreDb = firestoreDb;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("ExpiredQuizCleanupService started.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // تنفيذ التنظيف فوراً أو الانتظار لمنتصف الليل بتوقيت مصر
                    var delay = GetDelayUntilNextMidnightEgypt();
                    _logger.LogInformation("Next cleanup scheduled in {Hours:F2} hours.", delay.TotalHours);

                    await Task.Delay(delay, stoppingToken);

                    if (!stoppingToken.IsCancellationRequested)
                    {
                        await DeleteExpiredQuizzesAsync(stoppingToken);
                    }
                }
                catch (TaskCanceledException)
                {
                    // السيرفر بيقفل بشكل طبيعي
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred during expired quizzes cleanup.");
                    // لو حصل خطأ، استنى ساعة وحاول تاني بدل ما الخدمة تقف
                    await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
                }
            }
        }

        private async Task DeleteExpiredQuizzesAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Starting expired quizzes cleanup process...");

            var now = Timestamp.FromDateTime(DateTime.UtcNow);
            var query = _firestoreDb.Collection("quizzes").WhereLessThan("expireAt", now);
            var snapshot = await query.GetSnapshotAsync(cancellationToken);

            if (snapshot.Count == 0)
            {
                _logger.LogInformation("No expired quizzes found. Database is clean.");
                return;
            }

            // Firestore WriteBatch أقصى حد له 500 عملية في المرة الواحدة
            const int batchSize = 500;
            int totalDeleted = 0;

            for (int i = 0; i < snapshot.Documents.Count; i += batchSize)
            {
                var batch = _firestoreDb.StartBatch();
                var chunk = snapshot.Documents.Skip(i).Take(batchSize);

                foreach (var doc in chunk)
                {
                    batch.Delete(doc.Reference);
                    totalDeleted++;
                }

                await batch.CommitAsync(cancellationToken);
            }

            _logger.LogInformation("Successfully deleted {Count} expired quizzes!", totalDeleted);
        }

        private static TimeSpan GetDelayUntilNextMidnightEgypt()
        {
            // التوقيت القياسي لمصر (أو استخدام UTC+2 / UTC+3 حسب التوقيت الصيفي)
            TimeZoneInfo egyptTimeZone;
            try
            {
                egyptTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                // في حالة سيرفرات Linux
                egyptTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
            }

            var nowInEgypt = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, egyptTimeZone);
            var nextMidnightEgypt = nowInEgypt.Date.AddDays(1); // 12:00 AM اليوم التالي
            var delay = nextMidnightEgypt - nowInEgypt;

            return delay > TimeSpan.Zero ? delay : TimeSpan.FromMinutes(1);
        }
    }
}
