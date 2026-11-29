using Kaon.Data;
using Kaon.Models;
using Microsoft.EntityFrameworkCore;

namespace Kaon.Helpers;

// Module 13: the pilot numbers for one carinderia between two dates (both days included)
public static class PilotNumbers
{
    public static async Task<PilotVm> ForStoreAsync(KaonDbContext db, StoreSettings store, DateTime from, DateTime to)
    {
        var sid = store.Id;
        var start = from.Date;
        var until = to.Date.AddDays(1);

        var signUps = await db.Users.AsNoTracking()
            .Where(u => u.Role == "Customer" && u.StoreId == sid && u.CreatedAt >= start && u.CreatedAt < until)
            .Select(u => new { u.Id, u.CreatedAt }).ToListAsync();
        var signUpIds = signUps.Select(u => u.Id).ToList();

        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.StoreId == sid && o.CreatedAt >= start && o.CreatedAt < until)
            .Select(o => new { o.UserId, o.OrderType, o.Status, o.CreatedAt }).ToListAsync();
        var kept = orders.Where(o => o.Status != OrderStatus.Cancelled).ToList();
        var perCustomer = kept.Where(o => o.UserId != null).GroupBy(o => o.UserId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var problems = await db.OrderProblems.AsNoTracking()
            .Where(p => p.StoreId == sid && p.At >= start && p.At < until)
            .Select(p => new { p.Kind, p.At }).ToListAsync();
        static bool Missed(ProblemKind k) => k is ProblemKind.Forgotten or ProblemKind.Delayed;

        var vm = new PilotVm
        {
            Store = store,
            From = start,
            To = to.Date,

            SignUps = signUps.Count,
            SignUpsAfterQr = signUpIds.Count == 0 ? 0 : await db.QrScans.AsNoTracking()
                .Where(q => q.StoreId == sid && q.SignedUpUserId != null && signUpIds.Contains(q.SignedUpUserId.Value))
                .Select(q => q.SignedUpUserId).Distinct().CountAsync(),
            SignUpsWhoOrdered = signUpIds.Count(perCustomer.ContainsKey),

            Orders = kept.Count,
            Pickup = kept.Count(o => o.OrderType == OrderType.Pickup),
            Delivery = kept.Count(o => o.OrderType == OrderType.Delivery),
            Completed = kept.Count(o => o.Status == OrderStatus.Completed),
            Cancelled = orders.Count - kept.Count,

            Customers = perCustomer.Count,
            RepeatCustomers = perCustomer.Count(c => c.Value >= 2),

            Feedback = await FeedbackNumbers.ForStoreAsync(db, sid, start, until),

            MixedUp = problems.Count(p => p.Kind == ProblemKind.MixedUp),
            MissedOrLate = problems.Count(p => Missed(p.Kind)),
            WrongType = problems.Count(p => p.Kind == ProblemKind.WrongType),
            OtherProblems = problems.Count(p => p.Kind == ProblemKind.Other),
            ProblemsPerWeekBefore = await db.OwnerSurveys.AsNoTracking()
                .Where(s => s.StoreId == sid && s.ProblemsPerWeekBefore != null)
                .OrderByDescending(s => s.CreatedAt).Select(s => s.ProblemsPerWeekBefore).FirstOrDefaultAsync()
        };

        for (var d = start; d < until; d = d.AddDays(1))
        {
            var next = d.AddDays(1);
            var day = kept.Where(o => o.CreatedAt >= d && o.CreatedAt < next).ToList();
            var dayProblems = problems.Where(p => p.At >= d && p.At < next).ToList();
            vm.Daily.Add(new PilotDay
            {
                Date = d,
                Total = day.Count,
                Pickup = day.Count(o => o.OrderType == OrderType.Pickup),
                Delivery = day.Count(o => o.OrderType == OrderType.Delivery),
                Completed = day.Count(o => o.Status == OrderStatus.Completed),
                SignUps = signUps.Count(u => u.CreatedAt >= d && u.CreatedAt < next),
                MixedUp = dayProblems.Count(p => p.Kind == ProblemKind.MixedUp),
                MissedOrLate = dayProblems.Count(p => Missed(p.Kind)),
                WrongType = dayProblems.Count(p => p.Kind == ProblemKind.WrongType)
            });
        }
        return vm;
    }
}
