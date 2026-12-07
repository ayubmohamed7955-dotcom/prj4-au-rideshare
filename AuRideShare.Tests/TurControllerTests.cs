using AuRideShare.Api.Controllers;
using AuRideShare.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace AuRideShare.Tests;

public class TurControllerTests
{
    private readonly FakeBrugerRepository _brugere = new();
    private readonly FakeTurRepository _ture = new();

    private TurController Controller(int brugerId) => new TurController(_ture, _brugere).SomBruger(brugerId);

    private static OpretTurRequest Anmodning(int chauffoerId, int saeder = 3) => new()
    {
        ChauffoerId = chauffoerId,
        StartLokation = "Skødstrup",
        SlutLokation = "Katrinebjerg",
        AfgangsTidspunkt = DateTime.UtcNow.AddDays(1),
        AntalLedigeSaeder = saeder
    };

    [Fact]
    public void OpretTur_Chauffoer_OpretterTur() // F.1, UC2
    {
        var chauffoer = _brugere.Opret(new Bruger { Navn = "C", Email = "c@post.au.dk", ErChauffoer = true });

        var svar = Controller(chauffoer.Id).OpretTur(Anmodning(chauffoer.Id));

        Assert.IsType<CreatedAtActionResult>(svar.Result);
        Assert.Single(_ture.Ture);
    }

    [Fact]
    public void OpretTur_IkkeChauffoer_Afvises() // UC2, F.9
    {
        var passager = _brugere.Opret(new Bruger { Navn = "P", Email = "p@post.au.dk" });

        var svar = Controller(passager.Id).OpretTur(Anmodning(passager.Id));

        Assert.IsType<BadRequestObjectResult>(svar.Result);
        Assert.Empty(_ture.Ture);
    }

    [Fact]
    public void OpretTur_NulLedigePladser_Afvises()
    {
        var chauffoer = _brugere.Opret(new Bruger { Navn = "C", Email = "c@post.au.dk", ErChauffoer = true });

        var svar = Controller(chauffoer.Id).OpretTur(Anmodning(chauffoer.Id, saeder: 0));

        Assert.IsType<BadRequestObjectResult>(svar.Result);
    }

    [Theory]
    [InlineData("", "Katrinebjerg")]
    [InlineData("Skødstrup", "")]
    [InlineData("  ", "  ")]
    public void OpretTur_UdenStartEllerSlut_Afvises(string start, string slut) // UC2 undtagelse 3b
    {
        var chauffoer = _brugere.Opret(new Bruger { Navn = "C", Email = "c@post.au.dk", ErChauffoer = true });
        var anmodning = Anmodning(chauffoer.Id);
        anmodning.StartLokation = start;
        anmodning.SlutLokation = slut;

        var svar = Controller(chauffoer.Id).OpretTur(anmodning);

        Assert.IsType<BadRequestObjectResult>(svar.Result);
        Assert.Empty(_ture.Ture);
    }

    [Fact]
    public void OpretTur_PaaEnAndenBrugersVegne_Forbydes() // SE.2
    {
        var chauffoer = _brugere.Opret(new Bruger { Navn = "C", Email = "c@post.au.dk", ErChauffoer = true });
        var anden = _brugere.Opret(new Bruger { Navn = "A", Email = "a@post.au.dk" });

        var svar = Controller(anden.Id).OpretTur(Anmodning(chauffoer.Id));

        Assert.IsType<ForbidResult>(svar.Result);
        Assert.Empty(_ture.Ture);
    }
}
