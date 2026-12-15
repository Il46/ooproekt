using Microsoft.AspNetCore.Mvc;
using Nciskve.Models;
using Nciskve.Services;

namespace Nciskve.Controllers;

public sealed class ChatsController : Controller
{
    private readonly WorkspaceService _workspace;
    private readonly ChatAttachmentService _attachments;

    public ChatsController(WorkspaceService workspace, ChatAttachmentService attachments)
    {
        _workspace = workspace;
        _attachments = attachments;
    }

    public IActionResult Index()
    {
        if (!TryGetAccount(out _, out _))
            return RedirectToAction("Login", "Account");

        var projects = _workspace.GetProjects()
            .Select(project => new
            {
                project.Id,
                project.Number,
                project.Name,
                project.Customer,
                project.Executor,
                MessageCount = _workspace.GetProjectChats()
                    .FirstOrDefault(chat => chat.ProjectId == project.Id)?.Messages.Count ?? 0
            })
            .ToList();
        ViewBag.Projects = projects;
        return View();
    }

    [HttpGet]
    public IActionResult Project(int id)
    {
        if (!TryGetAccount(out var name, out var role))
            return RedirectToAction("Login", "Account");
        if (role is not (AccountRole.Customer or AccountRole.Executor))
            return Forbid();

        var project = _workspace.GetProject(id);
        if (project is null) return NotFound();
        ViewBag.Project = project;
        ViewBag.CurrentName = name;
        ViewBag.CurrentRole = role;
        return View(_workspace.GetOrCreateProjectChat(id));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(105 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105 * 1024 * 1024)]
    public async Task<IActionResult> SendProject(int projectId, string? text, IFormFileCollection files)
    {
        if (!TryGetAccount(out var name, out var role))
            return RedirectToAction("Login", "Account");
        if (role is not (AccountRole.Customer or AccountRole.Executor))
            return Forbid();
        if (_workspace.GetProject(projectId) is null) return NotFound();
        if (string.IsNullOrWhiteSpace(text) && files.Count == 0)
        {
            TempData["ChatError"] = "Введите сообщение или прикрепите файл.";
            return RedirectToAction(nameof(Project), new { id = projectId });
        }

        try
        {
            var attachments = await _attachments.SaveAsync(files);
            _workspace.AddProjectMessage(projectId, name, role, text ?? "", attachments);
        }
        catch (InvalidOperationException exception)
        {
            TempData["ChatError"] = exception.Message;
        }
        return RedirectToAction(nameof(Project), new { id = projectId });
    }

    public IActionResult Download(int projectId, int messageId, int attachmentId)
    {
        if (!TryGetAccount(out _, out var role))
            return RedirectToAction("Login", "Account");
        if (role is not (AccountRole.Customer or AccountRole.Executor))
            return Forbid();

        var attachment = _workspace.GetOrCreateProjectChat(projectId).Messages
            .FirstOrDefault(message => message.Id == messageId)?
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
