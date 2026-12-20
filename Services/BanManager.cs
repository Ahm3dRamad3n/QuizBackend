using Google.Cloud.Firestore;
using QuizBackend.DTOs;
using System.Collections.Concurrent;

namespace QuizBackend.Services;

public class BanManager
{
    private readonly FirestoreDb _db;
    private const string CollectionName = "BannedUsers"; // اسم الكوليكشن في فايربيز


    private static readonly int[] _banDurations = { 10, 30, 60, 120, 300, 600, 1440 };
    public const int MaxBanMinutes = 1440;

    // تاريخ بعيد بيتخزن مع الحظر الدائم بس (الحظر الدائم بيتحدد بعلم permanent)
    private static readonly DateTime PermanentBanEndUtc = new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc); // year 9999, December 31st, 23:59:59 UTC 

    private readonly ConcurrentDictionary<string, byte> _permanentBans = new();
    private readonly ConcurrentDictionary<string, int> _violationCounts = new();
    private readonly ConcurrentDictionary<string, DateTime> _bannedUntil = new();

    public BanManager(FirestoreDb db)
    {
        _db = db;
    }

    public async Task LoadBannedUsersAsync()
    {
        var snapshot = await _db.Collection(CollectionName).GetSnapshotAsync();
        if (snapshot != null)
        {
            foreach (var doc in snapshot.Documents)
            {
                var data = doc.ToDictionary();
                string id = doc.Id;

                // وثيقة ناقصة أو تالفة ما توقفش إقلاع السيرفر
                if (!data.TryGetValue("bannedUntil", out var untilRaw))
                {
                    continue;
                }

                if (untilRaw is not Timestamp untilStamp)
                {
                    continue;
                }

                int count = data.TryGetValue("violationCount", out var countRaw) ? Convert.ToInt32(countRaw) : 1;
                bool permanent = data.TryGetValue("permanent", out var permanentRaw) && permanentRaw is true;

                _violationCounts[id] = Math.Clamp(count, 1, _banDurations.Length);
                _bannedUntil[id] = permanent ? PermanentBanEndUtc : untilStamp.ToDateTime().ToUniversalTime();

                if (permanent)
                {
                    _permanentBans[id] = 1;
                }
            }
        }
    }

    public async Task<List<BanUserDto>> GetAllBannedUsersAsync()
    {
        var snapshot = await _db.Collection(CollectionName).GetSnapshotAsync();
        var bannedUsers = new List<BanUserDto>();

        if (snapshot != null)
        {
            foreach (var doc in snapshot.Documents)
            {
                var data = doc.ToDictionary();

                bannedUsers.Add(new BanUserDto
                {
                    Identifier = doc.Id,
                    ViolationCount = data.ContainsKey("violationCount") ? Convert.ToInt32(data["violationCount"]) : 0,
                    BannedUntil = data.ContainsKey("bannedUntil")
                        ? ((Timestamp)data["bannedUntil"]).ToDateTime().ToUniversalTime()
                        : DateTime.MinValue
                });
            }
        }

        return bannedUsers;
    }

    public async Task<List<BanUserDto>> GetCurrentlyBannedUsersAsync()
    {
        var currentTimestamp = Timestamp.FromDateTime(DateTime.UtcNow);

        var snapshot = await _db.Collection(CollectionName)
                                .WhereGreaterThan("bannedUntil", currentTimestamp)
                                .GetSnapshotAsync();

        var bannedUsers = new List<BanUserDto>();

        if (snapshot != null)
        {
            foreach (var doc in snapshot.Documents)
            {
                var data = doc.ToDictionary();

                bannedUsers.Add(new BanUserDto
                {
                    Identifier = doc.Id,
                    ViolationCount = data.ContainsKey("violationCount") ? Convert.ToInt32(data["violationCount"]) : 0,
                    BannedUntil = data.ContainsKey("bannedUntil")
                        ? ((Timestamp)data["bannedUntil"]).ToDateTime().ToUniversalTime()
                        : DateTime.MinValue
                });
            }
        }

        return bannedUsers;
    }

    public bool IsBanned(string? identifier, out DateTime? bannedUntil)
    {
        if (identifier is null)
        {
            bannedUntil = null;
            return false;
        }

        if (_bannedUntil.TryGetValue(identifier, out var until) && until > DateTime.UtcNow)
        {
            bannedUntil = until;
            return true;
        }
        bannedUntil = null;
        return false;
    }

    public bool IsPermanentlyBanned(string identifier)
    {
        return !string.IsNullOrWhiteSpace(identifier) && _permanentBans.ContainsKey(identifier);
    }

    // حظر متصاعد، وبسقف 24 ساعة. الحظر الدائم مش جزء من السلم.
    public async Task<DateTime?> ApplyBanAsync(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)) return null;

        if (IsPermanentlyBanned(identifier))
        {
            _bannedUntil[identifier] = PermanentBanEndUtc;
            return PermanentBanEndUtc;
        }

        int violations = _violationCounts.AddOrUpdate(identifier, 1, (_, count) => count + 1);
        violations = Math.Clamp(violations, 1, _banDurations.Length);
        _violationCounts[identifier] = violations;

        DateTime banEnd = DateTime.UtcNow.AddMinutes(_banDurations[violations - 1]);

        _bannedUntil[identifier] = banEnd;

        // التحديث في الداتابيز
        await UpdateBanInDbAsync(identifier, violations, banEnd);

        return banEnd;
    }

    // الحظر الدائم: بيتنادى من مسار الأدمن الموثّق بس
    public async Task<DateTime?> ApplyPermanentBanAsync(string identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)) return null;

        _permanentBans[identifier] = 1;
        _violationCounts[identifier] = _banDurations.Length;
        _bannedUntil[identifier] = PermanentBanEndUtc;

        await UpdateBanInDbAsync(identifier, _banDurations.Length, PermanentBanEndUtc, permanent: true);

        return PermanentBanEndUtc;
    }

    public async Task RemoveBanAsync(string identifier)
    {
        _bannedUntil.TryRemove(identifier, out _);
        _violationCounts.TryRemove(identifier, out _);
        _permanentBans.TryRemove(identifier, out _);

        await DeleteBanFromDbAsync(identifier);
    }

    // تخفيف مستوى واحد: الحظر الجديد بيبدأ من دلوقتي بمدّة المستوى الأقل، وعمره ما بيطوّل الحظر الحالي.
    public async Task ReduceBanLevelAsync(string identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)) return;

        // الحظر الدائم ما بيتخفّضش، بيترفع بـ unban بس
        if (IsPermanentlyBanned(identifier)) return;

        if (!_violationCounts.TryGetValue(identifier, out int currentCount) || currentCount <= 0) return;

        int newCount = Math.Clamp(currentCount - 1, 0, _banDurations.Length);

        if (newCount == 0)
        {
            await RemoveBanAsync(identifier);
            return;
        }

        _violationCounts[identifier] = newCount;

        DateTime lowerEnd = DateTime.UtcNow.AddMinutes(_banDurations[newCount - 1]);
        DateTime newBanEnd = _bannedUntil.TryGetValue(identifier, out var currentEnd) && currentEnd < lowerEnd
            ? currentEnd
            : lowerEnd;

        _bannedUntil[identifier] = newBanEnd;

        // التحديث في الداتابيز
        await UpdateBanInDbAsync(identifier, newCount, newBanEnd);
    }


    // إضافة أو تحديث (Upsert)
    private async Task UpdateBanInDbAsync(string identifier, int count, DateTime until, bool permanent = false)
    {
        var docRef = _db.Collection(CollectionName).Document(identifier);
        var data = new Dictionary<string, object>
        {
            { "violationCount", count },
            { "bannedUntil", until.ToUniversalTime() },
            { "permanent", permanent }
        };
        await docRef.SetAsync(data);
    }

    private async Task DeleteBanFromDbAsync(string identifier)
    {
        await _db.Collection(CollectionName).Document(identifier).DeleteAsync();
    }
}
