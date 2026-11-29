using Kaon.Data;
using Kaon.Models;
using Microsoft.EntityFrameworkCore;

namespace Kaon.Helpers;

// Module 14: the feedback numbers for one carinderia (owner's Feedback page and the Kaon admin's support view)
public static class FeedbackNumbers
{
    // from/until (until not included) limit the customer answers to a period, such as the pilot
    public static async Task<FeedbackStats> ForStoreAsync(KaonDbContext db, int storeId, DateTime? from = null, DateTime? until = null)
    {
        var fb = await db.OrderFeedbacks.AsNoTracking()
            .Where(f => f.StoreId == storeId && (from == null || f.CreatedAt >= from) && (until == null || f.CreatedAt < until))
            .Select(f => new { f.Rating, f.FeeRating, f.TimeSaved }).ToListAsync();

        var now = DateTime.Now;
        var problems = await db.OrderProblems.AsNoTracking()
            .Where(p => p.StoreId == storeId && p.At >= now.AddDays(-30))
            .Select(p => new { p.Kind, p.At }).ToListAsync();

        var survey = await db.OwnerSurveys.AsNoTracking().Where(s => s.StoreId == storeId)
            .OrderByDescending(s => s.CreatedAt).FirstOrDefaultAsync();
        // The "before Kaon" number is the most recent answer that gave one
        var before = await db.OwnerSurveys.AsNoTracking()
            .Where(s => s.StoreId == storeId && s.ProblemsPerWeekBefore != null)
            .OrderByDescending(s => s.CreatedAt).Select(s => s.ProblemsPerWeekBefore).FirstOrDefaultAsync();

        var fee = fb.Where(f => f.FeeRating != null).ToList();
        var time = fb.Where(f => f.TimeSaved != null).ToList();
        var stars = new int[5];
        foreach (var f in fb) if (f.Rating is >= 1 and <= 5) stars[f.Rating - 1]++;

        return new FeedbackStats
        {
            Responses = fb.Count,
            AverageRating = fb.Count == 0 ? null : fb.Average(f => f.Rating),
            FeeAnswers = fee.Count,
            FeeGood = fee.Count(f => f.FeeRating >= 4),
            AverageFeeRating = fee.Count == 0 ? null : fee.Average(f => f.FeeRating!.Value),
            TimeAnswers = time.Count,
            AverageMinutesSaved = time.Count == 0 ? null
                : time.Average(f => TimeSaved.Options.First(o => o.Code == f.TimeSaved).Minutes),
            TimeSavedCounts = TimeSaved.Options.Select(o => (o.Text, time.Count(f => f.TimeSaved == o.Code))).ToList(),
            Stars = stars,

            ProblemsLast7Days = problems.Count(p => p.At >= now.AddDays(-7)),
            ProblemsPerWeekLast4Weeks = problems.Count(p => p.At >= now.AddDays(-28)) / 4.0,
            ProblemsPerWeekBefore = before,
            ProblemKindsLast30Days = ProblemText.Shown
                .Select(k => (ProblemText.Label(k), problems.Count(p => p.Kind == k)))
                .Where(x => x.Item2 > 0).ToList(),

            SeparationRating = survey?.SeparationRating,
            OwnerSurveyAt = survey?.CreatedAt
        };
    }
}
