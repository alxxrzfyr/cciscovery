using System.Globalization;
using System.Text;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

public sealed class AttendanceController(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    TimeProvider clock,
    LiveUpdateTracker liveUpdates
) : Controller
{
    [HttpGet("Attendance/Ticket/{registrationId:int}")]
    [Authorize(Policy = AppPolicies.RequireStudent)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Ticket(int registrationId, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Challenge();
        }

        var registration = await db
            .Registrations.AsNoTracking()
            .Where(r =>
                r.RegistrationId == registrationId
                && r.UserId == userId
                && r.Status == RegistrationStatus.Confirmed
                && r.Event.Status == EventStatus.Approved
            )
            .Select(r => new
            {
                r.RegistrationId,
                r.EventId,
                EventTitle = r.Event.Title,
                OrganizationShortCode = r.Event.Organization.ShortCode,
                r.Event.StartDateUtc,
                r.Event.Venue,
                r.CheckInToken,
                r.AttendanceStatus,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (registration is null)
        {
            return NotFound();
        }

        return View(
            new AttendanceTicketViewModel
            {
                RegistrationId = registration.RegistrationId,
                EventId = registration.EventId,
                EventTitle = registration.EventTitle,
                OrganizationShortCode = registration.OrganizationShortCode,
                StartDateUtc = registration.StartDateUtc,
                Venue = registration.Venue,
                CheckInToken = registration.CheckInToken,
                AttendanceStatus = registration.AttendanceStatus,
                QrSvgOrDataUri = TicketQr.Render(registration.CheckInToken),
            }
        );
    }

    [HttpGet("Attendance/Scan/{eventId:int}")]
    [Authorize(Policy = AppPolicies.RequireOrganization)]
    public async Task<IActionResult> Scan(int eventId, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Challenge();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var model = await AccessibleEvents(userId)
            .Where(e => e.EventId == eventId)
            .Select(e => new AttendanceScanViewModel
            {
                EventId = e.EventId,
                EventTitle = e.Title,
                ConfirmedCount = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                PresentCount = e.Registrations.Count(r =>
                    r.Status == RegistrationStatus.Confirmed && r.AttendanceStatus == AttendanceStatus.Present
                ),
                StartDateUtc = e.StartDateUtc,
                CheckInOpensUtc = AttendanceWindow.OpensAtUtc(e.StartDateUtc),
                EndDateUtc = e.EndDateUtc,
                IsCheckInNotYetOpen = AttendanceWindow.IsNotYetOpen(e.StartDateUtc, now),
                IsCheckInClosed = AttendanceWindow.IsClosed(e.EndDateUtc, now),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return model is null ? NotFound() : View(model);
    }

    [HttpPost("Attendance/CheckIn")]
    [Authorize(Policy = AppPolicies.RequireOrganization)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("checkin")]
    public async Task<IActionResult> CheckIn(
        [FromForm] int eventId,
        [FromForm] string? token,
        CancellationToken cancellationToken
    )
    {
        if (!TryGetUserId(out var userId))
        {
            return Challenge();
        }

        var wantsJson = Request
            .Headers.Accept.ToString()
            .Contains("application/json", StringComparison.OrdinalIgnoreCase);

        var events = AccessibleEvents(userId).Where(e => e.EventId == eventId);
        var evt = await events
            .Select(e => new { e.StartDateUtc, e.EndDateUtc })
            .SingleOrDefaultAsync(cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

        token = token?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(token) || token.Length > 64)
        {
            const string message = "Enter a valid check-in token.";
            if (wantsJson)
            {
                return await CheckInJsonResultAsync(
                    events,
                    "error",
                    message,
                    token,
                    attendeeName: null,
                    studentNumber: null,
                    cancellationToken
                );
            }

            TempData["ErrorMessage"] = message;
            return RedirectToAction(nameof(Scan), new { eventId });
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (AttendanceWindow.IsClosed(evt.EndDateUtc, now))
        {
            const string message = "Attendance check-in is closed because this event has ended.";
            if (wantsJson)
            {
                return await CheckInJsonResultAsync(
                    events,
                    "error",
                    message,
                    token,
                    attendeeName: null,
                    studentNumber: null,
                    cancellationToken
                );
            }

            TempData["ErrorMessage"] = message;
            return RedirectToAction(nameof(Scan), new { eventId });
        }

        if (AttendanceWindow.IsNotYetOpen(evt.StartDateUtc, now))
        {
            var opensLocal = PhilippineTime.ToLocal(AttendanceWindow.OpensAtUtc(evt.StartDateUtc));
            var message =
                $"Attendance check-in is not open yet. Check-in opens on {opensLocal.ToString("MMM d, yyyy 'at' h:mm tt", CultureInfo.InvariantCulture)} PHT.";
            if (wantsJson)
            {
                return await CheckInJsonResultAsync(
                    events,
                    "error",
                    message,
                    token,
                    attendeeName: null,
                    studentNumber: null,
                    cancellationToken
                );
            }

            TempData["ErrorMessage"] = message;
            return RedirectToAction(nameof(Scan), new { eventId });
        }

        var registrations = db.Registrations.Where(r =>
            r.EventId == eventId
            && r.Status == RegistrationStatus.Confirmed
            && r.CheckInToken == token
            && events.Any(e => e.EventId == r.EventId)
        );
        var target = await registrations
            .AsNoTracking()
            .Select(r => new
            {
                r.UserId,
                r.AttendanceStatus,
                AttendeeName = r.User.FullName,
                StudentNumber = r.User.StudentNumber,
            })
            .SingleOrDefaultAsync(cancellationToken);

        var maxStartUtc =
            now <= DateTime.MaxValue - AttendanceWindow.EarlyCheckInLeadTime
                ? now + AttendanceWindow.EarlyCheckInLeadTime
                : DateTime.MaxValue;

        // Make the eligibility check and write one database operation, including on simultaneous scans.
        var updated = await registrations
            .Where(r =>
                r.AttendanceStatus != AttendanceStatus.Present
                && r.Event.StartDateUtc <= maxStartUtc
                && r.Event.EndDateUtc > now
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(r => r.AttendanceStatus, AttendanceStatus.Present)
                        .SetProperty(r => r.CheckedInAtUtc, now),
                cancellationToken
            );

        string jsonStatus;
        string resultMessage;
        string? attendeeName = null;
        string? studentNumber = null;

        if (updated > 0)
        {
            liveUpdates.NotifyOrganizationsChanged();
            liveUpdates.NotifyAdminChanged();
            if (target is not null)
            {
                liveUpdates.NotifyUserChanged(target.UserId);
            }

            jsonStatus = "success";
            resultMessage = "Attendance recorded.";
            attendeeName = target?.AttendeeName;
            studentNumber = target?.StudentNumber;
            if (!wantsJson)
            {
                TempData["SuccessMessage"] = resultMessage;
            }
        }
        else if (
            target?.AttendanceStatus == AttendanceStatus.Present
            || await registrations
                .AsNoTracking()
                .AnyAsync(r => r.AttendanceStatus == AttendanceStatus.Present, cancellationToken)
        )
        {
            jsonStatus = "duplicate";
            resultMessage = "This registration is already checked in.";
            attendeeName = target?.AttendeeName;
            studentNumber = target?.StudentNumber;
            if (!wantsJson)
            {
                TempData["InfoMessage"] = resultMessage;
            }
        }
        else
        {
            jsonStatus = "error";
            resultMessage = "This token does not match a confirmed registration for this event.";
            if (!wantsJson)
            {
                TempData["ErrorMessage"] = resultMessage;
            }
        }

        if (wantsJson)
        {
            return await CheckInJsonResultAsync(
                events,
                jsonStatus,
                resultMessage,
                token,
                attendeeName,
                studentNumber,
                cancellationToken
            );
        }

        return RedirectToAction(nameof(Scan), new { eventId });
    }

    private async Task<JsonResult> CheckInJsonResultAsync(
        IQueryable<Event> events,
        string status,
        string message,
        string? token,
        string? attendeeName,
        string? studentNumber,
        CancellationToken cancellationToken
    )
    {
        var counts = await events
            .Select(e => new
            {
                ConfirmedCount = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                PresentCount = e.Registrations.Count(r =>
                    r.Status == RegistrationStatus.Confirmed && r.AttendanceStatus == AttendanceStatus.Present
                ),
            })
            .SingleOrDefaultAsync(cancellationToken);

        var confirmedCount = counts?.ConfirmedCount ?? 0;
        var presentCount = counts?.PresentCount ?? 0;
        var remainingCount = Math.Max(0, confirmedCount - presentCount);
        var percent =
            confirmedCount > 0 ? Math.Clamp((int)Math.Round(presentCount * 100.0 / confirmedCount), 0, 100) : 0;

        return Json(
            new
            {
                status,
                message,
                token,
                attendeeName,
                studentNumber,
                confirmedCount,
                presentCount,
                remainingCount,
                percent,
            }
        );
    }

    private bool TryGetUserId(out int userId) =>
        int.TryParse(users.GetUserId(User), NumberStyles.Integer, CultureInfo.InvariantCulture, out userId);

    private IQueryable<Event> AccessibleEvents(int userId) =>
        db
            .Events.AsNoTracking()
            .Where(e =>
                e.Status == EventStatus.Approved
                && e.Organization.Status == OrganizationStatus.Verified
                && db.Users.Any(u => u.Id == userId && u.OrganizationId == e.OrganizationId)
            );

    // The fixed Version 4-L symbol fits all issued ASCII tokens, including the longer seeded tokens.
    private static class TicketQr
    {
        private const int Size = 33;
        private const int QuietZone = 4;
        private const int DataCodewords = 80;
        private const int FormatBits = 0x77C4; // Error correction L, mask 0, with the QR format XOR mask applied.
        private static readonly byte[] ErrorCorrectionPolynomial =
        [
            152,
            185,
            240,
            5,
            111,
            99,
            6,
            220,
            112,
            150,
            69,
            36,
            187,
            22,
            228,
            198,
            121,
            121,
            165,
            174,
        ];

        public static string? Render(string token)
        {
            if (token.Length is 0 or > DataCodewords - 2 || token.Any(character => character > 127))
            {
                return null;
            }

            var modules = new bool?[Size, Size];
            DrawFunctionPatterns(modules);
            DrawData(modules, Encode(Encoding.ASCII.GetBytes(token)));

            var svg = new StringBuilder(
                "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 41 41\" shape-rendering=\"crispEdges\">"
            );
            svg.Append("<path fill=\"white\" d=\"M0,0h41v41H0z\"/><path d=\"");
            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    if (modules[x, y] == true)
                    {
                        svg.Append(CultureInfo.InvariantCulture, $"M{x + QuietZone},{y + QuietZone}h1v1h-1z");
                    }
                }
            }

            svg.Append("\"/></svg>");
            return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg.ToString()));
        }

        private static byte[] Encode(byte[] payload)
        {
            var codewords = new byte[DataCodewords + ErrorCorrectionPolynomial.Length];
            // Byte mode (0100), 8-bit length, payload, then the four zero terminator bits.
            codewords[0] = (byte)(0x40 | (payload.Length >> 4));
            codewords[1] = (byte)(payload.Length << 4);
            for (var i = 0; i < payload.Length; i++)
            {
                codewords[i + 1] |= (byte)(payload[i] >> 4);
                codewords[i + 2] = (byte)(payload[i] << 4);
            }

            for (var i = payload.Length + 2; i < DataCodewords; i++)
            {
                codewords[i] = (byte)(((i - payload.Length) & 1) == 0 ? 0xEC : 0x11);
            }

            // Version 4-L has one Reed–Solomon block. Divide by the degree-20 generator and append the remainder.
            var remainder = codewords.ToArray();
            for (var i = 0; i < DataCodewords; i++)
            {
                for (var j = 0; j < ErrorCorrectionPolynomial.Length; j++)
                {
                    remainder[i + j + 1] ^= Multiply(remainder[i], ErrorCorrectionPolynomial[j]);
                }
            }

            remainder.AsSpan(DataCodewords).CopyTo(codewords.AsSpan(DataCodewords));
            return codewords;
        }

        private static byte Multiply(int left, int right)
        {
            var product = 0;
            while (right != 0)
            {
                if ((right & 1) != 0)
                {
                    product ^= left;
                }

                left <<= 1;
                if ((left & 0x100) != 0)
                {
                    left ^= 0x11D; // QR's GF(256) primitive polynomial.
                }

                right >>= 1;
            }

            return (byte)product;
        }

        private static void DrawFunctionPatterns(bool?[,] modules)
        {
            DrawFinder(modules, 3, 3);
            DrawFinder(modules, Size - 4, 3);
            DrawFinder(modules, 3, Size - 4);
            for (var i = 8; i < Size - 8; i++)
            {
                modules[6, i] = modules[i, 6] = (i & 1) == 0;
            }

            // The other three alignment centers overlap the finder patterns.
            for (var y = -2; y <= 2; y++)
            {
                for (var x = -2; x <= 2; x++)
                {
                    modules[26 + x, 26 + y] = Math.Max(Math.Abs(x), Math.Abs(y)) != 1;
                }
            }

            for (var i = 0; i <= 5; i++)
            {
                modules[8, i] = HasBit(FormatBits, i);
            }

            modules[8, 7] = HasBit(FormatBits, 6);
            modules[8, 8] = HasBit(FormatBits, 7);
            modules[7, 8] = HasBit(FormatBits, 8);
            for (var i = 9; i < 15; i++)
            {
                modules[14 - i, 8] = HasBit(FormatBits, i);
            }

            for (var i = 0; i < 8; i++)
            {
                modules[Size - 1 - i, 8] = HasBit(FormatBits, i);
            }

            for (var i = 8; i < 15; i++)
            {
                modules[8, Size - 15 + i] = HasBit(FormatBits, i);
            }

            modules[8, Size - 8] = true;
        }

        private static void DrawFinder(bool?[,] modules, int centerX, int centerY)
        {
            for (var y = Math.Max(0, centerY - 4); y <= Math.Min(Size - 1, centerY + 4); y++)
            {
                for (var x = Math.Max(0, centerX - 4); x <= Math.Min(Size - 1, centerX + 4); x++)
                {
                    var distance = Math.Max(Math.Abs(x - centerX), Math.Abs(y - centerY));
                    modules[x, y] = distance is not (2 or 4);
                }
            }
        }

        private static void DrawData(bool?[,] modules, byte[] codewords)
        {
            var bit = 0;
            var upward = true;
            for (var right = Size - 1; right > 0; right -= 2)
            {
                if (right == 6)
                {
                    right--; // Column 6 is the vertical timing pattern.
                }

                for (var row = 0; row < Size; row++)
                {
                    var y = upward ? Size - 1 - row : row;
                    for (var x = right; x >= right - 1; x--)
                    {
                        if (modules[x, y].HasValue)
                        {
                            continue;
                        }

                        var dark = bit < codewords.Length * 8 && HasBit(codewords[bit / 8], 7 - bit % 8);
                        modules[x, y] = dark ^ (((x + y) & 1) == 0); // Mask 0, applied only to data and remainder bits.
                        bit++;
                    }
                }

                upward = !upward;
            }
        }

        private static bool HasBit(int value, int position) => ((value >> position) & 1) != 0;
    }
}
