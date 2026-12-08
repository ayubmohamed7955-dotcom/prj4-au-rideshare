using AuRideShare.Api.Controllers;
using AuRideShare.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace AuRideShare.Tests;

public class BookingControllerTests
{
    private const int Chauffoer = 1;
    private const int Passager = 2;
    private const int AndenPassager = 3;

    private readonly FakeBrugerRepository _brugere = new();
    private readonly FakeTurRepository _ture = new();
    private readonly FakeBookingRepository _bookinger;

    public BookingControllerTests()
    {
        _bookinger = new FakeBookingRepository(_ture);
        _brugere.Opret(new Bruger { Navn = "Chauffør", Email = "c@post.au.dk", ErChauffoer = true });
        _brugere.Opret(new Bruger { Navn = "Passager", Email = "p@post.au.dk" });
        _brugere.Opret(new Bruger { Navn = "Anden", Email = "a@post.au.dk" });
    }

    private BookingController Controller(int brugerId) =>
        new BookingController(_bookinger, _ture, _brugere).SomBruger(brugerId);

    private Tur OpretTur(int ledigeSaeder) =>
        _ture.Opret(new Tur { ChauffoerId = Chauffoer, StartLokation = "Skødstrup", SlutLokation = "Katrinebjerg",
                              AfgangsTidspunkt = DateTime.UtcNow.AddDays(1), AntalLedigeSaeder = ledigeSaeder });

    private Booking OpretBooking(int turId, int passagerId, BookingStatus status = BookingStatus.Afventer) =>
        _bookinger.Opret(new Booking { TurId = turId, PassagerId = passagerId, Status = status });

    // ---------- Book tur (UC3) ----------

    [Fact]
    public void BookTur_LedigTur_OpretterBookingSomAfventer()
    {
        var tur = OpretTur(ledigeSaeder: 2);

        var svar = Controller(Passager).BookTur(new OpretBookingRequest { TurId = tur.Id, PassagerId = Passager });

        var oprettet = Assert.IsType<CreatedAtActionResult>(svar.Result);
        var booking = Assert.IsType<Booking>(oprettet.Value);
        Assert.Equal(BookingStatus.Afventer, booking.Status);
        Assert.Equal(2, tur.AntalLedigeSaeder); // pladsen trækkes først fra ved accept
    }

    [Fact]
    public void BookTur_FuldTur_Afvises()
    {
        var tur = OpretTur(ledigeSaeder: 0);

        var svar = Controller(Passager).BookTur(new OpretBookingRequest { TurId = tur.Id, PassagerId = Passager });

        Assert.IsType<BadRequestObjectResult>(svar.Result);
        Assert.Empty(_bookinger.Bookinger);
    }

    [Fact]
    public void BookTur_EgenTur_Afvises()
    {
        var tur = OpretTur(ledigeSaeder: 2);

        var svar = Controller(Chauffoer).BookTur(new OpretBookingRequest { TurId = tur.Id, PassagerId = Chauffoer });

        Assert.IsType<BadRequestObjectResult>(svar.Result);
    }

    [Fact]
    public void BookTur_SammeTurIgen_AfvisesSomDobbeltbooking() // R.3
    {
        var tur = OpretTur(ledigeSaeder: 2);
        OpretBooking(tur.Id, Passager);

        var svar = Controller(Passager).BookTur(new OpretBookingRequest { TurId = tur.Id, PassagerId = Passager });

        Assert.IsType<BadRequestObjectResult>(svar.Result);
        Assert.Single(_bookinger.Bookinger);
    }

    [Fact]
    public void BookTur_EfterAfvisning_KanBookeIgen()
    {
        var tur = OpretTur(ledigeSaeder: 2);
        OpretBooking(tur.Id, Passager, BookingStatus.Afvist);

        var svar = Controller(Passager).BookTur(new OpretBookingRequest { TurId = tur.Id, PassagerId = Passager });

        Assert.IsType<CreatedAtActionResult>(svar.Result);
    }

    [Fact]
    public void BookTur_PaaEnAndenBrugersVegne_Forbydes() // SE.2
    {
        var tur = OpretTur(ledigeSaeder: 2);

        var svar = Controller(AndenPassager).BookTur(new OpretBookingRequest { TurId = tur.Id, PassagerId = Passager });

        Assert.IsType<ForbidResult>(svar.Result);
        Assert.Empty(_bookinger.Bookinger);
    }

    [Fact]
    public void BookTur_TurFindesIkke_Afvises()
    {
        var svar = Controller(Passager).BookTur(new OpretBookingRequest { TurId = 99, PassagerId = Passager });

        Assert.IsType<BadRequestObjectResult>(svar.Result);
    }

    // ---------- Accepter og afvis (UC5) ----------

