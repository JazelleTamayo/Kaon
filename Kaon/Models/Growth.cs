using System.ComponentModel.DataAnnotations;

namespace Kaon.Models;

// Module 15: Landing Page & Referrals.
//  - Referral codes: an owner invites another carinderia with their own link. When the new carinderia
//    pays its first month, the owner who invited it gets free days (set by the Kaon admin).
//  - An inquiry form on the landing page for residents and owners who are not ready to sign up yet.
//  - Landing page visits are counted (target: 100 to 150 a month).

// Someone on the landing page asked about Kaon. Only the Kaon team sees these.
public class Inquiry
{
    public int Id { get; set; }

    // "resident" or "owner"
    [StringLength(20)]
    public string Kind { get; set; } = InquiryKinds.Resident;

    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    // Mobile number or email, as they typed it
    [Required, StringLength(150)]
    public string Contact { get; set; } = "";

    // The carinderia they want on Kaon (and where it is)
    [StringLength(150)]
    public string? Carinderia { get; set; }

    [StringLength(500)]
    public string? Message { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // The Kaon team followed it up
    public DateTime? DoneAt { get; set; }
}

public static class InquiryKinds
{
    public const string Resident = "resident";
    public const string Owner = "owner";

    public static string Text(string kind) => kind == Owner ? "Carinderia owner" : "Resident";
}

public class InquiryForm
{
    public string Kind { get; set; } = InquiryKinds.Resident;

    [Required(ErrorMessage = "Please enter your name."), StringLength(100)]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Please enter a mobile number or email so we can reply."), StringLength(150)]
    public string Contact { get; set; } = "";

    [StringLength(150)]
    public string? Carinderia { get; set; }

    [StringLength(500, ErrorMessage = "Please keep it under 500 characters.")]
    public string? Message { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please agree to the Privacy Notice.")]
    public bool AcceptPrivacy { get; set; }

    // Hidden field only bots fill in
    public string? Website { get; set; }
}

// One visit to a public page (no personal data: just which page and when)
public class PageVisit
{
    public int Id { get; set; }

    // "home" (the landing page) or "for-carinderias" (the owner sign-up page)
    [StringLength(30)]
    public string Page { get; set; } = "home";

    public DateTime At { get; set; } = DateTime.Now;
}

// What the owner sees in "Invite another carinderia"
public class ReferralPanel
{
    public string Code { get; set; } = "";
    public string Link { get; set; } = "";
    public int RewardDays { get; set; }
    public List<(string Name, DateTime JoinedAt, bool Rewarded)> Referred { get; set; } = new();
}

// The Kaon admin's overview numbers for Module 15
public class GrowthStats
{
    public int VisitsThisMonth { get; set; }
    public int SignUpPageVisitsThisMonth { get; set; }
    public int Referrals { get; set; }
    public int OpenInquiries { get; set; }

    public const int VisitTargetLow = 100;
    public const int VisitTargetHigh = 150;
}
