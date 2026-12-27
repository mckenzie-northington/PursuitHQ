using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;

namespace PursuitHQ.API.Services
{
    public enum PhoneLinkState
    {
        /// <summary>Wrong, expired, replaced or disconnected.</summary>
        Closed,
        Ready,

        /// <summary>The computer has not collected the last photo.</summary>
        PhotoWaiting
    }

    /// <summary>
    /// Hands photos from a phone to the page open on a laptop, one at a time.
    ///
    /// The laptop shows a QR code; the phone that scans it is not signed in, so
    /// the code itself is the permission. That is why it is 256 random bits,
    /// has to be used within ten minutes, stops working after an hour without a
    /// photo, and allows only this: adding a photo. It cannot read anything, and
    /// only the student who made it can collect.
    ///
    /// Through the database, because the phone and the laptop may be talking to
    /// different copies of the API. A photo is deleted the moment it is
    /// collected, and otherwise once the link runs out.
    /// </summary>
    public class PhoneUploads
    {
        /// <summary>How long a new code may wait for its first photo.</summary>
        public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

        /// <summary>How long the phone stays connected after each photo.</summary>
        public static readonly TimeSpan Connected = TimeSpan.FromHours(1);

        private readonly ApplicationDbContext _db;
        private readonly TimeProvider _time;

        public PhoneUploads(ApplicationDbContext db, TimeProvider time)
        {
            _db = db;
            _time = time;
        }

        private DateTime Now => _time.GetUtcNow().UtcDateTime;

        /// <summary>Makes a link, replacing any this student already had.</summary>
        public async Task<(string Id, string Code)> CreateAsync(string userId, CancellationToken ct = default)
        {
            var id = Guid.NewGuid().ToString("N");
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var hash = Hash(code);
            var expires = Now + Lifetime;

            await _db.Database.ExecuteSqlAsync($"""
                INSERT INTO "PhoneLinks" ("UserId", "LinkId", "CodeHash", "ExpiresAtUtc")
                VALUES ({userId}, {id}, {hash}, {expires})
                ON CONFLICT ("UserId") DO UPDATE SET
                    "LinkId" = excluded."LinkId", "CodeHash" = excluded."CodeHash",
                    "ExpiresAtUtc" = excluded."ExpiresAtUtc", "Photo" = NULL, "ContentType" = NULL
                """, ct);

            return (id, code);
        }

        /// <summary>What would happen to a photo sent with this code.</summary>
        public async Task<PhoneLinkState> StateAsync(string code, CancellationToken ct = default)
        {
            var waiting = await Open(code).Select(l => (bool?)(l.Photo != null)).FirstOrDefaultAsync(ct);

            return waiting switch
            {
                null => PhoneLinkState.Closed,
                true => PhoneLinkState.PhotoWaiting,
                false => PhoneLinkState.Ready
            };
        }

        /// <summary>
        /// Adds the photo and keeps the phone connected for longer. False when
        /// the code no longer works, or the last photo is still waiting: that
        /// one is never replaced, so nothing sent is lost.
        /// </summary>
        public async Task<bool> TryAddAsync(string code, EncodedPhoto photo, CancellationToken ct = default)
        {
            var expires = Now + Connected;

            return await Open(code).Where(l => l.Photo == null).ExecuteUpdateAsync(s => s
                .SetProperty(l => l.Photo, photo.Bytes)
                .SetProperty(l => l.ContentType, photo.ContentType)
                .SetProperty(l => l.ExpiresAtUtc, expires), ct) == 1;
        }

        /// <summary>Stops the student's code from working.</summary>
        public Task CloseAsync(string userId, CancellationToken ct = default) =>
            _db.PhoneLinks.Where(l => l.UserId == userId).ExecuteDeleteAsync(ct);

        /// <summary>
        /// Not found when there is no such link. Otherwise the photo, which is
        /// then forgotten, or null while it has not arrived.
        /// </summary>
        public async Task<(bool Found, EncodedPhoto? Photo)> TakeAsync(
            string userId, string id, CancellationToken ct = default)
        {
            var now = Now;
            var mine = _db.PhoneLinks.Where(l => l.UserId == userId && l.LinkId == id && l.ExpiresAtUtc > now);

            var link = await mine.AsNoTracking().FirstOrDefaultAsync(ct);
            if (link is null) return (false, null);
            if (link.Photo is null) return (true, null);

            // Whoever clears it gets it, so it is handed over once.
            var cleared = await mine.Where(l => l.Photo != null).ExecuteUpdateAsync(s => s
                .SetProperty(l => l.Photo, (byte[]?)null)
                .SetProperty(l => l.ContentType, (string?)null), ct);

            return (true, cleared == 1 ? new EncodedPhoto(link.Photo, link.ContentType!) : null);
        }

        private IQueryable<Models.PhoneLink> Open(string code)
        {
            var hash = Hash(code);
            var now = Now;

            return _db.PhoneLinks.Where(l => l.CodeHash == hash && l.ExpiresAtUtc > now);
        }

        private static string Hash(string code) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
    }
}
