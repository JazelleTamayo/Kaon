using System.Security.Cryptography;
using Kaon.Data;
using Kaon.Models;
using Microsoft.EntityFrameworkCore;

namespace Kaon.Helpers;

// Module 15: referral codes. Each carinderia has a short code; a new carinderia that signs up with it
// is remembered as "referred by" that carinderia. The reward is given once, when the new carinderia's
// first payment is confirmed.
public static class Referrals
{
    // No 0/O, 1/I/L, so the code is easy to read out loud or type from a flyer
    private const string Letters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string Clean(string? code) =>
        new string((code ?? "").Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static async Task<string> EnsureCodeAsync(KaonDbContext db, StoreSettings store)
    {
        if (!string.IsNullOrEmpty(store.ReferralCode)) return store.ReferralCode;

        string code;
        do code = RandomNumberGenerator.GetString(Letters, 6);
        while (await db.StoreSettings.AnyAsync(s => s.ReferralCode == code));

        var tracked = await db.StoreSettings.FirstAsync(s => s.Id == store.Id);
        tracked.ReferralCode = code;
        await db.SaveChangesAsync();
        store.ReferralCode = code;
        return code;
    }

    public static async Task<StoreSettings?> FindAsync(KaonDbContext db, string? code)
    {
        var c = Clean(code);
        return c.Length == 0 ? null : await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(s => s.ReferralCode == c);
    }

    // Call after a payment of this subscription is confirmed, before SaveChanges.
    // Returns the name of the carinderia that got the free days, or null.
    public static async Task<string?> RewardAsync(KaonDbContext db, Subscription paid, DateTime nowUtc)
    {
        var storeId = await db.Users.AsNoTracking().Where(u => u.Id == paid.OwnerId).Select(u => u.StoreId).FirstOrDefaultAsync();
        if (storeId == null) return null;

        var store = await db.StoreSettings.FirstOrDefaultAsync(s => s.Id == storeId);
        if (store?.ReferredByStoreId == null || store.ReferralRewardedAt != null) return null;

        var referrer = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == store.ReferredByStoreId);
        if (referrer == null) return null;

        var ownerIds = await db.Users.AsNoTracking()
            .Where(u => u.Role == "Owner" && u.StoreId == referrer.Id).Select(u => u.Id).ToListAsync();
        var subs = await db.Subscriptions.Where(s => ownerIds.Contains(s.OwnerId)).ToListAsync();
        var best = subs.OrderByDescending(s => s.AccessUntil).FirstOrDefault();
        if (best == null) return null;

        var days = (await db.PlatformSettings.AsNoTracking().FirstAsync()).ReferralRewardDays;
        if (days > 0)
        {
            Billing.AddFreeDays(best, days, nowUtc);
            await SubscriptionStart.SyncCoOwnersAsync(db, best);
        }
        store.ReferralRewardedAt = nowUtc;
        return referrer.Name;
    }

    public static async Task<ReferralPanel> PanelAsync(KaonDbContext db, StoreSettings store, string signUpUrl)
    {
        var code = await EnsureCodeAsync(db, store);
        var referred = await db.StoreSettings.AsNoTracking()
            .Where(s => s.ReferredByStoreId == store.Id)
            .OrderByDescending(s => s.ReferredAt)
            .Select(s => new { s.Name, s.ReferredAt, s.ReferralRewardedAt })
            .ToListAsync();
        return new ReferralPanel
        {
            Code = code,
            Link = signUpUrl + "?ref=" + code,
            RewardDays = (await db.PlatformSettings.AsNoTracking().FirstAsync()).ReferralRewardDays,
            Referred = referred.Select(r => (r.Name, r.ReferredAt ?? DateTime.MinValue, r.ReferralRewardedAt != null)).ToList()
        };
    }
}

// Module 15: counts visits to the public pages. Owners, the Kaon admin and search bots are not counted,
// and one browser counts once per page per day.
public static class Visits
{
    private static readonly string[] NotPeople = { "bot", "spider", "crawl", "preview", "headless", "alwayson", "monitor", "facebookexternalhit" };

    public static async Task CountAsync(HttpContext http, KaonDbContext db, string page)
    {
        var user = http.User;
        if (user.IsInRole("Admin") || user.IsInRole("Owner")) return;

        // Not people: search engines, link previews, command-line tools and uptime checks (Azure "Always On")
        var agent = http.Request.Headers.UserAgent.ToString().ToLowerInvariant();
        if (agent.Length == 0 || !agent.StartsWith("mozilla/") || NotPeople.Any(agent.Contains)) return;

        var key = "visit:" + page + ":" + DateTime.Today.ToString("yyyyMMdd");
        if (http.Session.GetString(key) != null) return;
        http.Session.SetString(key, "1");

        db.PageVisits.Add(new PageVisit { Page = page });
        await db.SaveChangesAsync();
    }

    public static async Task<GrowthStats> StatsAsync(KaonDbContext db)
    {
        var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var visits = await db.PageVisits.AsNoTracking().Where(v => v.At >= monthStart)
            .GroupBy(v => v.Page).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        return new GrowthStats
        {
            VisitsThisMonth = visits.FirstOrDefault(v => v.Key == "home")?.Count ?? 0,
            SignUpPageVisitsThisMonth = visits.FirstOrDefault(v => v.Key == "for-carinderias")?.Count ?? 0,
            Referrals = await db.StoreSettings.CountAsync(s => s.ReferredByStoreId != null),
            OpenInquiries = await db.Inquiries.CountAsync(i => i.DoneAt == null)
        };
    }
}
