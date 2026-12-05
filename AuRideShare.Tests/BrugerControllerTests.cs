using AuRideShare.Api.Controllers;
using AuRideShare.Api.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AuRideShare.Tests;

public class BrugerControllerTests
{
    private readonly FakeBrugerRepository _brugere = new();
    private readonly FakeEmailSender _mail = new();
    private readonly PasswordHasher<Bruger> _hasher = new();

    private BrugerController Controller(int brugerId = 0)
    {
        var konfiguration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["FRONTEND_URL"] = "https://test.example" })
            .Build();
        var controller = new BrugerController(_brugere, _hasher, _mail, konfiguration, NullLogger<BrugerController>.Instance);
        return controller.SomBruger(brugerId);
    }

    private static OpretBrugerRequest Anmodning(string email, string password = "hemmelig123") =>
        new() { Navn = "Test Testesen", Email = email, Password = password };

    // ---------- Opret bruger (UC1, F.7, SE.1) ----------

    [Fact]
    public async Task OpretBruger_AuMail_OpretterUbekraeftetBrugerOgSenderMail()
    {
        var svar = await Controller().OpretBruger(Anmodning("Test@Post.AU.dk"), CancellationToken.None);

        Assert.IsType<CreatedAtActionResult>(svar.Result);
        var bruger = Assert.Single(_brugere.Brugere);
        Assert.Equal("test@post.au.dk", bruger.Email);
        Assert.False(bruger.EmailConfirmed);
        Assert.NotNull(bruger.EmailConfirmationTokenHash);
        var mail = Assert.Single(_mail.Sendt);
        Assert.Equal("test@post.au.dk", mail.Modtager);
        Assert.StartsWith("https://test.example/confirm-email?userId=", mail.Link);
    }

    [Fact]
    public async Task OpretBruger_PasswordGemmesIkkeIKlartekst() // SE.1
    {
        await Controller().OpretBruger(Anmodning("test@uni.au.dk", "hemmelig123"), CancellationToken.None);

        var bruger = Assert.Single(_brugere.Brugere);
        Assert.NotEqual("hemmelig123", bruger.PasswordHash);
        Assert.DoesNotContain("hemmelig123", bruger.PasswordHash);
        Assert.Equal(PasswordVerificationResult.Success, _hasher.VerifyHashedPassword(bruger, bruger.PasswordHash, "hemmelig123"));
    }

    [Theory]
    [InlineData("test@gmail.com")]
    [InlineData("test@au.dk")]
    [InlineData("ikke-en-mail")]
    public async Task OpretBruger_IkkeAuMail_Afvises(string email) // F.7
    {
        var svar = await Controller().OpretBruger(Anmodning(email), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(svar.Result);
        Assert.Empty(_brugere.Brugere);
        Assert.Empty(_mail.Sendt);
    }

    [Fact]
    public async Task OpretBruger_MailFindesAllerede_GiverConflict()
    {
        _brugere.Opret(new Bruger { Navn = "Findes", Email = "test@post.au.dk" });

        var svar = await Controller().OpretBruger(Anmodning("test@post.au.dk"), CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(svar.Result);
        Assert.Single(_brugere.Brugere);
    }

    [Fact]
    public async Task OpretBruger_MailtjenestenFejler_GiverBadGatewayMenBrugerGemmes()
    {
        _mail.SkalFejle = true;

        var svar = await Controller().OpretBruger(Anmodning("test@post.au.dk"), CancellationToken.None);

        var status = Assert.IsType<ObjectResult>(svar.Result);
        Assert.Equal(StatusCodes.Status502BadGateway, status.StatusCode);
        Assert.Single(_brugere.Brugere);
    }

    [Fact]
    public async Task OpretBruger_ForKortPassword_Afvises() // UC1 undtagelse 4b. Fejler i dag: tjekkes kun i webklienten
    {
        var svar = await Controller().OpretBruger(Anmodning("test@post.au.dk", "abc"), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(svar.Result);
        Assert.Empty(_brugere.Brugere);
    }

    // ---------- Bliv chauffør (UC4) ----------

    [Fact]
    public void BlivChauffoer_EgenKonto_GoerBrugerenTilChauffoer() // F.9
    {
        var bruger = _brugere.Opret(new Bruger { Navn = "P", Email = "p@post.au.dk" });

        var svar = Controller(bruger.Id).BlivChauffoer(bruger.Id);

        Assert.IsType<NoContentResult>(svar);
        Assert.True(bruger.ErChauffoer);
    }

    [Fact]
    public void BlivChauffoer_EnAndenBrugersKonto_Forbydes() // SE.2. Fejler i dag: id kontrolleres ikke
    {
        var bruger = _brugere.Opret(new Bruger { Navn = "P", Email = "p@post.au.dk" });
        var anden = _brugere.Opret(new Bruger { Navn = "A", Email = "a@post.au.dk" });

        var svar = Controller(anden.Id).BlivChauffoer(bruger.Id);

        Assert.IsType<ForbidResult>(svar);
        Assert.False(bruger.ErChauffoer);
    }
}
