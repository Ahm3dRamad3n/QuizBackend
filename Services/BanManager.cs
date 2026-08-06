using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Mvc;
using QuizBackend.DTOs;
using System.Collections.Concurrent;

namespace QuizBackend.Services;

public class BanManager
{
    private readonly FirestoreDb _db;
    private const string CollectionName = "BannedUsers"; // اسم الكوليكشن في فايربيز
    private readonly int[] _banDurations = { 10, 30, 60, 120, 300, 600, 1440, 1440 * 365 * 99 };

    public List<string> FullyBanned = new();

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

                int count = Convert.ToInt32(data["violationCount"]);
                DateTime until = ((Timestamp)data["bannedUntil"]).ToDateTime().ToUniversalTime();

                _violationCounts[id] = count;
                _bannedUntil[id] = until;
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

    public async Task<DateTime?> ApplyBanAsync(string? identifier)
    {
        if (identifier is null) return null;


        bool isFullyBanned = FullyBanned.Contains(identifier);
        int violations = isFullyBanned ? _banDurations.Length : _violationCounts.AddOrUpdate(identifier, 1, (_, count) => count + 1);
        FullyBanned.Remove(identifier);

        _violationCounts[identifier] = violations;

        DateTime banEnd = DateTime.UtcNow.AddMinutes(_banDurations[violations - 1]);

        _bannedUntil[identifier] = banEnd;

        // التحديث في الداتابيز
        await UpdateBanInDbAsync(identifier, violations, banEnd);

        return banEnd;
    }

    public async Task RemoveBanAsync(string identifier)
    {

        _bannedUntil.TryRemove(identifier, out _);
        _violationCounts.TryRemove(identifier, out _);

        await DeleteBanFromDbAsync(identifier);
    }

    public async Task ReduceBanLevelAsync(string identifier)
    {
        if (_violationCounts.TryGetValue(identifier, out int currentCount) && currentCount > 0)
        {
            int newCount = currentCount - 1;

            if (newCount == 0)
            {
                await RemoveBanAsync(identifier);
            }
            else
            {
                _violationCounts[identifier] = newCount;

                DateTime newBanEnd = _bannedUntil[identifier].AddMinutes(-_banDurations[currentCount - 1]);

                _bannedUntil[identifier] = newBanEnd;

                // التحديث في الداتابيز
                await UpdateBanInDbAsync(identifier, newCount, newBanEnd);
            }
        }
    }


    // إضافة أو تحديث (Upsert)
    private async Task UpdateBanInDbAsync(string identifier, int count, DateTime until)
    {
        var docRef = _db.Collection(CollectionName).Document(identifier);
        var data = new Dictionary<string, object>
        {
            { "violationCount", count },
            { "bannedUntil", until.ToUniversalTime() }
        };
        await docRef.SetAsync(data);
    }

    // حذف (Delete)
    private async Task DeleteBanFromDbAsync(string identifier)
    {
        await _db.Collection(CollectionName).Document(identifier).DeleteAsync();
    }
}