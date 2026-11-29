using System.Security.Claims;
using Kaon.Data;
using Kaon.Helpers;
using Kaon.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Kaon.Controllers;

// Module 11: Kaon admin back-office. Only the Kaon team can open these pages.
//
// Privacy rules built into this controller:
//  - The admin NEVER sees or sets anyone's password. They send a one-time link and the
//    person chooses their own password.
//  - The admin cannot see customers' personal details, orders or payment proofs.
[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private const int LinkHours = 48;
    private readonly KaonDbContext _db;
    private readonly IEmailSender _email;

    public AdminController(KaonDbContext db, IEmailSender email)
    {
        _db = db;
        _email = email;
    }

    private int MyId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public async Task<IActionResult> Index()
    {
        var now = DateTime.UtcNow;

        var pending = await _db.PasswordTokens.AsNoTracking()
            .Where(t => t.UsedAt == null && t.ExpiresAt > now)
            .GroupBy(t => t.UserId)
            .Select(g => new { UserId = g.Key, Expires = g.Max(x => x.ExpiresAt) })
            .ToListAsync();

        var stores = await _db.StoreSettings.AsNoTracking().OrderBy(s => s.Name).ToListAsync();
        var stats = await StatsAsync(stores);
        return View(new AdminDashVm
        {
            Growth = await Visits.StatsAsync(_db),
            Owners = await _db.Users.AsNoTracking().Where(u => u.Role == "Owner").OrderBy(u => u.FullName).ToListAsync(),
            EndedCount = stats.Values.Count(x => x.Plan == "Ended"),
            Stores = stores,
            Stats = stats,
            PayingCount = stats.Values.Count(x => x.Plan == "Paying"),
            TrialCount = stats.Values.Count(x => x.Plan == "Free trial"),
            PendingLinks = pending.ToDictionary(p => p.UserId, p => p.Expires)
        });
    }

    // Owners and admins only. Customers' details are private and are not listed here.
    public async Task<IActionResult> Users(string? role)
    {
        var query = _db.Users.AsNoTracking().Where(u => u.Role == "Owner" || u.Role == "Admin");
        if (role is "Owner" or "Admin") query = query.Where(u => u.Role == role);
        ViewBag.Role = role ?? "";
        ViewBag.MyId = MyId;
        ViewBag.StoreNames = await _db.StoreSettings.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name);
        return View(await query.OrderBy(u => u.Role).ThenBy(u => u.FullName).ToListAsync());
    }

    private async Task FillStores() =>
        ViewBag.Stores = await _db.StoreSettings.AsNoTracking().OrderBy(s => s.Name).ToListAsync();

    [HttpGet]
    public async Task<IActionResult> CreateOwner(int? storeId)
    {
        await FillStores();
        var form = new CreateOwnerForm { StoreId = storeId };
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateOwner(CreateOwnerForm form)
    {
        var email = form.Email.Trim().ToLower();
        if (await StaffEmailTaken(email))
            ModelState.AddModelError(nameof(form.Email), "That email already has an owner or Kaon team account.");

        StoreSettings? store = null;
        if (form.StoreId is int existingId and > 0)
        {
            store = await _db.StoreSettings.FirstOrDefaultAsync(s => s.Id == existingId);
            if (store == null) ModelState.AddModelError(nameof(form.StoreId), "Choose a carinderia from the list.");
            // One email can be used only once per carinderia (the database refuses a second one)
            else if (await _db.Users.AnyAsync(u => u.Email == email && u.StoreId == store.Id))
                ModelState.AddModelError(nameof(form.Email), "A customer of this carinderia already uses that email. Please use a different email for the owner.");
        }
        else if (string.IsNullOrWhiteSpace(form.CarinderiaName))
        {
            ModelState.AddModelError(nameof(form.CarinderiaName), "Enter the carinderia's name.");
        }
        if (!ModelState.IsValid)
        {
            await FillStores();
            return View(form);
        }

        var owner = await CreateOwnerAccount(form.FullName, email, form.Phone, store, form.CarinderiaName);
        await InviteAndShow(owner, "Invitation ready");
        return BackHere(nameof(Index));
    }

    private Task<bool> StaffEmailTaken(string email)
    {
        email = email.Trim().ToLower();
        return _db.Users.AnyAsync(u => u.Email == email && u.Role != "Customer");
    }

    // A carinderia owner account with no password yet (and a new carinderia unless one is given)
    private async Task<AppUser> CreateOwnerAccount(string fullName, string email, string? phone, StoreSettings? store, string? newStoreName)
    {
        // A new carinderia is its own place: its own link, menu, orders and payment details. It starts empty.
        if (store == null)
        {
            var name = newStoreName!.Trim();
            store = new StoreSettings
            {
                Name = name,
                Slug = await StoreContext.UniqueSlugAsync(_db, name),
                Hours = null,
                GCashName = null,
                GCashNumber = null,
                DeliveryFee = 30,
                StarterPackagesAdded = true,   // no sample dishes: the owner adds their own
                DailyMenuSeeded = true
            };
            _db.StoreSettings.Add(store);
            await _db.SaveChangesAsync();
        }

        // The account starts with NO password. It cannot be used until the owner sets one.
        var owner = new AppUser
        {
            FullName = fullName.Trim(),
            Email = email.Trim().ToLower(),
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
            Role = "Owner",
            StoreId = store.Id,
            PasswordHash = ""
        };
        _db.Users.Add(owner);
        AdminLog.Add(_db, User, "Created the owner account for " + owner.FullName + " (" + owner.Email + ")", store);
        await _db.SaveChangesAsync();

        // Module 9: every new carinderia starts with the free trial month
        _db.Subscriptions.Add(await SubscriptionStart.ForOwnerAsync(_db, owner.Id, owner.StoreId, DateTime.UtcNow));
        await _db.SaveChangesAsync();
        return owner;
    }

    // Make the one-time link, email it (when email is set up), and show it once to the admin
    private async Task InviteAndShow(AppUser owner, string heading)
    {
        var link = await IssueLink(owner, "Invite");
        TempData["InvMail"] = await _email.SendAsync(owner.Email, "Your Kaon account is ready",
            EmailTemplates.Invite(owner.FullName, link, LinkHours));
        ShowOnce(heading, owner.FullName, owner.Email, link, "Invite");
    }

    // A new one-time link so the person can choose a new password themselves.
    // Their current password keeps working until they use the link.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendLink(int id)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null || user.Id == MyId || user.Role != "Owner") return RedirectToAction(nameof(Index));

        var purpose = user.PasswordHash == "" ? "Invite" : "Reset";
        var link = await IssueLink(user, purpose);
        AdminLog.Add(_db, User, "Made a new " + (purpose == "Invite" ? "invitation" : "password reset") + " link for " + user.FullName, user.StoreId is int sid0 ? await _db.StoreSettings.FindAsync(sid0) : null);
        await _db.SaveChangesAsync();
        TempData["InvMail"] = await _email.SendAsync(user.Email,
            purpose == "Invite" ? "Your Kaon account is ready" : "Reset your Kaon password",
            purpose == "Invite" ? EmailTemplates.Invite(user.FullName, link, LinkHours) : EmailTemplates.Reset(user.FullName, link, LinkHours * 60));
        ShowOnce(purpose == "Invite" ? "New invitation link" : "Password reset link", user.FullName, user.Email, link, purpose);
        return BackHere(nameof(Index));
    }

    // Turn an account off or back on. It is signed out on its next request.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(int id, string? back)
    {
        var user = await _db.Users.FindAsync(id);
        if (user != null && user.Id != MyId && user.Role == "Owner")
        {
            user.IsActive = !user.IsActive;
            AdminLog.Add(_db, User, (user.IsActive ? "Switched on " : "Switched off ") + user.FullName + "'s account", user.StoreId is int sid1 ? await _db.StoreSettings.FindAsync(sid1) : null);
            await _db.SaveChangesAsync();
            TempData["Saved"] = user.FullName + (user.IsActive ? " is switched on." : " is switched off. They can't log in.");
        }
        return back == "users" ? RedirectToAction(nameof(Users)) : BackHere(nameof(Index));
    }

    // The page the admin came from (so the link pop-up appears right there), or the given page
    private IActionResult BackHere(string fallbackAction)
    {
        var referer = Request.Headers.Referer.ToString();
        if (Uri.TryCreate(referer, UriKind.Absolute, out var u) && u.Host == Request.Host.Host &&
            !u.AbsolutePath.StartsWith("/Admin/CreateOwner", StringComparison.OrdinalIgnoreCase))
            return LocalRedirect(u.PathAndQuery);
        return RedirectToAction(fallbackAction);
    }



    // ---------- the carinderias: menu size and plan only (never customers or orders) ----------
    private async Task<Dictionary<int, StoreStats>> StatsAsync(List<StoreSettings> stores)
    {
        var ids = stores.Select(x => x.Id).ToList();
        var dishes = await _db.MenuItems.AsNoTracking().Where(m => ids.Contains(m.StoreId))
            .GroupBy(m => m.StoreId).Select(g => new { Id = g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.N);

        var owners = await _db.Users.AsNoTracking().Where(u => u.Role == "Owner" && u.StoreId != null && ids.Contains(u.StoreId.Value)).ToListAsync();
        var subs = await _db.Subscriptions.AsNoTracking().ToListAsync();
        var now = DateTime.UtcNow;

        var result = new Dictionary<int, StoreStats>();
        foreach (var st in stores)
        {
            var stat = new StoreStats
            {
                Dishes = dishes.GetValueOrDefault(st.Id)
            };

            // The plan of the owner with the longest access
            var best = owners.Where(o => o.StoreId == st.Id)
                .Select(o => subs.FirstOrDefault(x => x.OwnerId == o.Id)).Where(x => x != null)
                .OrderByDescending(x => x!.AccessUntil).FirstOrDefault();
            if (best != null)
            {
                var status = best.StatusAt(now);
                stat.Plan = status == SubscriptionStatus.Trial ? "Free trial" : status == SubscriptionStatus.Active ? "Paying" : "Ended";
                stat.PlanClass = status == SubscriptionStatus.Trial ? "chip-pending" : status == SubscriptionStatus.Active ? "chip-ready" : "chip-cancelled";
                stat.AccessUntil = best.AccessUntil;
                stat.DaysLeft = best.DaysLeft(now);
            }
            if (st.SuspendedByAdmin) { stat.Plan = "Paused by Kaon"; stat.PlanClass = "chip-cancelled"; }
            result[st.Id] = stat;
        }
        return result;
    }

    // ---------- one carinderia: the support view ----------
    [HttpGet("admin/carinderia/{id:int}")]
    public async Task<IActionResult> Store(int id)
    {
        var store = await _db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (store == null) return NotFound();

        // Opening a carinderia's support view is written in the activity log (not more than once in 10 minutes)
        var tenMin = DateTime.UtcNow.AddMinutes(-10);
        if (!await _db.ActivityLogs.AnyAsync(a => a.AdminId == MyId && a.StoreId == id && a.At > tenMin && a.Action.StartsWith("Opened")))
        {
            AdminLog.Add(_db, User, "Opened the support view", store);
            await _db.SaveChangesAsync();
        }

        var now = DateTime.UtcNow;
        var pending = await _db.PasswordTokens.AsNoTracking()
            .Where(t => t.UsedAt == null && t.ExpiresAt > now)
            .GroupBy(t => t.UserId).Select(g => new { UserId = g.Key, Expires = g.Max(x => x.ExpiresAt) }).ToListAsync();

        var vm = new StoreDetailVm
        {
            Store = store,
            Link = Url.Action("Landing", "Store", new { slug = store.Slug }, Request.Scheme)!,
            Owners = await _db.Users.AsNoTracking().Where(u => u.Role == "Owner" && u.StoreId == id).OrderBy(u => u.FullName).ToListAsync(),
            PendingLinks = pending.ToDictionary(x => x.UserId, x => x.Expires),
            Stats = (await StatsAsync(new List<StoreSettings> { store }))[id],
            Activity = await _db.ActivityLogs.AsNoTracking().Where(a => a.StoreId == id).OrderByDescending(a => a.At).Take(10).ToListAsync(),
            Qr = await QrCodes.StatsAsync(_db, id),
            Feedback = await FeedbackNumbers.ForStoreAsync(_db, id),
            ReferredBy = store.ReferredByStoreId == null ? null
                : await _db.StoreSettings.AsNoTracking().Where(s => s.Id == store.ReferredByStoreId).Select(s => s.Name).FirstOrDefaultAsync(),
            Referred = await _db.StoreSettings.AsNoTracking().Where(s => s.ReferredByStoreId == id).OrderBy(s => s.Name).Select(s => s.Name).ToListAsync()
        };
        ViewBag.Series = MenuSeries.All;
        return View(vm);
    }

    // ---------- Module 15: questions sent from the landing page ----------
    [HttpGet("admin/inquiries")]
    public async Task<IActionResult> Inquiries(bool all = false)
    {
        ViewBag.All = all;
        var q = _db.Inquiries.AsNoTracking().AsQueryable();
        if (!all) q = q.Where(i => i.DoneAt == null);
        return View(await q.OrderByDescending(i => i.CreatedAt).Take(200).ToListAsync());
    }

    [HttpPost("admin/inquiries/{id:int}/done"), ValidateAntiForgeryToken]
    public async Task<IActionResult> InquiryDone(int id)
    {
        var i = await _db.Inquiries.FirstOrDefaultAsync(x => x.Id == id);
        if (i != null)
        {
            i.DoneAt = i.DoneAt == null ? DateTime.Now : null;
            await _db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Inquiries));
    }

    // The person asked us to delete their message (Data Privacy Act), or it is spam
    [HttpPost("admin/inquiries/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> InquiryDelete(int id)
    {
        var i = await _db.Inquiries.FirstOrDefaultAsync(x => x.Id == id);
        if (i != null)
        {
            _db.Inquiries.Remove(i);
            AdminLog.Add(_db, User, "Deleted a question from the landing page");
            await _db.SaveChangesAsync();
            TempData["Saved"] = "Deleted.";
        }
        return RedirectToAction(nameof(Inquiries));
    }

    // ---------- Module 13: pilot numbers for the validation report (counts only) ----------
    [HttpGet("admin/carinderia/{id:int}/pilot")]
    public async Task<IActionResult> Pilot(int id, DateTime? from, DateTime? to, bool csv = false)
    {
        var store = await _db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (store == null) return NotFound();

        // The pilot runs 2 weeks; by default, the last 14 days up to today
        var end = (to ?? DateTime.Today).Date;
        var start = (from ?? end.AddDays(-13)).Date;
        if (start > end) (start, end) = (end, start);
        if ((end - start).Days > 365) start = end.AddDays(-365);

        var vm = await PilotNumbers.ForStoreAsync(_db, store, start, end);
        if (!csv) return View(vm);

        // The daily order log (Form B2) as a spreadsheet, to attach as evidence
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Day,Date,Total orders,Pickup,Delivery,Completed,New customer sign-ups,Mixed-up or wrong (O1),Missed or late (O2),Pickup/delivery mix-ups (O3)");
        var n = 1;
        foreach (var d in vm.Daily)
            sb.AppendLine($"{n++},{d.Date:yyyy-MM-dd},{d.Total},{d.Pickup},{d.Delivery},{d.Completed},{d.SignUps},{d.MixedUp},{d.MissedOrLate},{d.WrongType}");
        sb.AppendLine($"Total,,{vm.Orders},{vm.Pickup},{vm.Delivery},{vm.Completed},{vm.SignUps},{vm.MixedUp},{vm.MissedOrLate},{vm.WrongType}");
        var name = $"{store.Slug}-pilot-{start:yyyyMMdd}-{end:yyyyMMdd}.csv";
        return File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", name);
    }

    // ---------- Module 12: the Kaon team prints a carinderia's QR materials during onboarding ----------
    [HttpGet("admin/carinderia/{id:int}/qr")]
    public async Task<IActionResult> StoreQr(int id, string? s, bool download = false)
    {
        var store = await _db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (store == null) return NotFound();

        var png = QrCodes.Png(Url.Action("Scan", "Store", new { slug = store.Slug, s = QrSources.Clean(s) }, Request.Scheme)!);
        if (download) Response.Headers.ContentDisposition = "attachment; filename=\"" + store.Slug + "-qr.png\"";
        Response.Headers["Cache-Control"] = "private, no-store";
        return File(png, "image/png");
    }

    [HttpGet("admin/carinderia/{id:int}/print")]
    public async Task<IActionResult> StorePrint(int id, string kind = "poster")
    {
        var store = await _db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (store == null) return NotFound();

        kind = QrSources.Printables.Any(p => p.Key == kind) ? kind : "poster";
        return View("~/Views/Shared/Printable.cshtml", new PrintableVm
        {
            Store = store,
            Kind = kind,
            QrUrl = Url.Action(nameof(StoreQr), new { id, s = kind })!,
            Link = Url.Action("Landing", "Store", new { slug = store.Slug }, Request.Scheme)!,
            ScanUrl = Url.Action("Scan", "Store", new { slug = store.Slug, s = kind }, Request.Scheme)!,
            BackUrl = Url.Action(nameof(Store), new { id })!,
            BackText = "Back to " + store.Name
        });
    }

    [HttpPost("admin/carinderia/{id:int}/rename"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RenameStore(int id, RenameStoreForm form)
    {
        var store = await _db.StoreSettings.FirstOrDefaultAsync(s => s.Id == id);
        if (store == null) return NotFound();
        if (!ModelState.IsValid)
        {
            TempData["Warn"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Store), new { id });
        }

        var oldName = store.Name; var oldSlug = store.Slug;
        store.Name = form.Name.Trim();
        store.Slug = await StoreContext.UniqueSlugAsync(_db, form.Slug, id);
        if (oldName != store.Name || oldSlug != store.Slug)
            AdminLog.Add(_db, User, "Changed the name or web address (" + oldName + " /c/" + oldSlug + " to " + store.Name + " /c/" + store.Slug + ")", store);
        await _db.SaveChangesAsync();
        TempData["Saved"] = oldSlug != store.Slug ? "Saved. The web address changed, so any printed QR code must be printed again." : "Saved.";
        return RedirectToAction(nameof(Store), new { id });
    }

    [HttpPost("admin/carinderia/{id:int}/suspend"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleSuspend(int id)
    {
        var store = await _db.StoreSettings.FirstOrDefaultAsync(s => s.Id == id);
        if (store == null) return NotFound();
        store.SuspendedByAdmin = !store.SuspendedByAdmin;
        AdminLog.Add(_db, User, store.SuspendedByAdmin ? "Paused the carinderia (customers cannot order)" : "Resumed the carinderia", store);
        await _db.SaveChangesAsync();
        TempData["Saved"] = store.SuspendedByAdmin ? store.Name + " is paused. Customers see it as not taking orders." : store.Name + " is back.";
        return RedirectToAction(nameof(Store), new { id });
    }

    // Day-one menu for an owner who has no dishes yet
    [HttpPost("admin/carinderia/{id:int}/starter-menu"), ValidateAntiForgeryToken]
    public async Task<IActionResult> AddStarterMenu(int id)
    {
        var store = await _db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (store == null) return NotFound();
        var added = DemoData.AddStarterMenu(_db, id);
        if (added == 0) { TempData["Warn"] = "This carinderia already has dishes, so nothing was added."; return RedirectToAction(nameof(Store), new { id }); }
        AdminLog.Add(_db, User, "Added the starter menu (" + added + " dishes)", store);
        await _db.SaveChangesAsync();
        TempData["Saved"] = added + " sample dishes were added and today's menu is ready. The owner can change the names, prices and photos.";
        return RedirectToAction(nameof(Store), new { id });
    }

    // Add one dish for an owner and put it on today's menu
    [HttpPost("admin/carinderia/{id:int}/dish"), ValidateAntiForgeryToken]
    public async Task<IActionResult> AddDish(int id, AddDishForm form)
    {
        var store = await _db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (store == null) return NotFound();
        if (!ModelState.IsValid)
        {
            TempData["Warn"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Store), new { id });
        }

        var dish = new MenuItem
        {
            StoreId = id,
            Name = form.Name.Trim(),
            Price = form.Price,
            Category = "Meal",
            Series = !string.IsNullOrEmpty(form.Series) && MenuSeries.All.Contains(form.Series) ? form.Series : MenuSeries.Other,
            IsAvailable = true
        };
        _db.MenuItems.Add(dish);
        await _db.SaveChangesAsync();
        _db.DailyMenuEntries.Add(new DailyMenuEntry { MenuItemId = dish.Id, Date = DateTime.Today });
        AdminLog.Add(_db, User, "Added the dish " + dish.Name + " (₱" + dish.Price.ToString("N0") + ")", store);
        await _db.SaveChangesAsync();
        TempData["Saved"] = dish.Name + " was added to " + store.Name + " and to today's menu.";
        return RedirectToAction(nameof(Store), new { id });
    }

    // ---------- what the Kaon team did ----------
    [HttpGet("admin/activity")]
    public async Task<IActionResult> Activity(int? storeId)
    {
        var q = _db.ActivityLogs.AsNoTracking().AsQueryable();
        if (storeId != null) q = q.Where(a => a.StoreId == storeId);
        ViewBag.StoreId = storeId;
        ViewBag.Stores = await _db.StoreSettings.AsNoTracking().OrderBy(s => s.Name).ToListAsync();
        return View(await q.OrderByDescending(a => a.At).Take(200).ToListAsync());
    }

    // A fresh link replaces any older one for that person
    private async Task<string> IssueLink(AppUser user, string purpose)
    {
        var old = await _db.PasswordTokens.Where(t => t.UserId == user.Id && t.UsedAt == null).ToListAsync();
        foreach (var o in old) o.UsedAt = DateTime.UtcNow;

        var (token, hash) = InviteTokens.New();
        _db.PasswordTokens.Add(new PasswordToken
        {
            UserId = user.Id,
            TokenHash = hash,
            Purpose = purpose,
            ExpiresAt = DateTime.UtcNow.AddHours(LinkHours)
        });
        await _db.SaveChangesAsync();

        return Url.Action("SetPassword", "Account", new { token }, Request.Scheme)!;
    }

    private void ShowOnce(string title, string name, string email, string link, string purpose)
    {
        TempData["InvTitle"] = title;
        TempData["InvName"] = name;
        TempData["InvEmail"] = email;
        TempData["InvLink"] = link;
        TempData["InvPurpose"] = purpose;
    }
}
