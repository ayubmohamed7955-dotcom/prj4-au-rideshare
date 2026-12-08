using AuRideShare.Api.Data;
using AuRideShare.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AuRideShare.IntegrationTests;

/// Starter hele backenden i hukommelsen: rigtige controllere, middleware (JWT og rate limiting),
/// repositories og Entity Framework Core. Kun to ting er skiftet ud:
/// PostgreSQL er erstattet af en SQLite-database i hukommelsen, og Resend af en falsk mailafsender.
public class ApiFactory : WebApplicationFactory<Program>
{
    // Databasen findes, så længe forbindelsen er åben, og forsvinder, når testen er færdig.
    private readonly SqliteConnection _forbindelse = new("DataSource=:memory:");

    public FakeEmailSender Mail { get; } = new();

    static ApiFactory()
    {
        // Værdier, som Program.cs læser ved opstart. Databasen bruges ikke, fordi den udskiftes nedenfor.
        Environment.SetEnvironmentVariable("ConnectionStrings__RideShare", "Host=bruges-ikke;Database=test");
        Environment.SetEnvironmentVariable("Jwt__Key", "integrationstest-noegle-som-er-mindst-32-tegn-lang");
        Environment.SetEnvironmentVariable("FRONTEND_URL", "https://test.example");
    }

    public ApiFactory() => _forbindelse.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            // Fjern PostgreSQL-registreringen fra Program.cs, før SQLite registreres (nødvendigt fra EF Core 9).
            services.RemoveAll<DbContextOptions<RideShareDbContext>>();
            services.RemoveAll<RideShareDbContext>();
            services.RemoveAll<IDbContextOptionsConfiguration<RideShareDbContext>>();
            services.AddDbContext<RideShareDbContext>(options => options.UseSqlite(_forbindelse));

            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Mail);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _forbindelse.Dispose();
    }
}

public class FakeEmailSender : IEmailSender
{
    public List<(string Modtager, string Link)> Sendt { get; } = new();

    public Task SendEmailConfirmationAsync(string recipient, string confirmationUrl, CancellationToken cancellationToken = default)
    {
        Sendt.Add((recipient, confirmationUrl));
        return Task.CompletedTask;
    }
}
