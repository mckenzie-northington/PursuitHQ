using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PursuitHQ.API.Models;

namespace PursuitHQ.API.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        // Academic
        public DbSet<Course> Courses => Set<Course>();
        public DbSet<ClassSchedule> ClassSchedules => Set<ClassSchedule>();
        public DbSet<Assignment> Assignments => Set<Assignment>();
        public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();

        // Study materials
        public DbSet<MaterialFolder> MaterialFolders => Set<MaterialFolder>();
        public DbSet<StudyMaterial> StudyMaterials => Set<StudyMaterial>();
        public DbSet<Note> Notes => Set<Note>();

        // Study tools
        public DbSet<StudySession> StudySessions => Set<StudySession>();
        public DbSet<FlashcardDeck> FlashcardDecks => Set<FlashcardDeck>();
        public DbSet<Flashcard> Flashcards => Set<Flashcard>();
        public DbSet<Quiz> Quizzes => Set<Quiz>();
        public DbSet<QuizQuestion> QuizQuestions => Set<QuizQuestion>();
        public DbSet<QuizAttempt> QuizAttempts => Set<QuizAttempt>();
        public DbSet<QuizAnswer> QuizAnswers => Set<QuizAnswer>();
        public DbSet<StudyGuide> StudyGuides => Set<StudyGuide>();
        public DbSet<StudyConversation> StudyConversations => Set<StudyConversation>();
        public DbSet<StudyMessage> StudyMessages => Set<StudyMessage>();
        public DbSet<HomeworkProblem> HomeworkProblems => Set<HomeworkProblem>();

        // Shared between copies of the API
        public DbSet<RateCounter> RateCounters => Set<RateCounter>();
        public DbSet<JobLease> JobLeases => Set<JobLease>();
        public DbSet<QueuedEmail> QueuedEmails => Set<QueuedEmail>();
        public DbSet<PhoneLink> PhoneLinks => Set<PhoneLink>();
        public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

        // Career
        public DbSet<JobApplication> JobApplications => Set<JobApplication>();
        public DbSet<Resume> Resumes => Set<Resume>();
        public DbSet<Goal> Goals => Set<Goal>();
        public DbSet<Skill> Skills => Set<Skill>();
        public DbSet<Certification> Certifications => Set<Certification>();

        // Notifications
        public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
        public DbSet<Notification> Notifications => Set<Notification>();

        public DbSet<Reminder> Reminders => Set<Reminder>();

        public DbSet<SavedJob> SavedJobs => Set<SavedJob>();

        // --- Students and messaging ---------------------------------
        public DbSet<Connection> Connections => Set<Connection>();
        public DbSet<Conversation> Conversations => Set<Conversation>();
        public DbSet<ConversationMember> ConversationMembers => Set<ConversationMember>();
        public DbSet<Message> Messages => Set<Message>();
        public DbSet<MessageReaction> MessageReactions => Set<MessageReaction>();
        public DbSet<MessageAttachment> MessageAttachments => Set<MessageAttachment>();

        /// <summary>Shareable group links. Token hashes only - see GroupInvite.</summary>
        public DbSet<GroupInvite> GroupInvites => Set<GroupInvite>();

        /// <summary>Safety reports. Ids only, no foreign keys - see Report.</summary>
        public DbSet<Report> Reports => Set<Report>();

        /// <summary>
        /// Append-only tally of accounts created and destroyed. Holds no
        /// identifiers - see AccountEvent.
        /// </summary>
        public DbSet<AccountEvent> AccountEvents => Set<AccountEvent>();

        /// <summary>
        /// AI credits used, per student, feature and period. Changed only by
        /// atomic statements in EntitlementService - see AiUsageCounter.
        /// </summary>
        public DbSet<AiUsageCounter> AiUsageCounters => Set<AiUsageCounter>();

        /// <summary>Estimated AI spend per UTC month, free and paid. No user ids.</summary>
        public DbSet<AiSpend> AiSpends => Set<AiSpend>();

        /// <summary>Stripe events already handled. See ProcessedStripeEvent.</summary>
        public DbSet<ProcessedStripeEvent> ProcessedStripeEvents => Set<ProcessedStripeEvent>();

        /// <summary>Paid Semester Passes, so a refund can take back exactly what it bought.</summary>
        public DbSet<SemesterPassPurchase> SemesterPassPurchases => Set<SemesterPassPurchase>();

        /// <summary>
        /// Every DateTime column is PostgreSQL "timestamp with time zone", and
        /// Npgsql refuses to write a DateTime whose Kind is Unspecified to one.
        /// Unspecified is exactly what we get everywhere that matters: a
        /// datetime-local input sends "2026-09-08T09:00" with no offset, and
        /// DateOnly.ToDateTime() produces Unspecified too. Without this, every
        /// calendar query threw.
        ///
        /// The rule for this app is that a stored DateTime is a WALL-CLOCK
        /// time, not an instant. A 9am class is 9am; a paper due at 11:59pm is
        /// due at 11:59pm. So going in we only stamp the Kind so the driver
        /// will accept the value, and coming out we strip the Kind back to
        /// Unspecified.
        ///
        /// Stripping it on the way out is the half that matters to the UI:
        /// System.Text.Json writes a Utc DateTime with a trailing "Z", the
        /// browser would read that as an instant and shift it into local time,
        /// and an assignment due at 11:59pm would land on the wrong day in the
        /// calendar. Unspecified serializes with no suffix, which JavaScript
        /// parses as local time - the same wall clock we stored.
        ///
        /// A value that genuinely carries an offset (Kind = Local) is converted
        /// to UTC first, so it still means the same instant.
        /// </summary>
        protected override void ConfigureConventions(ModelConfigurationBuilder builder)
        {
            base.ConfigureConventions(builder);

            // Registering DateTime also covers DateTime? properties - EF wraps
            // the converter for nulls on its own.
            builder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        }

        // Public because EF constructs it by reflection from the type argument
        // above.
        public sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
        {
            public UtcDateTimeConverter() : base(
                toDb => ToUtc(toDb),
                fromDb => DateTime.SpecifyKind(fromDb, DateTimeKind.Unspecified))
            {
            }
        }

        private static DateTime ToUtc(DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

        protected override void OnModelCreating(ModelBuilder builder)
        {
            // Required: sets up all of Identity's own tables.
            base.OnModelCreating(builder);

            // --- Connections ------------------------------------------------
            // One row per pair, whichever way round it was created. Every
            // lookup in ConnectionService assumes that, and a second row for
            // the same two people would make "are they connected" ambiguous.
            builder.Entity<Connection>()
                .HasIndex(c => new { c.RequesterId, c.AddresseeId })
                .IsUnique();

            // Drives the incoming-requests list and the unread dot.
            builder.Entity<Connection>()
                .HasIndex(c => new { c.AddresseeId, c.Status });

            builder.Entity<Connection>()
                .HasOne(c => c.Requester).WithMany()
                .HasForeignKey(c => c.RequesterId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<Connection>()
                .HasOne(c => c.Addressee).WithMany()
                .HasForeignKey(c => c.AddresseeId)
                .OnDelete(DeleteBehavior.Cascade);

            // --- Conversations ----------------------------------------------
            // Deleting a conversation takes its membership and its messages:
            // neither means anything on its own.
            builder.Entity<ConversationMember>()
                .HasOne(m => m.Conversation).WithMany(c => c.Members)
                .HasForeignKey(m => m.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<Message>()
                .HasOne(m => m.Conversation).WithMany()
                .HasForeignKey(m => m.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            // One membership row per person per conversation. Rejoining a group
            // clears LeftAt rather than adding a second row - see AddMembers.
            builder.Entity<ConversationMember>()
                .HasIndex(m => new { m.ConversationId, m.UserId })
                .IsUnique();

            // The conversation list, run on every poll.
            builder.Entity<ConversationMember>()
                .HasIndex(m => new { m.UserId, m.LeftAt });

            // A link is looked up by its hash and nothing else, and goes when
            // its group does.
            builder.Entity<GroupInvite>(e =>
            {
                e.Property(i => i.TokenHash).HasMaxLength(64);
                e.HasIndex(i => i.TokenHash).IsUnique();
                e.HasIndex(i => i.ConversationId);
                e.HasOne(i => i.Conversation).WithMany()
                    .HasForeignKey(i => i.ConversationId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<ConversationMember>()
                .HasOne(m => m.User).WithMany()
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // SetNull, not Cascade and not Restrict.
            //
            // Cascade would erase somebody's half of everyone else's group
            // conversations when they delete their account, leaving the rest
            // answering questions that are no longer there. Restrict, which is
            // what this used to be, expressed the same intent but had nothing
            // behind it: the database simply refused the delete, so anyone who
            // had ever sent a message could not delete their account at all.
            //
            // Detaching is the answer both were reaching for. The message stays
            // readable for the people it was sent to; the link back to the
            // person is gone, and the API renders a null sender as a deleted
            // account. Everything that is theirs alone - profile, courses,
            // files, photo - is still destroyed.
            builder.Entity<Message>()
                .HasOne(m => m.Sender).WithMany()
                .HasForeignKey(m => m.SenderId)
                .OnDelete(DeleteBehavior.SetNull);

            // Messages are paged newest-first by id within a conversation.
            builder.Entity<Message>()
                .HasIndex(m => new { m.ConversationId, m.Id });

            // A reply points at another message in the same conversation.
            // Restrict rather than Cascade: deleting one message must not
            // silently take every answer to it with it, and messages are
            // soft-deleted here anyway.
            builder.Entity<Message>()
                .HasOne(m => m.ReplyToMessage).WithMany()
                .HasForeignKey(m => m.ReplyToMessageId)
                .OnDelete(DeleteBehavior.Restrict);

            // The conversation list and the unread poll both filter on this.
            builder.Entity<ConversationMember>()
                .HasIndex(m => new { m.UserId, m.Status });

            // Reactions and attachments belong to their message and mean
            // nothing without it, so they go when it goes.
            // Every question asked of this table is "what happened between these
            // two dates", so that is what it is indexed for.
            builder.Entity<AccountEvent>()
                .HasIndex(e => e.OccurredAt);

            // --- AI usage ---------------------------------------------------
            // The unique index is what EntitlementService's upsert targets
            // (ON CONFLICT), and what makes "one counter per student, feature
            // and period" true no matter how many requests arrive at once.
            builder.Entity<AiUsageCounter>(e =>
            {
                e.Property(c => c.PeriodKey).HasMaxLength(16);
                e.HasIndex(c => new { c.UserId, c.Feature, c.PeriodKey }).IsUnique();

                // Deleting an account deletes its usage. Nothing to keep.
                e.HasOne(c => c.User)
                    .WithMany()
                    .HasForeignKey(c => c.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<ProcessedStripeEvent>(e =>
            {
                e.HasKey(x => x.Id);
                e.Property(x => x.Id).HasMaxLength(255);
                e.Property(x => x.Type).HasMaxLength(100);
            });

            builder.Entity<SemesterPassPurchase>(e =>
            {
                e.Property(p => p.CheckoutSessionId).HasMaxLength(255);
                e.Property(p => p.PaymentIntentId).HasMaxLength(255);
                e.HasIndex(p => p.CheckoutSessionId).IsUnique();
                e.HasIndex(p => p.PaymentIntentId);

                // A deleted account takes its purchase history with it, like
                // everything else it owns. Stripe keeps its own records.
                e.HasOne(p => p.User).WithMany()
                    .HasForeignKey(p => p.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Webhooks find the user by their Stripe customer.
            builder.Entity<ApplicationUser>()
                .HasIndex(u => u.StripeCustomerId);

            builder.Entity<AiSpend>(e =>
            {
                e.Property(s => s.PeriodKey).HasMaxLength(16);
                e.HasIndex(s => new { s.PeriodKey, s.IsFreeTier }).IsUnique();
            });

            builder.Entity<MessageReaction>()
                .HasOne(r => r.Message).WithMany(m => m.Reactions)
                .HasForeignKey(r => r.MessageId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<MessageAttachment>()
                .HasOne(a => a.Message).WithMany(m => m.Attachments)
                .HasForeignKey(a => a.MessageId)
                .OnDelete(DeleteBehavior.Cascade);

            // One of each emoji per person per message. This is what makes
            // the toggle safe - a double click cannot leave two behind.
            builder.Entity<MessageReaction>()
                .HasIndex(r => new { r.MessageId, r.UserId, r.Emoji })
                .IsUnique();

            // Reactions are the one thing here that is deleted outright rather
            // than detached. A reaction is a name attached to an emoji and
            // nothing else - anonymised it says only that somebody, once,
            // reacted, which is not worth keeping. Restrict stays so that no
            // path deletes them by accident; AuthController removes the
            // student's own reactions deliberately before deleting the account.
            builder.Entity<MessageReaction>()
                .HasOne(r => r.User).WithMany()
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // --- Study chat -------------------------------------------------
            // Deleting a conversation takes its messages with it: a message
            // outside its conversation means nothing.
            builder.Entity<StudyMessage>()
                .HasOne(m => m.Conversation)
                .WithMany(c => c.Messages)
                .HasForeignKey(m => m.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            // A saved guide outlives the chat that produced it, so deleting the
            // conversation must not cascade into the library.
            builder.Entity<StudyMessage>()
                .HasOne(m => m.SavedStudyGuide)
                .WithMany()
                .HasForeignKey(m => m.SavedStudyGuideId)
                .OnDelete(DeleteBehavior.SetNull);

            // Same for a saved practice test.
            builder.Entity<StudyMessage>()
                .HasOne(m => m.SavedQuiz)
                .WithMany()
                .HasForeignKey(m => m.SavedQuizId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<StudyConversation>()
                .HasIndex(c => new { c.UserId, c.CourseId });

            builder.Entity<StudyMessage>()
                .HasIndex(m => new { m.ConversationId, m.CreatedAt });

            // --- Homework help ----------------------------------------------
            // A problem belongs to the student and, if they picked one, to a
            // course. Either going takes the problem with it.
            builder.Entity<HomeworkProblem>()
                .HasOne(p => p.User).WithMany()
                .HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
            builder.Entity<HomeworkProblem>()
                .HasOne(p => p.Course).WithMany()
                .HasForeignKey(p => p.CourseId).OnDelete(DeleteBehavior.Cascade);
            builder.Entity<HomeworkProblem>()
                .HasIndex(p => new { p.UserId, p.CreatedAt });

            // --- Shared between copies of the API ---------------------------
            // The keys are what the upserts in SharedCounter, JobLock and
            // PhoneUploads target (ON CONFLICT).
            builder.Entity<RateCounter>(e =>
            {
                e.HasKey(c => c.Key);
                e.Property(c => c.Key).HasMaxLength(120);
                e.HasIndex(c => c.ExpiresAtUtc);
            });
            builder.Entity<JobLease>(e =>
            {
                e.HasKey(l => l.Name);
                e.Property(l => l.Name).HasMaxLength(60);
            });
            builder.Entity<QueuedEmail>().HasIndex(m => m.NextAttemptAtUtc);
            builder.Entity<PhoneLink>(e =>
            {
                e.HasKey(l => l.UserId);
                e.HasIndex(l => l.CodeHash).IsUnique();
                e.HasOne(l => l.User).WithMany()
                    .HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.Cascade);
            });

            // --- Self-referencing folder tree -------------------------------
            // Deleting a folder must not cascade up into its parent, so the
            // child relationship is Restrict. Deleting a folder's children is
            // handled explicitly in the service layer.
            builder.Entity<MaterialFolder>()
                .HasOne(f => f.ParentFolder)
                .WithMany(f => f.ChildFolders)
                .HasForeignKey(f => f.ParentFolderId)
                .OnDelete(DeleteBehavior.Restrict);

            // --- Quiz answers have two parents ------------------------------
            // Cascade from the attempt (deleting an attempt removes its answers),
            // but Restrict from the question so deleting a question does not
            // silently wipe historical attempt data.
            builder.Entity<QuizAnswer>()
                .HasOne(a => a.Attempt)
                .WithMany(at => at.Answers)
                .HasForeignKey(a => a.AttemptId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<QuizAnswer>()
                .HasOne(a => a.Question)
                .WithMany()
                .HasForeignKey(a => a.QuestionId)
                .OnDelete(DeleteBehavior.Restrict);

            // --- Generated study tools keep their source loosely ------------
            // Deleting the source file or note should not delete the flashcards,
            // quiz, or study guide the student generated from it.
            builder.Entity<FlashcardDeck>()
                .HasOne(d => d.SourceMaterial).WithMany()
                .HasForeignKey(d => d.SourceMaterialId).OnDelete(DeleteBehavior.SetNull);
            builder.Entity<FlashcardDeck>()
                .HasOne(d => d.SourceNote).WithMany()
                .HasForeignKey(d => d.SourceNoteId).OnDelete(DeleteBehavior.SetNull);

            builder.Entity<Quiz>()
                .HasOne(q => q.SourceMaterial).WithMany()
                .HasForeignKey(q => q.SourceMaterialId).OnDelete(DeleteBehavior.SetNull);
            builder.Entity<Quiz>()
                .HasOne(q => q.SourceNote).WithMany()
                .HasForeignKey(q => q.SourceNoteId).OnDelete(DeleteBehavior.SetNull);

            builder.Entity<StudyGuide>()
                .HasOne(g => g.SourceMaterial).WithMany()
                .HasForeignKey(g => g.SourceMaterialId).OnDelete(DeleteBehavior.SetNull);
            builder.Entity<StudyGuide>()
                .HasOne(g => g.SourceNote).WithMany()
                .HasForeignKey(g => g.SourceNoteId).OnDelete(DeleteBehavior.SetNull);

            // --- One preferences row per student ----------------------------
            builder.Entity<NotificationPreference>()
                .HasIndex(p => p.UserId)
                .IsUnique();

            // --- Prevent duplicate reminders --------------------------------
            // NotificationService checks this before sending.
            builder.Entity<Notification>()
                .HasIndex(n => new { n.UserId, n.Type, n.RelatedEntityType, n.RelatedEntityId });

            // --- Indexes for the queries the app actually runs --------------
            builder.Entity<Course>().HasIndex(c => new { c.UserId, c.Semester });
            builder.Entity<Assignment>().HasIndex(a => a.DueDate);
            builder.Entity<CalendarEvent>().HasIndex(e => new { e.UserId, e.StartDateTime });
            builder.Entity<Reminder>().HasIndex(r => new { r.UserId, r.Date });
            builder.Entity<SavedJob>().HasIndex(j => new { j.UserId, j.SavedAt });

            // Deleting a resume must not take the saved jobs with it. The score
            // was real when it was recorded, and the posting text is kept on the
            // row anyway - losing the whole job because a resume was tidied up
            // would be the wrong trade.
            builder.Entity<SavedJob>()
                .HasOne(j => j.Resume)
                .WithMany()
                .HasForeignKey(j => j.ResumeId)
                .OnDelete(DeleteBehavior.SetNull);
            builder.Entity<StudySession>().HasIndex(s => new { s.UserId, s.ScheduledDate });
            builder.Entity<JobApplication>().HasIndex(j => new { j.UserId, j.Status });
            builder.Entity<StudyMaterial>().HasIndex(m => new { m.CourseId, m.FolderId });
            builder.Entity<Note>().HasIndex(n => new { n.CourseId, n.FolderId });
        }
    }
}
