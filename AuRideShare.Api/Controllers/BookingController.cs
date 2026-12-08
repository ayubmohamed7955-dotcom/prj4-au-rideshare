using AuRideShare.Api.Models;
using AuRideShare.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace AuRideShare.Api.Controllers;

[ApiController]
[Route("api/bookings")]
public class BookingController : ControllerBase
{
    private readonly IBookingRepository _bookingRepository;
    private readonly ITurRepository _turRepository;
    private readonly IBrugerRepository _brugerRepository;

    public BookingController(
        IBookingRepository bookingRepository,
        ITurRepository turRepository,
        IBrugerRepository brugerRepository)
    {
        _bookingRepository = bookingRepository;
        _turRepository = turRepository;
        _brugerRepository = brugerRepository;
    }

    [HttpGet]
    [Authorize]
    public ActionResult<IEnumerable<Booking>> HentAlle()
    {
        var brugerId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var mine = _bookingRepository.HentAlle().Where(b =>
            b.PassagerId == brugerId ||
            _turRepository.HentPaaId(b.TurId)?.ChauffoerId == brugerId);
        return Ok(mine);
    }

    [HttpPost]
    [Authorize]
    public ActionResult<Booking> BookTur(OpretBookingRequest request)
    {
        var brugerId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (brugerId != request.PassagerId) return Forbid();
        if (_brugerRepository.HentPaaId(request.PassagerId) is null)
        {
            return BadRequest("Passageren findes ikke.");
        }

        var tur = _turRepository.HentPaaId(request.TurId);
        if (tur is null) return BadRequest("Turen findes ikke.");
        if (tur.AntalLedigeSaeder <= 0) return BadRequest("Der er ikke flere ledige sæder på denne tur.");
        if (tur.ChauffoerId == request.PassagerId) return BadRequest("Du kan ikke booke din egen tur.");
        if (_bookingRepository.HarAktivBooking(request.TurId, request.PassagerId))
        {
            return BadRequest("Du har allerede booket denne tur.");
        }

        var booking = new Booking
        {
            TurId = request.TurId,
            PassagerId = request.PassagerId,
            Status = BookingStatus.Afventer
        };

        var oprettetBooking = _bookingRepository.Opret(booking);

        return CreatedAtAction(nameof(HentAlle), oprettetBooking);
    }

    [HttpPatch("{id}/accepter")]
    [Authorize]
    public IActionResult AccepterBooking(int id)
    {
        var booking = _bookingRepository.HentPaaId(id);
        if (booking is null) return NotFound();
        if (!ErTurensChauffoer(booking.TurId)) return Forbid();
        if (booking.Status != BookingStatus.Afventer)
        {
            return BadRequest("Bookingen er allerede behandlet.");
        }

        // Pladsen reserveres og bookingen accepteres i én transaktion (R.1).
        var accepteret = _bookingRepository.Accepter(id, booking.TurId);
        if (!accepteret) return BadRequest("Der er ikke flere ledige sæder på turen.");

        return NoContent();
    }

    [HttpPatch("{id}/afvis")]
    [Authorize]
    public IActionResult AfvisBooking(int id)
    {
        var booking = _bookingRepository.HentPaaId(id);
        if (booking is null) return NotFound();
        if (!ErTurensChauffoer(booking.TurId)) return Forbid();
        if (booking.Status != BookingStatus.Afventer)
        {
            return BadRequest("Bookingen er allerede behandlet.");
        }

        // Afvisningen er betinget af, at bookingen stadig afventer (se Afvis i BookingRepository).
        var afvist = _bookingRepository.Afvis(id);
        if (!afvist) return BadRequest("Bookingen er allerede behandlet.");

        return NoContent();
    }

    private bool ErTurensChauffoer(int turId)
    {
        var tur = _turRepository.HentPaaId(turId);
        var brugerId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return tur is not null && tur.ChauffoerId == brugerId;
    }
}
