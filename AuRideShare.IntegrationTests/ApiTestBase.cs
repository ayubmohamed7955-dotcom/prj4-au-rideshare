using System.Net.Http.Headers;
using System.Net.Http.Json;
using AuRideShare.Api.Data;
using AuRideShare.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace AuRideShare.IntegrationTests;

public record BrugerSvar(int Id, string Navn, string Email, bool ErChauffoer, bool EmailConfirmed);
public record LoginSvar(string Token, BrugerSvar User);
public record TurSvar(int Id, int ChauffoerId, string StartLokation, string SlutLokation, int AntalLedigeSaeder);
public record BookingSvar(int Id, int TurId, int PassagerId, BookingStatus Status);

/// Hver test får sin egen backend og sin egen tomme database.
public abstract class ApiTestBase : IDisposable
{
    protected const string Password = "hemmelig123";

    protected readonly ApiFactory Factory = new();
    protected readonly HttpClient Klient;

    protected ApiTestBase() => Klient = Factory.CreateClient();

    /// Lægger en bekræftet bruger direkte i databasen, så testen ikke skal igennem mailflowet.
    protected Bruger OpretBekraeftetBruger(string navn, string email, bool chauffoer = false)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RideShareDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Bruger>>();

        var bruger = new Bruger { Navn = navn, Email = email, ErChauffoer = chauffoer, EmailConfirmed = true };
        bruger.PasswordHash = hasher.HashPassword(bruger, Password);
        db.Brugere.Add(bruger);
        db.SaveChanges();
        return bruger;
    }

    /// Logger ind via API'et og returnerer en klient, der sender tokenet i hvert kald.
    protected async Task<HttpClient> LogIndSom(string email)
    {
        var svar = await Klient.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        svar.EnsureSuccessStatusCode();
        var login = await svar.Content.ReadFromJsonAsync<LoginSvar>();

        var klient = Factory.CreateClient();
        klient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return klient;
    }

    /// Læser direkte i databasen, fx for at se, om en ændring faktisk er gemt.
    protected T FraDatabasen<T>(Func<RideShareDbContext, T> forespoergsel)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RideShareDbContext>();
        return forespoergsel(db);
    }

    protected static object NyTur(int chauffoerId, int pladser = 1) => new
    {
        chauffoerId,
        startLokation = "Skødstrup",
        slutLokation = "Katrinebjerg",
        afgangsTidspunkt = DateTime.UtcNow.AddDays(1),
        antalLedigeSaeder = pladser
    };

    public void Dispose()
    {
        Klient.Dispose();
        Factory.Dispose();
        GC.SuppressFinalize(this);
    }
}
