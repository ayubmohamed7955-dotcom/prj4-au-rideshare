using System.Security.Claims;
using AuRideShare.Api.Models;
using AuRideShare.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AuRideShare.Tests;

// Test-dobbelter: repositories, der gemmer i lister i stedet for i databasen.

public class FakeBrugerRepository : IBrugerRepository
{
    public List<Bruger> Brugere { get; } = new();

    public IEnumerable<Bruger> HentAlle() => Brugere;
    public Bruger? HentPaaId(int id) => Brugere.FirstOrDefault(b => b.Id == id);
    public Bruger? HentPaaEmail(string email) => Brugere.FirstOrDefault(b => b.Email == email);

    public Bruger Opret(Bruger bruger)
    {
        bruger.Id = Brugere.Count + 1;
        Brugere.Add(bruger);
        return bruger;
    }

    public bool Opdater(Bruger bruger) => HentPaaId(bruger.Id) is not null;

    public bool GoerTilChauffoer(int id)
    {
        var bruger = HentPaaId(id);
        if (bruger is null) return false;
        bruger.ErChauffoer = true;
        return true;
    }
}

public class FakeTurRepository : ITurRepository
{
    public List<Tur> Ture { get; } = new();

    public IEnumerable<Tur> HentAlle() => Ture;
    public Tur? HentPaaId(int id) => Ture.FirstOrDefault(t => t.Id == id);

    public Tur Opret(Tur tur)
    {
        tur.Id = Ture.Count + 1;
        Ture.Add(tur);
        return tur;
    }

    public bool NedsaetLedigeSaeder(int turId)
    {
        var tur = HentPaaId(turId);
        if (tur is null || tur.AntalLedigeSaeder <= 0) return false;
        tur.AntalLedigeSaeder--;
        return true;
    }
}

public class FakeBookingRepository : IBookingRepository
{
    public List<Booking> Bookinger { get; } = new();

    public IEnumerable<Booking> HentAlle() => Bookinger;
    public Booking? HentPaaId(int id) => Bookinger.FirstOrDefault(b => b.Id == id);

    public bool HarAktivBooking(int turId, int passagerId) =>
        Bookinger.Any(b => b.TurId == turId && b.PassagerId == passagerId && b.Status != BookingStatus.Afvist);

    public Booking Opret(Booking booking)
    {
        booking.Id = Bookinger.Count + 1;
        Bookinger.Add(booking);
        return booking;
    }

    public bool OpdaterStatus(int id, BookingStatus nyStatus)
    {
        var booking = HentPaaId(id);
        if (booking is null) return false;
        booking.Status = nyStatus;
        return true;
    }
}

public class FakeEmailSender : IEmailSender
{
    public List<(string Modtager, string Link)> Sendt { get; } = new();
    public bool SkalFejle { get; set; }

    public Task SendEmailConfirmationAsync(string recipient, string confirmationUrl, CancellationToken cancellationToken = default)
    {
        if (SkalFejle) throw new HttpRequestException("Mailtjenesten svarer ikke.");
        Sendt.Add((recipient, confirmationUrl));
        return Task.CompletedTask;
    }
}

public static class TestHjaelper
{
    /// Logger brugeren med det givne id ind på controlleren, som JWT-middlewaren ellers ville gøre.
    public static T SomBruger<T>(this T controller, int brugerId) where T : ControllerBase
    {
        var identitet = new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, brugerId.ToString()) }, "Test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identitet) }
        };
        return controller;
    }
}
