using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AuRideShare.Api.Controllers;
using AuRideShare.Api.Models;
using AuRideShare.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;

namespace AuRideShare.Tests;

/// Unit tests af AuthController med mocks (NSubstitute) i stedet for fakes.
/// Mocks bruges her, fordi testene skal kontrollere, HVILKE kald controlleren laver,
/// fx at adgangskoden slet ikke tjekkes for en ubekræftet bruger, og at intet gemmes ved et forkert link.
public class AuthControllerTests
{
    private const string Noegle = "en-testnoegle-der-er-lang-nok-til-hmac-sha256-0123456789abcdef";

    private readonly IBrugerRepository _brugere = Substitute.For<IBrugerRepository>();
    private readonly IPasswordHasher<Bruger> _hasher = Substitute.For<IPasswordHasher<Bruger>>();
    private readonly IEmailSender _mail = Substitute.For<IEmailSender>();

    private AuthController Controller()
    {
        var konfiguration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = Noegle })
            .Build();
        return new AuthController(_brugere, _hasher, konfiguration, _mail, NullLogger<AuthController>.Instance);
    }

    private static Bruger Bruger(bool bekraeftet = true) => new()
    {
        Id = 7, Navn = "Anna", Email = "anna@post.au.dk", ErChauffoer = true,
        EmailConfirmed = bekraeftet, PasswordHash = "gemt-hash"
    };

    // ---------- Login (UC6, F.8, SE.1, SE.4) ----------

    [Fact]
    public void Login_KorrektPassword_GiverTokenSigneretAfBackenden()
    {
        _brugere.HentPaaEmail("anna@post.au.dk").Returns(Bruger());
        _hasher.VerifyHashedPassword(Arg.Any<Bruger>(), "gemt-hash", "hemmelig123")
               .Returns(PasswordVerificationResult.Success);

        var svar = Controller().Login(new LoginRequest("anna@post.au.dk", "hemmelig123"));

        var ok = Assert.IsType<OkObjectResult>(svar.Result);
        var login = Assert.IsType<LoginResponse>(ok.Value);

        // Tokenet kan kun valideres med backendens nøgle, og det indeholder brugerens id og rolle.
        var parametre = new TokenValidationParameters
        {
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Noegle)),
            ValidateIssuer = false, ValidateAudience = false, ClockSkew = TimeSpan.Zero
        };
        var principal = new JwtSecurityTokenHandler().ValidateToken(login.Token, parametre, out var valideret);
        Assert.Equal("7", principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("Chauffeur", principal.FindFirstValue(ClaimTypes.Role));
        Assert.InRange(valideret.ValidTo, DateTime.UtcNow.AddHours(7.9), DateTime.UtcNow.AddHours(8.1));

        _hasher.Received(1).VerifyHashedPassword(Arg.Any<Bruger>(), "gemt-hash", "hemmelig123");
    }

    [Fact]
    public void Login_ForkertPassword_Afvises()
    {
        _brugere.HentPaaEmail("anna@post.au.dk").Returns(Bruger());
        _hasher.VerifyHashedPassword(Arg.Any<Bruger>(), Arg.Any<string>(), Arg.Any<string>())
               .Returns(PasswordVerificationResult.Failed);

        var svar = Controller().Login(new LoginRequest("anna@post.au.dk", "forkert"));

        Assert.IsType<UnauthorizedObjectResult>(svar.Result);
    }

    [Fact]
    public void Login_UkendtEmail_AfvisesUdenAtTjekkePassword()
    {
        _brugere.HentPaaEmail(Arg.Any<string>()).Returns((Bruger?)null);

        var svar = Controller().Login(new LoginRequest("ukendt@post.au.dk", "hemmelig123"));

        Assert.IsType<UnauthorizedObjectResult>(svar.Result);
        _hasher.DidNotReceive().VerifyHashedPassword(Arg.Any<Bruger>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public void Login_UbekraeftetEmail_AfvisesUdenAtTjekkePassword()
    {
        _brugere.HentPaaEmail("anna@post.au.dk").Returns(Bruger(bekraeftet: false));

        var svar = Controller().Login(new LoginRequest("anna@post.au.dk", "hemmelig123"));

        var afvist = Assert.IsType<UnauthorizedObjectResult>(svar.Result);
        Assert.Equal("Bekræft din email, før du logger ind.", afvist.Value);
        _hasher.DidNotReceive().VerifyHashedPassword(Arg.Any<Bruger>(), Arg.Any<string>(), Arg.Any<string>());
    }

    // ---------- Bekræft e-mail (UC1 trin 5, F.7) ----------

    private Bruger UbekraeftetMedToken(string token, DateTime udloeb)
    {
        var bruger = Bruger(bekraeftet: false);
        bruger.EmailConfirmationTokenHash = EmailConfirmationService.HashToken(token);
        bruger.EmailConfirmationTokenExpires = udloeb;
        _brugere.HentPaaId(7).Returns(bruger);
        return bruger;
    }

    [Fact]
    public void BekraeftEmail_KorrektToken_BekraefterOgSletterHash()
    {
        UbekraeftetMedToken("ABC123", DateTime.UtcNow.AddHours(1));

        var svar = Controller().ConfirmEmail(new ConfirmEmailRequest(7, "ABC123"));

        Assert.IsType<OkObjectResult>(svar);
        _brugere.Received(1).Opdater(Arg.Is<Bruger>(b =>
            b.EmailConfirmed && b.EmailConfirmationTokenHash == null && b.EmailConfirmationTokenExpires == null));
    }

    [Fact]
    public void BekraeftEmail_ForkertToken_AfvisesOgGemmerIntet()
    {
        UbekraeftetMedToken("ABC123", DateTime.UtcNow.AddHours(1));

        var svar = Controller().ConfirmEmail(new ConfirmEmailRequest(7, "FORKERT"));

        Assert.IsType<NotFoundObjectResult>(svar);
        _brugere.DidNotReceive().Opdater(Arg.Any<Bruger>());
    }

    [Fact]
    public void BekraeftEmail_UdloebetLink_Giver410()
    {
        // Linket er over 24 timer gammelt. Kan ikke afprøves i systemtesten uden at vente et døgn.
        UbekraeftetMedToken("ABC123", DateTime.UtcNow.AddMinutes(-1));

        var svar = Controller().ConfirmEmail(new ConfirmEmailRequest(7, "ABC123"));

        var status = Assert.IsType<ObjectResult>(svar);
        Assert.Equal(StatusCodes.Status410Gone, status.StatusCode);
        _brugere.DidNotReceive().Opdater(Arg.Any<Bruger>());
    }
}
