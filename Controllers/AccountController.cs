using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;
using Nciskve.Models;
using Nciskve.Services;

namespace Nciskve.Controllers;

public sealed class AccountController : Controller
{
    private readonly EcpAuthenticationService _ecp;

    public AccountController(EcpAuthenticationService ecp)
    {
        _ecp = ecp;
    }

    public IActionResult Login() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult BeginEcpLogin()
    {
        var challenge = RandomNumberGenerator.GetBytes(32);
        HttpContext.Session.SetString("EcpChallenge", Convert.ToBase64String(challenge));
        HttpContext.Session.SetString("EcpChallengeCreatedAt", DateTimeOffset.UtcNow.ToString("O"));
        return Json(new { challenge = Convert.ToBase64String(challenge) });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult CompleteEcpLogin(string signature)
    {
        var challengeBase64 = HttpContext.Session.GetString("EcpChallenge");
        var createdAtValue = HttpContext.Session.GetString("EcpChallengeCreatedAt");
        if (string.IsNullOrEmpty(challengeBase64) ||
            !DateTimeOffset.TryParse(createdAtValue, out var createdAt) ||
            DateTimeOffset.UtcNow - createdAt > TimeSpan.FromMinutes(5) ||
            DateTimeOffset.UtcNow - createdAt < -TimeSpan.FromMinutes(1))
        {
            return BadRequest(new { error = "Срок действия запроса ЭЦП истёк. Начните вход заново." });
        }

        HttpContext.Session.Remove("EcpChallenge");
        HttpContext.Session.Remove("EcpChallengeCreatedAt");
        try
        {
            var result = _ecp.Verify(Convert.FromBase64String(challengeBase64), signature);
            HttpContext.Session.SetString("EcpName", result.Name);
            HttpContext.Session.SetString("EcpType", GetRoleName(result.Role));
            HttpContext.Session.SetString("EcpIdentifier", result.Identifier);
            HttpContext.Session.SetString("EcpCertificateSubject", result.CertificateSubject);
            HttpContext.Session.SetString("AccountRole", result.Role.ToString());
            return Json(new { redirectUrl = Url.Action("Index", "Projects") });
        }
        catch (FormatException)
        {
            return BadRequest(new { error = "Некорректный одноразовый запрос авторизации." });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return RedirectToAction(nameof(Login));
    }

    private static string GetRoleName(AccountRole role) => role switch
    {
        AccountRole.Customer => "Заказчик",
        AccountRole.Executor => "Исполнитель",
        AccountRole.Support => "Техническая поддержка",
        _ => "Пользователь"
    };
}
