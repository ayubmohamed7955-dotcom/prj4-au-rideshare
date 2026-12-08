using AuRideShare.Api.Data;
using AuRideShare.Api.Models;
using AuRideShare.Api.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AuRideShare.IntegrationTests;

/// Tester EfBookingRepository.Accepter og Afvis direkte mod databasen:
/// pladsen og bookingens status gemmes enten begge, eller ingen af dem,
/// og en behandlet booking kan ikke ændres igen.
public class TransaktionTests : ApiTestBase
{
    private (int TurId, int BookingId) OpretTurOgBooking(int pladser, BookingStatus status)
    {
        var a = OpretBekraeftetBruger("A", "a@post.au.dk", chauffoer: true);
        var b = OpretBekraeftetBruger("B", "b@post.au.dk");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RideShareDbContext>();

        var tur = new Tur { ChauffoerId = a.Id, StartLokation = "Skødstrup", SlutLokation = "Katrinebjerg",
                            AfgangsTidspunkt = DateTime.UtcNow.AddDays(1), AntalLedigeSaeder = pladser };
        db.Ture.Add(tur);
        db.SaveChanges();
        var booking = new Booking { TurId = tur.Id, PassagerId = b.Id, Status = status };
        db.Bookinger.Add(booking);
        db.SaveChanges();
        return (tur.Id, booking.Id);
    }

    private bool Accepter(int bookingId, int turId)
    {
        using var scope = Factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        return repository.Accepter(bookingId, turId);
    }

    [Fact]
    public void Accepter_MedLedigPlads_GemmerBaadePladsOgStatus()
    {
        var (turId, bookingId) = OpretTurOgBooking(pladser: 2, BookingStatus.Afventer);

        Assert.True(Accepter(bookingId, turId));

        Assert.Equal(1, FraDatabasen(db => db.Ture.Single(t => t.Id == turId).AntalLedigeSaeder));
        Assert.Equal(BookingStatus.Accepteret, FraDatabasen(db => db.Bookinger.Single(b => b.Id == bookingId).Status));
    }

    [Fact]
    public void Accepter_AfBookingDerIkkeAfventer_RullerPladsenTilbage()
    {
        // Bookingen er allerede afvist, fx af et samtidigt kald. Pladsen må ikke forsvinde.
        var (turId, bookingId) = OpretTurOgBooking(pladser: 2, BookingStatus.Afvist);

        Assert.False(Accepter(bookingId, turId));

        Assert.Equal(2, FraDatabasen(db => db.Ture.Single(t => t.Id == turId).AntalLedigeSaeder));
        Assert.Equal(BookingStatus.Afvist, FraDatabasen(db => db.Bookinger.Single(b => b.Id == bookingId).Status));
    }

    [Fact]
    public void Accepter_UdenLedigPlads_AendrerIngenting()
    {
        var (turId, bookingId) = OpretTurOgBooking(pladser: 0, BookingStatus.Afventer);

        Assert.False(Accepter(bookingId, turId));

        Assert.Equal(0, FraDatabasen(db => db.Ture.Single(t => t.Id == turId).AntalLedigeSaeder));
        Assert.Equal(BookingStatus.Afventer, FraDatabasen(db => db.Bookinger.Single(b => b.Id == bookingId).Status));
    }

    [Fact]
    public void Afvis_AfBookingDerErAccepteret_AendrerIngenting()
    {
        // Chaufføren har accepteret, og et samtidigt afvis-kald kommer bagefter.
        // Bookingen må ikke blive Afvist, for så ville pladsen være taget uden en accepteret passager.
        var (turId, bookingId) = OpretTurOgBooking(pladser: 0, BookingStatus.Accepteret);

        using var scope = Factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        Assert.False(repository.Afvis(bookingId));

        Assert.Equal(BookingStatus.Accepteret, FraDatabasen(db => db.Bookinger.Single(b => b.Id == bookingId).Status));
    }
}
