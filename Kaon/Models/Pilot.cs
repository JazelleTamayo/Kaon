namespace Kaon.Models;

// Module 13: Pilot metrics. The numbers the Stage 3 validation report needs, for one carinderia and one
// pilot period. Counts only: no customer names, phones or comments, so the Kaon admin can see them.
public class PilotVm
{
    public StoreSettings Store { get; set; } = new();
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public int Days => (To - From).Days + 1;

    // C1. Ordering ahead instead of walking in
    public int SignUps { get; set; }               // customer accounts made during the pilot
    public int SignUpsAfterQr { get; set; }        // of them, how many came from scanning the QR code
    public int SignUpsWhoOrdered { get; set; }     // of them, how many placed 1 or more orders
    public double? PreOrderPercent => SignUps == 0 ? null : 100.0 * SignUpsWhoOrdered / SignUps;

    // C2. Delivery
    public int Orders { get; set; }                // not cancelled
    public int Pickup { get; set; }
    public int Delivery { get; set; }
    public int Completed { get; set; }
    public int Cancelled { get; set; }
    public double? DeliveryPercent => Orders == 0 ? null : 100.0 * Delivery / Orders;

    // C3. Ordering again
    public int Customers { get; set; }             // customers with 1 or more orders in the pilot
    public int RepeatCustomers { get; set; }       // customers with 2 or more
    public double? RepeatPercent => Customers == 0 ? null : 100.0 * RepeatCustomers / Customers;

    // From the in-app survey, answered during the pilot
    public FeedbackStats Feedback { get; set; } = new();

    // O1–O3. The owner's problem log, in the columns of the daily order log (Form B2)
    public int MixedUp { get; set; }               // O1
    public int MissedOrLate { get; set; }          // O2 (forgotten + late)
    public int WrongType { get; set; }             // O3
    public int OtherProblems { get; set; }
    public double PerWeek(int total) => Days == 0 ? 0 : total * 7.0 / Days;
    public int? ProblemsPerWeekBefore { get; set; }   // the owner's latest answer in the app

    public List<PilotDay> Daily { get; set; } = new();

    // Targets from the workbook's Success Criteria and the validation form's KPI map
    public const double PreOrderTarget = 60;
    public const double DeliveryTarget = 20;
    public const double RepeatTarget = 50;
}

public class PilotDay
{
    public DateTime Date { get; set; }
    public int Total { get; set; }
    public int Pickup { get; set; }
    public int Delivery { get; set; }
    public int Completed { get; set; }
    public int SignUps { get; set; }
    public int MixedUp { get; set; }
    public int MissedOrLate { get; set; }
    public int WrongType { get; set; }
}
