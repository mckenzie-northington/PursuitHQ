using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace PursuitHQ.API.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string? Major { get; set; }
        public int? GraduationYear { get; set; }
        public string TimeZone { get; set; } = "America/New_York";

        [MaxLength(200)]
        public string? School { get; set; }

        public EducationLevel EducationLevel { get; set; } = EducationLevel.NotSet;

        /// <summary>
        /// Whether this student shows up when another one searches.
        ///
        /// False by default, and that default is the point. Being findable by
        /// strangers is not something to be enrolled in by signing up for a
        /// planner - it has to be switched on, knowing what it does.
        /// </summary>
        public bool IsDiscoverable { get; set; }

        /// <summary>
        /// Storage key for the profile photo, never shown to a client.
        ///
        /// The photo is served through an endpoint that checks who is asking,
        /// not from a public folder - otherwise anyone who learned the file
        /// name could fetch a student's picture without an account.
        /// </summary>
        [MaxLength(300)]
        public string? PhotoPath { get; set; }

        [MaxLength(100)]
        public string? PhotoContentType { get; set; }
        /// <summary>
        /// Colors this student has saved to reuse, as a comma-separated list
        /// of hex values.
        ///
        /// A joined string rather than a table of its own: this is a short,
        /// ordered list that is always read and written whole, and it never
        /// needs to be queried or joined against. A ColorPreference table
        /// would be four files and a foreign key to store what fits in a
        /// column.
        /// </summary>
        [MaxLength(500)]
        public string? SavedColors { get; set; }

        /// <summary>
        /// Checked at sign-up against a minimum age.
        ///
        /// Stored rather than discarded after the check, because the rules that
        /// apply to somebody depend on their age and change as they get older -
        /// keeping only "passed the check on the day they joined" answers the
        /// wrong question a year later. It is the only reason this is here; it
        /// is never shown to another student.
        /// </summary>
        public DateOnly? DateOfBirth { get; set; }

        /// <summary>
        /// When this student accepted the terms and privacy policy.
        ///
        /// The evidence that they were actually shown, which is the part that
        /// matters - a policy nobody was presented with is a policy that did
        /// not do its job.
        /// </summary>
        public DateTime? TermsAcceptedAt { get; set; }

        /// <summary>
        /// Whether this student has been shown the walkthrough.
        ///
        /// On the account rather than in the browser, because "have you seen
        /// this" is a fact about the person, not about a device. Stored in the
        /// browser it would restart on their phone, restart again in a second
        /// browser, and vanish whenever they cleared site data - three ways to
        /// be shown a beginner's tour months after becoming a regular.
        ///
        /// Set back to false by the "show it again" button in settings, which is
        /// why this is a flag rather than a completion date.
        /// </summary>
        public bool HasSeenTour { get; set; }

        // --- Billing ------------------------------------------------------
        // Written only by billing code (Phase 4: Stripe webhooks). Nothing a
        // client sends can set these. Existing accounts default to Free/None.

        [MaxLength(100)]
        public string? StripeCustomerId { get; set; }

        [MaxLength(100)]
        public string? StripeSubscriptionId { get; set; }

        public PlanTier PlanTier { get; set; } = PlanTier.Free;

        public SubscriptionStatus SubscriptionStatus { get; set; } = SubscriptionStatus.None;

        /// <summary>
        /// When paid access ends: the end of the paid period for a monthly
        /// plan, or the pass's expiry.
        ///
        /// UTC, unlike every other DateTime on this class. Those are wall-clock
        /// times shown to the student; this is an instant agreed with Stripe,
        /// which reports it in UTC, and comparing it against anything but
        /// DateTime.UtcNow would shift someone's access by their time zone.
        /// The app-wide converter hands it back with Kind = Unspecified; the
        /// value is still UTC.
        /// </summary>
        public DateTime? PlanExpiresAtUtc { get; set; }

        /// <summary>
        /// A monthly plan that has been cancelled but still runs to
        /// PlanExpiresAtUtc. Shown as "ends on ..." rather than "renews on ...".
        /// </summary>
        public bool PlanCancelAtPeriodEnd { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}