    [Fact]
    public void Accepter_LedigPlads_AccepteresOgPladsTraekkesFra() // R.1
    {
        var tur = OpretTur(ledigeSaeder: 1);
        var booking = OpretBooking(tur.Id, Passager);

        var svar = Controller(Chauffoer).AccepterBooking(booking.Id);

        Assert.IsType<NoContentResult>(svar);
        Assert.Equal(BookingStatus.Accepteret, booking.Status);
        Assert.Equal(0, tur.AntalLedigeSaeder);
    }

    [Fact]
    public void Accepter_SidstePladsErTaget_AfvisesOgForbliverAfventer() // R.1
    {
        var tur = OpretTur(ledigeSaeder: 1);
        var foerste = OpretBooking(tur.Id, Passager);
        var anden = OpretBooking(tur.Id, AndenPassager);
        Controller(Chauffoer).AccepterBooking(foerste.Id);

        var svar = Controller(Chauffoer).AccepterBooking(anden.Id);

        Assert.IsType<BadRequestObjectResult>(svar);
        Assert.Equal(BookingStatus.Afventer, anden.Status);
        Assert.Equal(0, tur.AntalLedigeSaeder);
    }

    [Fact]
    public void Accepter_IkkeTurensChauffoer_Forbydes() // SE.2
    {
        var tur = OpretTur(ledigeSaeder: 1);
        var booking = OpretBooking(tur.Id, Passager);

        var svar = Controller(Passager).AccepterBooking(booking.Id);

        Assert.IsType<ForbidResult>(svar);
        Assert.Equal(BookingStatus.Afventer, booking.Status);
        Assert.Equal(1, tur.AntalLedigeSaeder);
    }

    [Fact]
    public void Accepter_AlleredeBehandlet_Afvises()
    {
        var tur = OpretTur(ledigeSaeder: 2);
        var booking = OpretBooking(tur.Id, Passager, BookingStatus.Afvist);

        var svar = Controller(Chauffoer).AccepterBooking(booking.Id);

        Assert.IsType<BadRequestObjectResult>(svar);
        Assert.Equal(BookingStatus.Afvist, booking.Status);
        Assert.Equal(2, tur.AntalLedigeSaeder);
    }

    [Fact]
    public void Accepter_BookingFindesIkke_GiverNotFound()
    {
        var svar = Controller(Chauffoer).AccepterBooking(99);

        Assert.IsType<NotFoundResult>(svar);
    }

    [Fact]
    public void Afvis_SaetterStatusAfvistOgRoererIkkePladser()
    {
        var tur = OpretTur(ledigeSaeder: 1);
        var booking = OpretBooking(tur.Id, Passager);

        var svar = Controller(Chauffoer).AfvisBooking(booking.Id);

        Assert.IsType<NoContentResult>(svar);
        Assert.Equal(BookingStatus.Afvist, booking.Status);
        Assert.Equal(1, tur.AntalLedigeSaeder);
    }

    [Fact]
    public void Afvis_IkkeTurensChauffoer_Forbydes() // SE.2
    {
        var tur = OpretTur(ledigeSaeder: 1);
        var booking = OpretBooking(tur.Id, Passager);

        var svar = Controller(AndenPassager).AfvisBooking(booking.Id);

        Assert.IsType<ForbidResult>(svar);
        Assert.Equal(BookingStatus.Afventer, booking.Status);
    }

    // ---------- Vis bookinger (F.10) ----------

    [Fact]
    public void HentAlle_ViserKunEgneBookingerOgBookingerPaaEgneTure()
    {
        var chauffoerensTur = OpretTur(ledigeSaeder: 3);
        var andenTur = _ture.Opret(new Tur { ChauffoerId = AndenPassager, StartLokation = "A", SlutLokation = "B",
                                              AfgangsTidspunkt = DateTime.UtcNow.AddDays(1), AntalLedigeSaeder = 3 });
        var passagerensBooking = OpretBooking(chauffoerensTur.Id, Passager);
        var fremmedBooking = OpretBooking(andenTur.Id, Chauffoer);

        var passagerSvar = Controller(Passager).HentAlle();
        var passagerensListe = Assert.IsAssignableFrom<IEnumerable<Booking>>(Assert.IsType<OkObjectResult>(passagerSvar.Result).Value);
        Assert.Equal(new[] { passagerensBooking.Id }, passagerensListe.Select(b => b.Id).ToArray());

        var tredjeSvar = Controller(AndenPassager).HentAlle();
        var tredjesListe = Assert.IsAssignableFrom<IEnumerable<Booking>>(Assert.IsType<OkObjectResult>(tredjeSvar.Result).Value);
        Assert.Equal(new[] { fremmedBooking.Id }, tredjesListe.Select(b => b.Id).ToArray());
    }
}
