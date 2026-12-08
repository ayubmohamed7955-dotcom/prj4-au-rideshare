using System.Net;
using System.Net.Http.Json;
using AuRideShare.Api.Models;

namespace AuRideShare.IntegrationTests;

/// UC2, UC3 og UC5 over HTTP med rigtige repositories og en database.
public class TurOgBookingTests : ApiTestBase
{
    [Fact]
    public async Task Chauffoer_OpretterTur_OgTurenKanHentes() // UC2, F.1
    {
        var a = OpretBekraeftetBruger("A", "a@post.au.dk", chauffoer: true);
        var klientA = await LogIndSom("a@post.au.dk");

        var oprettet = await klientA.PostAsJsonAsync("/api/ture", NyTur(a.Id, pladser: 3));
        Assert.Equal(HttpStatusCode.Created, oprettet.StatusCode);

        var ture = await Klient.GetFromJsonAsync<List<TurSvar>>("/api/ture");
        var tur = Assert.Single(ture!);
        Assert.Equal(a.Id, tur.ChauffoerId);
        Assert.Equal(3, tur.AntalLedigeSaeder);
    }

    [Fact]
    public async Task BrugerDerIkkeErChauffoer_KanIkkeOpretteTur() // UC2 undtagelse 3a
    {
        var b = OpretBekraeftetBruger("B", "b@post.au.dk");
        var klientB = await LogIndSom("b@post.au.dk");

        var svar = await klientB.PostAsJsonAsync("/api/ture", NyTur(b.Id));

        Assert.Equal(HttpStatusCode.BadRequest, svar.StatusCode);
        Assert.Equal(0, FraDatabasen(db => db.Ture.Count()));
    }

    [Fact]
    public async Task Booking_FraAfventerTilAccepteret_OgFuldTurAfvises() // UC3, UC5, R.1, R.3, F.10
    {
        var a = OpretBekraeftetBruger("A", "a@post.au.dk", chauffoer: true);
        var b = OpretBekraeftetBruger("B", "b@post.au.dk");
        var c = OpretBekraeftetBruger("C", "c@post.au.dk");
        var klientA = await LogIndSom("a@post.au.dk");
        var klientB = await LogIndSom("b@post.au.dk");
        var klientC = await LogIndSom("c@post.au.dk");
        var tur = await (await klientA.PostAsJsonAsync("/api/ture", NyTur(a.Id, pladser: 1)))
            .Content.ReadFromJsonAsync<TurSvar>();

        // B anmoder om en plads: bookingen afventer.
        var booket = await klientB.PostAsJsonAsync("/api/bookings", new { turId = tur!.Id, passagerId = b.Id });
        Assert.Equal(HttpStatusCode.Created, booket.StatusCode);
        var booking = await booket.Content.ReadFromJsonAsync<BookingSvar>();
        Assert.Equal(BookingStatus.Afventer, booking!.Status);

        // Samme tur igen afvises (R.3).
        var igen = await klientB.PostAsJsonAsync("/api/bookings", new { turId = tur.Id, passagerId = b.Id });
        Assert.Equal(HttpStatusCode.BadRequest, igen.StatusCode);

        // A accepterer: bookingen er accepteret, og pladsen er trukket fra i databasen.
        var accepteret = await klientA.PatchAsync($"/api/bookings/{booking.Id}/accepter", null);
        Assert.Equal(HttpStatusCode.NoContent, accepteret.StatusCode);
        Assert.Equal(BookingStatus.Accepteret, FraDatabasen(db => db.Bookinger.Single(x => x.Id == booking.Id).Status));
        Assert.Equal(0, FraDatabasen(db => db.Ture.Single(x => x.Id == tur.Id).AntalLedigeSaeder));

        // C kan ikke booke den fulde tur.
        var fuld = await klientC.PostAsJsonAsync("/api/bookings", new { turId = tur.Id, passagerId = c.Id });
        Assert.Equal(HttpStatusCode.BadRequest, fuld.StatusCode);

        // B ser sin booking som accepteret under Bookinger (F.10).
        var bsBookinger = await klientB.GetFromJsonAsync<List<BookingSvar>>("/api/bookings");
        Assert.Equal(BookingStatus.Accepteret, Assert.Single(bsBookinger!).Status);
    }

    [Fact]
    public async Task ToAnmodningerOmSidstePlads_KunDenFoersteAccepteres() // UC5 undtagelse 2, R.1
    {
        var a = OpretBekraeftetBruger("A", "a@post.au.dk", chauffoer: true);
        var b = OpretBekraeftetBruger("B", "b@post.au.dk");
        var c = OpretBekraeftetBruger("C", "c@post.au.dk");
        var klientA = await LogIndSom("a@post.au.dk");
        var klientB = await LogIndSom("b@post.au.dk");
        var klientC = await LogIndSom("c@post.au.dk");
        var tur = await (await klientA.PostAsJsonAsync("/api/ture", NyTur(a.Id, pladser: 1)))
            .Content.ReadFromJsonAsync<TurSvar>();
        var bookingB = await (await klientB.PostAsJsonAsync("/api/bookings", new { turId = tur!.Id, passagerId = b.Id }))
            .Content.ReadFromJsonAsync<BookingSvar>();
        var bookingC = await (await klientC.PostAsJsonAsync("/api/bookings", new { turId = tur.Id, passagerId = c.Id }))
            .Content.ReadFromJsonAsync<BookingSvar>();

        var foerste = await klientA.PatchAsync($"/api/bookings/{bookingB!.Id}/accepter", null);
        var anden = await klientA.PatchAsync($"/api/bookings/{bookingC!.Id}/accepter", null);

        Assert.Equal(HttpStatusCode.NoContent, foerste.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, anden.StatusCode);
        Assert.Equal(BookingStatus.Afventer, FraDatabasen(db => db.Bookinger.Single(x => x.Id == bookingC.Id).Status));
        Assert.Equal(0, FraDatabasen(db => db.Ture.Single(x => x.Id == tur.Id).AntalLedigeSaeder));
    }

    [Fact]
    public async Task AndenEndTurensChauffoer_KanIkkeAcceptere() // SE.2
    {
        var a = OpretBekraeftetBruger("A", "a@post.au.dk", chauffoer: true);
        var b = OpretBekraeftetBruger("B", "b@post.au.dk");
        var klientA = await LogIndSom("a@post.au.dk");
        var klientB = await LogIndSom("b@post.au.dk");
        var tur = await (await klientA.PostAsJsonAsync("/api/ture", NyTur(a.Id)))
            .Content.ReadFromJsonAsync<TurSvar>();
        var booking = await (await klientB.PostAsJsonAsync("/api/bookings", new { turId = tur!.Id, passagerId = b.Id }))
            .Content.ReadFromJsonAsync<BookingSvar>();

        var svar = await klientB.PatchAsync($"/api/bookings/{booking!.Id}/accepter", null);

        Assert.Equal(HttpStatusCode.Forbidden, svar.StatusCode);
        Assert.Equal(1, FraDatabasen(db => db.Ture.Single(x => x.Id == tur.Id).AntalLedigeSaeder));
    }
}
