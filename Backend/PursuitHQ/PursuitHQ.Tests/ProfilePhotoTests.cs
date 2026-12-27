using PursuitHQ.API.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace PursuitHQ.Tests
{
    /// <summary>
    /// Uploads are decoded only as JPEG, PNG or WebP. That is what keeps the
    /// TIFF and ICC flaws in the pinned ImageSharp 3.1 out of reach, so it is
    /// worth a test that fails if the decoder list ever widens again.
    /// </summary>
    public sealed class ProfilePhotoTests
    {
        private sealed class MemoryStorage : IFileStorageService
        {
            public List<byte[]> Saved { get; } = new();

            public async Task<string> SaveAsync(Stream content, string originalFileName, CancellationToken ct = default)
            {
                using var copy = new MemoryStream();
                await content.CopyToAsync(copy, ct);
                Saved.Add(copy.ToArray());
                return $"stored/{originalFileName}";
            }

            public Task<Stream> OpenAsync(string storedPath, CancellationToken ct = default) => throw new NotSupportedException();
            public Task DeleteAsync(string storedPath, CancellationToken ct = default) => Task.CompletedTask;
            public Task<string?> CheckAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        }

        private static MemoryStream Encoded(Action<Image<Rgba32>, Stream> save)
        {
            using var image = new Image<Rgba32>(40, 30, new Rgba32(30, 120, 200));
            var stream = new MemoryStream();
            save(image, stream);
            stream.Position = 0;
            return stream;
        }

        [Fact]
        public async Task A_png_stays_a_png()
        {
            var storage = new MemoryStorage();
            var stored = await new ProfilePhotoService(storage).SaveAsync(Encoded((i, s) => i.SaveAsPng(s)));

            Assert.Equal("image/png", stored.ContentType);
            Assert.Single(storage.Saved);
        }

        [Fact]
        public async Task A_jpeg_is_accepted()
        {
            var stored = await new ProfilePhotoService(new MemoryStorage()).SaveAsync(Encoded((i, s) => i.SaveAsJpeg(s)));

            Assert.Equal("image/jpeg", stored.ContentType);
        }

        [Fact]
        public async Task A_webp_is_accepted_and_stored_as_jpeg()
        {
            var stored = await new ProfilePhotoService(new MemoryStorage()).SaveAsync(Encoded((i, s) => i.SaveAsWebp(s)));

            Assert.Equal("image/jpeg", stored.ContentType);
        }

        [Fact]
        public async Task A_tiff_is_refused_and_never_decoded()
        {
            var storage = new MemoryStorage();

            await Assert.ThrowsAsync<InvalidImageException>(() =>
                new ProfilePhotoService(storage).SaveAsync(Encoded((i, s) => i.SaveAsTiff(s))));

            Assert.Empty(storage.Saved);
        }

        [Fact]
        public async Task Something_that_is_not_an_image_is_refused()
        {
            await Assert.ThrowsAsync<InvalidImageException>(() =>
                new ProfilePhotoService(new MemoryStorage()).SaveAsync(new MemoryStream("not a picture"u8.ToArray())));
        }
    }
}
