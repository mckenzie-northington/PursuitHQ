using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;

namespace PursuitHQ.API.Services
{
    /// <summary>
    /// Hands one photo from a phone to the page open on a laptop.
    ///
    /// The laptop shows a QR code; the phone that scans it is not signed in, so
    /// the code itself is the permission. That is why it is 256 random bits,
    /// lasts ten minutes, works once, and allows only this: adding a photo. It
    /// cannot read anything, and only the student who made it can collect.
    ///
    /// Through the database, because the phone and the laptop may be talking to
    /// different copies of the API. The photo is deleted the moment it is
    /// collected, and otherwise once the link runs out.
    /// </summary>
    public class PhoneUploads
    {
        public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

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

        /// <summary>Whether a photo sent with this code would be accepted.</summary>
        public Task<bool> IsOpenAsync(string code, CancellationToken ct = default) => Open(code).AnyAsync(ct);

        /// <summary>False when the code is wrong, used or expired.</summary>
        public async Task<bool> TryAddAsync(string code, EncodedPhoto photo, CancellationToken ct = default) =>
            await Open(code).ExecuteUpdateAsync(s => s
                .SetProperty(l => l.Photo, photo.Bytes)
                .SetProperty(l => l.ContentType, photo.ContentType), ct) == 1;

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

            // Whoever deletes it gets it, so it is handed over once.
            return await mine.ExecuteDeleteAsync(ct) == 1
                ? (true, new EncodedPhoto(link.Photo, link.ContentType!))
                : (false, null);
        }

        private IQueryable<Models.PhoneLink> Open(string code)
        {
            var hash = Hash(code);
            var now = Now;

            return _db.PhoneLinks.Where(l => l.CodeHash == hash && l.Photo == null && l.ExpiresAtUtc > now);
        }

        private static string Hash(string code) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
    }
}
