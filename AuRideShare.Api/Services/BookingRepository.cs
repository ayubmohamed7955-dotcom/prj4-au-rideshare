using AuRideShare.Api.Models;
using AuRideShare.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AuRideShare.Api.Services;

public interface IBookingRepository
{
    IEnumerable<Booking> HentAlle();
    Booking? HentPaaId(int id);
    bool HarAktivBooking(int turId, int passagerId);
    Booking Opret(Booking booking);

    /// Afviser bookingen, men kun hvis den stadig afventer. Returnerer false, hvis den allerede er behandlet.
    bool Afvis(int bookingId);

    /// Reserverer en plads på turen og accepterer bookingen i én transaktion.
    /// Returnerer false, hvis der ikke er en ledig plads, eller bookingen ikke længere afventer.
    bool Accepter(int bookingId, int turId);
}

public class EfBookingRepository : IBookingRepository
{
    private readonly RideShareDbContext _db;

    public EfBookingRepository(RideShareDbContext db) => _db = db;

    public IEnumerable<Booking> HentAlle() => _db.Bookinger.AsNoTracking().ToList();

    public Booking? HentPaaId(int id) => _db.Bookinger.Find(id);
    
    public bool HarAktivBooking(int turId, int passagerId) =>
    _db.Bookinger.Any(b => b.TurId == turId
        && b.PassagerId == passagerId
        && b.Status != BookingStatus.Afvist);

    public Booking Opret(Booking booking)
    {
        _db.Bookinger.Add(booking);
        _db.SaveChanges();
        return booking;
    }

    public bool Afvis(int bookingId)
    {
        // Ét betinget SQL-kald: Bookingen afvises kun, hvis den stadig afventer.
        // Så kan en samtidig accept ikke blive overskrevet til Afvist, mens pladsen er trukket fra.
        return _db.Bookinger
            .Where(b => b.Id == bookingId && b.Status == BookingStatus.Afventer)
            .ExecuteUpdate(s => s.SetProperty(b => b.Status, BookingStatus.Afvist)) == 1;
    }

    public bool Accepter(int bookingId, int turId)
    {
        // Begge ændringer gemmes i én transaktion: enten lykkes begge, eller ingen af dem.
        using var transaktion = _db.Database.BeginTransaction();

        // Træk en plads fra i ét SQL-kald, men kun hvis der stadig er en ledig.
        // Databasen tjekker og opdaterer samtidig, så to samtidige kald ikke kan tage den samme plads.
        var pladsReserveret = _db.Ture
            .Where(t => t.Id == turId && t.AntalLedigeSaeder > 0)
            .ExecuteUpdate(s => s.SetProperty(t => t.AntalLedigeSaeder, t => t.AntalLedigeSaeder - 1)) == 1;
        if (!pladsReserveret)
        {
            transaktion.Rollback();
            return false;
        }

        // Accepter kun, hvis bookingen stadig afventer. Ellers rulles pladsen tilbage.
        var accepteret = _db.Bookinger
            .Where(b => b.Id == bookingId && b.Status == BookingStatus.Afventer)
            .ExecuteUpdate(s => s.SetProperty(b => b.Status, BookingStatus.Accepteret)) == 1;
        if (!accepteret)
        {
            transaktion.Rollback();
            return false;
        }

        transaktion.Commit();
        return true;
    }
}
