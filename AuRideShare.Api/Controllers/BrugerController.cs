using AuRideShare.Api.Models;
using AuRideShare.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Net.Mail;
using System.Security.Claims;

namespace AuRideShare.Api.Controllers;

[ApiController]
[Route("api/brugere")]
[Authorize]
public class BrugerController : ControllerBase
{
    private readonly IBrugerRepository _brugerRepository;
    private readonly IPasswordHasher<Bruger> _passwordHasher;
    private readonly IEmailSender _emailSender;
    private readonly IConfiguration _configuration;
    private readonly ILogger<BrugerController> _logger;

    public BrugerController(
        IBrugerRepository brugerRepository,
        IPasswordHasher<Bruger> passwordHasher,
        IEmailSender emailSender,
        IConfiguration configuration,
        ILogger<BrugerController> logger)
    {
        _brugerRepository = brugerRepository;
        _passwordHasher = passwordHasher;
        _emailSender = emailSender;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpGet]
    public ActionResult<IEnumerable<BrugerVisning>> HentAlle()
    {
        return Ok(_brugerRepository.HentAlle().Select(BrugerVisning.Fra).ToList());
    }

    [HttpGet("{id}")]
    public ActionResult<BrugerVisning> HentPaaId(int id)
    {
        var bruger = _brugerRepository.HentPaaId(id);
        if (bruger is null) return NotFound();

        return Ok(BrugerVisning.Fra(bruger));
    }

    [HttpPost]
    [AllowAnonymous]
    public async Task<ActionResult<Bruger>> OpretBruger(
        OpretBrugerRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Navn) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest("Navn, email og password skal udfyldes.");
        }

        if (request.Password.Length < 6)
        {
            return BadRequest("Password skal være mindst 6 tegn.");
        }

        var email = request.Email.Trim().ToLowerInvariant();

        if (!MailAddress.TryCreate(email, out var parsedEmail) ||
            parsedEmail.Address != email)
        {
            return BadRequest("Email-adressen er ugyldig.");
        }

        if (!email.EndsWith("@post.au.dk", StringComparison.OrdinalIgnoreCase) &&
            !email.EndsWith("@uni.au.dk", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(
                "Email-adressen skal være en AU-email på @post.au.dk eller @uni.au.dk.");
        }

        if (_brugerRepository.HentPaaEmail(email) is not null)
        {
            return Conflict("Der findes allerede en bruger med denne email.");
        }

        var confirmationToken = EmailConfirmationService.CreateToken();

        var bruger = new Bruger
        {
            Navn = request.Navn,
            Email = email,
            EmailConfirmed = false,
            EmailConfirmationTokenHash = confirmationToken.Hash,
            EmailConfirmationTokenExpires = confirmationToken.Expires
        };
        bruger.PasswordHash = _passwordHasher.HashPassword(bruger, request.Password);

        var oprettetBruger = _brugerRepository.Opret(bruger);

        var frontendUrl = _configuration["FRONTEND_URL"]
            ?? "https://au-rideshare-frontend.onrender.com";
        var confirmationUrl =
            $"{frontendUrl.TrimEnd('/')}/confirm-email" +
            $"?userId={oprettetBruger.Id}" +
            $"&token={Uri.EscapeDataString(confirmationToken.Token)}";

        try
        {
            await _emailSender.SendEmailConfirmationAsync(
                oprettetBruger.Email,
                confirmationUrl,
                cancellationToken);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException ||
            exception is HttpRequestException)
        {
            _logger.LogError(
                exception,
                "Aktiveringsmailen kunne ikke sendes til bruger {Email}.",
                oprettetBruger.Email);
            return StatusCode(
                StatusCodes.Status502BadGateway,
                "Brugeren blev oprettet, men aktiveringsmailen kunne ikke sendes.");
        }

        return CreatedAtAction(nameof(HentPaaId), new { id = oprettetBruger.Id }, oprettetBruger);
    }

    [HttpPatch("{id}/bliv-chauffoer")]
    public IActionResult BlivChauffoer(int id)
    {
        var brugerId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (brugerId != id) return Forbid();

        var lykkedes = _brugerRepository.GoerTilChauffoer(id);
        if (!lykkedes) return NotFound();

        return NoContent();
    }
}
