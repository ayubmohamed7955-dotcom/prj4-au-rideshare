using AuRideShare.Api.Models;
using AuRideShare.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AuRideShare.Api.Services;

public interface ITurRepository
{
    IEnumerable<Tur> HentAlle();
    Tur? HentPaaId(int id);
    Tur Opret(Tur tur);
}

public class EfTurRepository : ITurRepository
{
    private readonly RideShareDbContext _db;

    public EfTurRepository(RideShareDbContext db) => _db = db;

    public IEnumerable<Tur> HentAlle() => _db.Ture.AsNoTracking().ToList();

    public Tur? HentPaaId(int id) => _db.Ture.Find(id);

    public Tur Opret(Tur tur)
    {
        _db.Ture.Add(tur);
        _db.SaveChanges();
        return tur;
    }
}
