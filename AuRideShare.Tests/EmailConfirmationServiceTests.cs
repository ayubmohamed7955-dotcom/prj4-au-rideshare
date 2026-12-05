using AuRideShare.Api.Services;

namespace AuRideShare.Tests;

public class EmailConfirmationServiceTests
{
    [Fact]
    public void CreateToken_HashPasserTilTokenOgUdloeberOm24Timer()
    {
        var foer = DateTime.UtcNow;

        var token = EmailConfirmationService.CreateToken();

        Assert.Equal(EmailConfirmationService.HashToken(token.Token), token.Hash);
        Assert.NotEqual(token.Token, token.Hash);
        Assert.InRange(token.Expires, foer.AddHours(24).AddSeconds(-5), DateTime.UtcNow.AddHours(24).AddSeconds(5));
    }

    [Fact]
    public void CreateToken_GiverForskelligeTokensHverGang()
    {
        var a = EmailConfirmationService.CreateToken();
        var b = EmailConfirmationService.CreateToken();

        Assert.NotEqual(a.Token, b.Token);
        Assert.NotEqual(a.Hash, b.Hash);
    }

    [Fact]
    public void HashToken_SammeInputGiverSammeHash()
    {
        Assert.Equal(EmailConfirmationService.HashToken("abc"), EmailConfirmationService.HashToken("abc"));
        Assert.NotEqual(EmailConfirmationService.HashToken("abc"), EmailConfirmationService.HashToken("abd"));
    }
}
