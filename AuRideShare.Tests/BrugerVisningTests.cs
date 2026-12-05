using AuRideShare.Api.Controllers;
using AuRideShare.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AuRideShare.Tests;

// IT5.7: andre brugere må ikke kunne se e-mails.
public class BrugerVisningTests
{
    private readonly FakeBrugerRepository _brugere = new();

    private BrugerController Controller(int brugerId)
    {
        var konfiguration = new ConfigurationBuilder().Build();
        var controller = new BrugerController(_brugere, new PasswordHasher<Bruger>(), new FakeEmailSender(), konfiguration, NullLogger<BrugerController>.Instance);
        return controller.SomBruger(brugerId);
    }

    [Fact]
    public void HentAlle_ViserNavnOgChauffoerstatusMenIkkeEmails()
    {
        _brugere.Opret(new Bruger { Navn = "P", Email = "p@post.au.dk" });
        _brugere.Opret(new Bruger { Navn = "A", Email = "a@uni.au.dk", ErChauffoer = true });

        var svar = Controller(1).HentAlle();

        var ok = Assert.IsType<OkObjectResult>(svar.Result);
        var liste = Assert.IsAssignableFrom<IEnumerable<BrugerVisning>>(ok.Value).ToList();
        Assert.Equal(2, liste.Count);
        Assert.Contains(liste, b => b.Navn == "A" && b.ErChauffoer);
        Assert.DoesNotContain("au.dk", System.Text.Json.JsonSerializer.Serialize(ok.Value));
    }

    [Fact]
    public void HentPaaId_ViserIkkeEmail()
    {
        var anden = _brugere.Opret(new Bruger { Navn = "A", Email = "a@post.au.dk" });

        var svar = Controller(99).HentPaaId(anden.Id);

        var ok = Assert.IsType<OkObjectResult>(svar.Result);
        Assert.DoesNotContain("au.dk", System.Text.Json.JsonSerializer.Serialize(ok.Value));
    }
}