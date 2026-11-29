using System.Collections.Concurrent;
using Kaon.Data;
using Kaon.Helpers;
using Kaon.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace Kaon.Controllers
{
    public class HomeController : Controller
    {
        private readonly KaonDbContext _db;
        private readonly IEmailSender _email;
        private readonly ILogger<HomeController> _log;

        // Module 15: at most a few inquiries per hour from one address
        private const int InquiriesPerIpPerHour = 3;
        private static readonly ConcurrentDictionary<string, List<DateTime>> RecentInquiries = new();

        public HomeController(KaonDbContext db, IEmailSender email, ILogger<HomeController> log)
        {
            _db = db;
            _email = email;
            _log = log;
        }

        public async Task<IActionResult> Index()
        {
            // The landing page is for visitors who are logged out. Everyone else goes to their own area.
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Admin")) return RedirectToAction("Index", "Admin");
                if (User.IsInRole("Owner")) return RedirectToAction("Index", "Owner");
                if (User.IsInRole("Customer")) return RedirectToAction("Index", "Menu");
            }

            // The price and trial length come from the Kaon admin's billing settings
            ViewBag.Plan = await _db.PlatformSettings.AsNoTracking().FirstOrDefaultAsync() ?? new PlatformSettings();
            await Visits.CountAsync(HttpContext, _db, "home");
            return View(new InquiryForm());
        }

        // Module 15: "Want Kaon at your carinderia?" on the landing page
        [HttpPost("/ask"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Ask(InquiryForm form)
        {
            // A bot filled the hidden field: pretend it worked
            if (!string.IsNullOrEmpty(form.Website)) { TempData["AskSaved"] = true; return Redirect("/#ask"); }

            ViewBag.Plan = await _db.PlatformSettings.AsNoTracking().FirstOrDefaultAsync() ?? new PlatformSettings();
            ViewBag.AskOpen = true;
            if (!ModelState.IsValid) return View(nameof(Index), form);

            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "?";
            var list = RecentInquiries.GetOrAdd(ip, _ => new List<DateTime>());
            lock (list)
            {
                list.RemoveAll(t => t < DateTime.UtcNow.AddHours(-1));
                if (list.Count >= InquiriesPerIpPerHour)
                {
                    ModelState.AddModelError("", "Thanks! We already got your message. Please try again later if you need to send another.");
                    return View(nameof(Index), form);
                }
                list.Add(DateTime.UtcNow);
            }

            var kind = form.Kind == InquiryKinds.Owner ? InquiryKinds.Owner : InquiryKinds.Resident;
            _db.Inquiries.Add(new Inquiry
            {
                Kind = kind,
                Name = form.Name.Trim(),
                Contact = form.Contact.Trim(),
                Carinderia = string.IsNullOrWhiteSpace(form.Carinderia) ? null : form.Carinderia.Trim(),
                Message = string.IsNullOrWhiteSpace(form.Message) ? null : form.Message.Trim()
            });
            await _db.SaveChangesAsync();
            await Notify.AdminsAsync(_db, _email, _log, "New question from the Kaon website", "Someone asked about Kaon",
                InquiryKinds.Text(kind) + " " + form.Name.Trim() + " sent a message from the landing page. Open Inquiries in the Kaon admin to reply.");

            TempData["AskSaved"] = true;
            return Redirect("/#ask");
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
