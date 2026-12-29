using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PursuitHQ.API.DTOs;
using PursuitHQ.API.DTOs.Homework;
using PursuitHQ.API.Services;

namespace PursuitHQ.API.Controllers
{
    /// <summary>
    /// Where a phone sends the photo after scanning the code on a laptop.
    ///
    /// Anonymous, so that a session running out never loses a photo: the code is
    /// the permission. See <see cref="PhoneUploads"/> for what it does and does not
    /// allow. The code travels in the body, never the address, so that it does
    /// not end up in a log.
    /// </summary>
    [ApiController]
    [AllowAnonymous]
    [Route("api/phone-upload")]
    public class PhoneUploadController : ControllerBase
    {
        private const long MaxBytes = 10 * 1024 * 1024;

        private readonly PhoneUploads _phone;
        private readonly IProfilePhotoService _photos;

        public PhoneUploadController(PhoneUploads phone, IProfilePhotoService photos)
        {
            _phone = phone;
            _photos = photos;
        }

        [HttpPost]
        [EnableRateLimiting("phone-upload")]
        [RequestSizeLimit(MaxBytes)]
        public async Task<IActionResult> Send([FromForm] PhonePhotoDto dto, CancellationToken ct)
        {
            // Before decoding anything: a stranger with no code gets no work done.
            if (await RefusalAsync(dto.Code, ct) is { } refusal) return refusal;

            if (dto.Photo is not { Length: > 0 })
            {
                return BadRequest(new ApiErrorDto("NoFile", "Choose a photo first."));
            }

            try
            {
                await using var upload = dto.Photo.OpenReadStream();
                var photo = await _photos.EncodeAsync(upload, ct);

                if (await _phone.TryAddAsync(dto.Code, photo, ct)) return NoContent();

                // Something changed while the photo was being read.
                return await RefusalAsync(dto.Code, ct) ?? NotCollected();
            }
            catch (InvalidImageException ex)
            {
                return BadRequest(new ApiErrorDto("InvalidImage", ex.Message));
            }
        }

        /// <summary>
        /// Asked every few seconds by the phone, so that it leaves the photo
        /// page when the student disconnects it. 204 while connected, then 410.
        /// </summary>
        [HttpPost("check")]
        public async Task<IActionResult> Check(PhoneCodeDto dto, CancellationToken ct) =>
            await _phone.StateAsync(dto.Code, ct) == PhoneLinkState.Closed ? Closed() : NoContent();

        private async Task<ObjectResult?> RefusalAsync(string code, CancellationToken ct) =>
            await _phone.StateAsync(code, ct) switch
            {
                PhoneLinkState.Ready => null,
                PhoneLinkState.PhotoWaiting => NotCollected(),
                _ => Closed()
            };

        private ObjectResult Closed() =>
            StatusCode(410, new ApiErrorDto(
                "LinkExpired",
                "This code no longer works. Get a new one on your computer and scan it."));

        private ObjectResult NotCollected() =>
            StatusCode(409, new ApiErrorDto(
                "PhotoWaiting",
                "Your computer hasn't picked up the last photo yet. Open Homework help on it, then send this one again."));
    }
}
