using Microsoft.AspNetCore.Mvc;
using Nciskve.Models;
using Nciskve.Services;

namespace Nciskve.Controllers;

public sealed class SupportController : Controller
{
    private readonly WorkspaceService _workspace;
    private readonly ChatAttachmentService _attachments;

    public SupportController(WorkspaceService workspace, ChatAttachmentService attachments)
    {
        _workspace = workspace;
        _attachments = attachments;
    }

    public IActionResult Index()
    {
        if (!TryGetAccount(out var name, out var role))
            return RedirectToAction("Login", "Account");

        var tickets = role == AccountRole.Support
            ? _workspace.GetSupportTickets()
            : _workspace.GetSupportTickets().Where(ticket => ticket.UserName == name).ToList();
        ViewBag.IsSupport = role == AccountRole.Support;
        ViewBag.CurrentName = name;
        return View(tickets);
    }

    [HttpGet]
    public IActionResult Ticket(int id)
    {
        if (!TryGetAccount(out var name, out var role))
            return RedirectToAction("Login", "Account");

        var ticket = _workspace.GetSupportTicket(id);
        if (ticket is null) return NotFound();
        if (role != AccountRole.Support && ticket.UserName != name) return Forbid();
        ViewBag.IsSupport = role == AccountRole.Support;
        ViewBag.CurrentName = name;
        ViewBag.CurrentRole = role;
        return View(ticket);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(105 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105 * 1024 * 1024)]
    public async Task<IActionResult> Create(string subject, string? text, IFormFileCollection files)
    {
        if (!TryGetAccount(out var name, out var role))
            return RedirectToAction("Login", "Account");
        if (role == AccountRole.Support)
            return Forbid();
        if (string.IsNullOrWhiteSpace(subject) ||
            (string.IsNullOrWhiteSpace(text) && files.Count == 0))
        {
            TempData["SupportError"] = "Укажите тему и описание проблемы либо прикрепите файл.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var attachments = await _attachments.SaveAsync(files);
            var ticket = _workspace.CreateSupportTicket(subject, name, role, text ?? "", attachments);
            TempData["Notice"] = $"Обращение №{ticket.Id} создано.";
            return RedirectToAction(nameof(Ticket), new { id = ticket.Id });
        }
        catch (InvalidOperationException exception)
        {
            TempData["SupportError"] = exception.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(105 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105 * 1024 * 1024)]
    public async Task<IActionResult> Reply(int ticketId, string? text, IFormFileCollection files)
    {
        if (!TryGetAccount(out var name, out var role))
            return RedirectToAction("Login", "Account");
        var ticket = _workspace.GetSupportTicket(ticketId);
        if (ticket is null) return NotFound();
        if (role != AccountRole.Support && ticket.UserName != name) return Forbid();
        if (string.IsNullOrWhiteSpace(text) && files.Count == 0)
        {
            TempData["SupportError"] = "Введите сообщение или прикрепите файл.";
            return RedirectToAction(nameof(Ticket), new { id = ticketId });
        }

        try
        {
            var attachments = await _attachments.SaveAsync(files);
            _workspace.AddSupportMessage(ticketId, name, role, text ?? "", attachments);
        }
        catch (InvalidOperationException exception)
        {
            TempData["SupportError"] = exception.Message;
        }
        return RedirectToAction(nameof(Ticket), new { id = ticketId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Close(int ticketId)
    {
        if (!TryGetAccount(out _, out var role) || role != AccountRole.Support)
            return Forbid();
        _workspace.CloseSupportTicket(ticketId);
        TempData["Notice"] = "Обращение закрыто.";
        return RedirectToAction(nameof(Ticket), new { id = ticketId });
    }

    public IActionResult Download(int ticketId, int messageId, int attachmentId)
    {
        if (!TryGetAccount(out var name, out var role))
            return RedirectToAction("Login", "Account");
        var ticket = _workspace.GetSupportTicket(ticketId);
        if (ticket is null) return NotFound();
        if (role != AccountRole.Support && ticket.UserName != name) return Forbid();
        var attachment = ticket.Messages.FirstOrDefault(message => message.Id == messageId)?
            .Attachments.FirstOrDefault(item => item.Id == attachmentId);
        if (attachment is null) return NotFound();
        var path = _attachments.GetPath(attachment);
        return System.IO.File.Exists(path)
            ? PhysicalFile(path, attachment.ContentType, attachment.OriginalName)
            : NotFound();
    }

    private bool TryGetAccount(out string name, out AccountRole role)
    {
        name = HttpContext.Session.GetString("EcpName") ?? "";
        var roleValue = HttpContext.Session.GetString("AccountRole");
        role = default;
        return !string.IsNullOrEmpty(name)
            && Enum.TryParse<AccountRole>(roleValue, out role);
    }
}
