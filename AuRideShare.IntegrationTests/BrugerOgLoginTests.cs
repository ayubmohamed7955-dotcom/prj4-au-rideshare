using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Web;

namespace AuRideShare.IntegrationTests;

/// UC1 og UC6 over HTTP: oprettelse, mailbekræftelse, login, token og rate limiting.
public class BrugerOgLoginTests : ApiTestBase
{
    [Fact]
    public async Task OpretBruger_BekraeftMail_LogInd_HeleForloebet() // UC1, UC6, F.7, F.8, SE.1
    {
        var oprettet = await Klient.PostAsJsonAsync("/api/brugere",
            new { navn = "Ny Studerende", email = "ny@post.au.dk", password = Password });
        Assert.Equal(HttpStatusCode.Created, oprettet.StatusCode);

        // Login afvises, før mailen er bekræftet (UC6 undtagelse 3b).
        var foerBekraeftelse = await Klient.PostAsJsonAsync("/api/auth/login",
            new { email = "ny@post.au.dk", password = Password });
        Assert.Equal(HttpStatusCode.Unauthorized, foerBekraeftelse.StatusCode);

        // Linket i mailen indeholder brugerens id og aktiveringstokenet.
        var (modtager, link) = Assert.Single(Factory.Mail.Sendt);
        Assert.Equal("ny@post.au.dk", modtager);
        var parametre = HttpUtility.ParseQueryString(new Uri(link).Query);

        var bekraeftet = await Klient.PostAsJsonAsync("/api/auth/confirm-email",
            new { userId = int.Parse(parametre["userId"]!), token = parametre["token"] });
        Assert.Equal(HttpStatusCode.OK, bekraeftet.StatusCode);

        var login = await Klient.PostAsJsonAsync("/api/auth/login",
            new { email = "ny@post.au.dk", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var svar = await login.Content.ReadFromJsonAsync<LoginSvar>();
        Assert.False(string.IsNullOrWhiteSpace(svar!.Token));
        Assert.True(svar.User.EmailConfirmed);

        // I databasen ligger kun en hash af passwordet, og aktiveringstokenet er slettet (SE.1).
        var gemt = FraDatabasen(db => db.Brugere.Single(b => b.Email == "ny@post.au.dk"));
        Assert.NotEqual(Password, gemt.PasswordHash);
        Assert.StartsWith("AQAAAA", gemt.PasswordHash);
        Assert.Null(gemt.EmailConfirmationTokenHash);
    }

    [Fact]
    public async Task OpretBruger_MedMailUdenForAu_Afvises() // UC1 undtagelse 4b, F.7
    {
        var svar = await Klient.PostAsJsonAsync("/api/brugere",
            new { navn = "Test", email = "test@gmail.com", password = Password });

        Assert.Equal(HttpStatusCode.BadRequest, svar.StatusCode);
        Assert.Equal(0, FraDatabasen(db => db.Brugere.Count()));
    }

    [Fact]
    public async Task OpretBruger_MedMailDerFindes_Afvises() // UC1 undtagelse 4c
    {
        OpretBekraeftetBruger("A", "a@post.au.dk");

        var svar = await Klient.PostAsJsonAsync("/api/brugere",
            new { navn = "A igen", email = "a@post.au.dk", password = Password });

        Assert.Equal(HttpStatusCode.Conflict, svar.StatusCode);
    }

    [Fact]
    public async Task Login_MedForkertPassword_Afvises() // UC6 undtagelse 3a
    {
        OpretBekraeftetBruger("A", "a@post.au.dk");

        var svar = await Klient.PostAsJsonAsync("/api/auth/login",
            new { email = "a@post.au.dk", password = "forkert-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, svar.StatusCode);
    }

    [Fact]
    public async Task Login_SeksGangeIndenForEtMinut_SjetteAfvises() // SE.3, UC6 undtagelse 3c
    {
        var statuskoder = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            var svar = await Klient.PostAsJsonAsync("/api/auth/login",
                new { email = "findes-ikke@post.au.dk", password = "forkert" });
            statuskoder.Add(svar.StatusCode);
        }

        Assert.All(statuskoder.Take(5), kode => Assert.Equal(HttpStatusCode.Unauthorized, kode));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuskoder[5]);
    }

    [Fact]
    public async Task KaldUdenToken_Afvises() // SE.2
    {
        var svar = await Klient.GetAsync("/api/bookings");

        Assert.Equal(HttpStatusCode.Unauthorized, svar.StatusCode);
    }

    [Fact]
    public async Task KaldMedAendretToken_Afvises() // SE.4: signaturen holder ikke
    {
        OpretBekraeftetBruger("A", "a@post.au.dk");
        var login = await Klient.PostAsJsonAsync("/api/auth/login", new { email = "a@post.au.dk", password = Password });
        var token = (await login.Content.ReadFromJsonAsync<LoginSvar>())!.Token;

        var aendret = token[..^2] + (token[^2] == 'A' ? "BB" : "AA");
        var klient = Factory.CreateClient();
        klient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", aendret);

        var svar = await klient.GetAsync("/api/bookings");

        Assert.Equal(HttpStatusCode.Unauthorized, svar.StatusCode);
    }

    [Fact]
    public async Task Brugerliste_ViserIkkeAndresEmails() // SE.2, rettelsen fra afsnit 5.6
    {
        OpretBekraeftetBruger("A", "a@post.au.dk");
        OpretBekraeftetBruger("B", "b@post.au.dk");
        var klient = await LogIndSom("b@post.au.dk");

        var json = await klient.GetStringAsync("/api/brugere");

        Assert.DoesNotContain("@post.au.dk", json);
        Assert.Contains("\"navn\":\"A\"", json);
    }
}
