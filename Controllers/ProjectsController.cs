using Microsoft.AspNetCore.Mvc;
using Nciskve.Models;
using Nciskve.Services;
using System.Text;
using System.Text.Encodings.Web;

namespace Nciskve.Controllers;

public sealed class ProjectsController : Controller
{
    private readonly WorkspaceService _workspace;

    public ProjectsController(WorkspaceService workspace)
    {
        _workspace = workspace;
    }

    public IActionResult Index(ProjectStatus? status, string? search)
    {
        ViewBag.Status = status;
        ViewBag.Search = search?.Trim();
        ViewBag.Organizations = _workspace.GetOrganizations();
        ViewBag.AllProjects = _workspace.GetProjects();
        return View(_workspace.GetProjects(status, search));
    }

    [HttpGet]
    public IActionResult Create()
    {
        ViewBag.Organizations = _workspace.GetOrganizations()
            .Where(item => item.Kind == OrganizationKind.ExpertOrganization)
            .ToList();
        ViewBag.Customers = _workspace.GetParties(PartyType.Customer);
        ViewBag.Executors = _workspace.GetParties(PartyType.Executor);
        return View(new ProjectCreateModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(ProjectCreateModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Name) ||
            model.CustomerId <= 0 ||
            model.ExecutorId <= 0)
        {
            ModelState.AddModelError("", "Выберите заказчика и исполнителя, затем заполните название проекта.");
            PopulateCreateLists();
            return View(model);
        }

        ExpertProject project;
        try
        {
            project = _workspace.Create(model);
        }
        catch (InvalidOperationException exception)
        {
            ModelState.AddModelError("", exception.Message);
            PopulateCreateLists();
            return View(model);
        }
        TempData["Notice"] = $"Проект {project.Number} успешно зарегистрирован.";
        return RedirectToAction(nameof(Details), new { id = project.Id });
    }

    public IActionResult Details(int id)
    {
        var project = _workspace.GetProject(id);
        if (project is null) return NotFound();
        return View(project);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult AddRemark(int projectId, ExpertRemark remark)
    {
        if (!string.IsNullOrWhiteSpace(remark.Text) && !string.IsNullOrWhiteSpace(remark.Section))
        {
            _workspace.AddRemark(projectId, remark);
            TempData["Notice"] = "Замечание добавлено.";
        }
        return RedirectToAction(nameof(Details), new { id = projectId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ChangeStatus(int projectId, ProjectStatus status)
    {
        _workspace.UpdateStatus(projectId, status);
        TempData["Notice"] = "Статус экспертного дела обновлен.";
        return RedirectToAction(nameof(Details), new { id = projectId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult AdvanceWorkflow(int projectId)
    {
        TempData["Notice"] = _workspace.AdvanceWorkflow(projectId)
            ? "Демо-этап обновлён. Подпись ЭЦП не выполнялась."
            : "Рабочий процесс уже завершён.";
        return RedirectToAction(nameof(Details), new { id = projectId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(20 * 1024 * 1024)]
    public async Task<IActionResult> Upload(int projectId, IFormFile? file, string category)
    {
        if (_workspace.GetProject(projectId) is null) return NotFound();
        var allowedCategories = new[] { "Заявка", "Договор", "Материалы", "Акт выполненных работ", "Иное" };
        var allowedExtensions = new[] { ".pdf", ".docx", ".xlsx", ".jpg", ".jpeg", ".png", ".zip" };
        if (file is null || file.Length == 0)
        {
            TempData["Notice"] = "Выберите файл для загрузки.";
            return RedirectToAction(nameof(Details), new { id = projectId });
        }
        if (file.Length > 20 * 1024 * 1024)
        {
            TempData["Notice"] = "Размер файла превышает ограничение 20 МБ.";
            return RedirectToAction(nameof(Details), new { id = projectId });
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!allowedExtensions.Contains(extension) || !allowedCategories.Contains(category))
        {
            TempData["Notice"] = "Недопустимый формат файла или категория документа.";
            return RedirectToAction(nameof(Details), new { id = projectId });
        }

        var storedName = $"{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(_workspace.UploadDirectory, storedName);
        await using (var stream = System.IO.File.Create(path))
            await file.CopyToAsync(stream);

        var originalName = Path.GetFileName(file.FileName);
        _workspace.AddDocument(projectId, originalName, storedName, category, file.Length);
        TempData["Notice"] = "Документ загружен. Файл сохранён локально; автоматическая антивирусная проверка не настроена.";
        return RedirectToAction(nameof(Details), new { id = projectId });
    }

    public IActionResult Download(int projectId, int documentId)
    {
        var project = _workspace.GetProject(projectId);
        var document = project?.Documents.FirstOrDefault(item => item.Id == documentId);
        if (document is null) return NotFound();
        var path = Path.Combine(_workspace.UploadDirectory, document.StoredName);
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(path, "application/octet-stream", document.OriginalName);
    }

    public IActionResult GenerateDocument(int id, string type)
    {
        var project = _workspace.GetProject(id);
        if (project is null) return NotFound();
        if (type != "contract" && type != "act") return BadRequest("Неизвестный тип документа.");

        var title = type == "contract" ? "Проект договора на выполнение работ" : "Проект акта выполненных работ";
        var body = type == "contract"
            ? $"Заказчик: {HtmlEncoder.Default.Encode(project.Customer)}<br>Исполнитель: {HtmlEncoder.Default.Encode(project.Executor)}<br>Предмет: {HtmlEncoder.Default.Encode(project.Name)}<br>Объект: {HtmlEncoder.Default.Encode(project.Location)}<br>Срок выполнения: до {project.DueDate:dd.MM.yyyy}"
            : $"Заказчик: {HtmlEncoder.Default.Encode(project.Customer)}<br>Исполнитель: {HtmlEncoder.Default.Encode(project.Executor)}<br>Работы по проекту: {HtmlEncoder.Default.Encode(project.Name)}<br>Объект: {HtmlEncoder.Default.Encode(project.Location)}<br>Дата составления: {DateTime.Today:dd.MM.yyyy}";
        var html = """
            <!doctype html><html lang="ru"><meta charset="utf-8"><title>__TITLE__</title>
            <style>body{font:16px/1.6 Arial,sans-serif;max-width:760px;margin:50px auto;color:#222}h1{text-align:center;font-size:22px}.notice{color:#8a5a00;background:#fff2d6;padding:12px;border:1px solid #e8cc8c}.sign{display:flex;justify-content:space-between;margin-top:100px}@media print{.notice{border:0}}</style>
            <h1>__TITLE__</h1>
            <p>Документ по заявке __NUMBER__.</p>
            <p>__BODY__</p>
            <p class="notice">Черновой шаблон для согласования. Не является юридически проверенным документом и не подписан ЭЦП.</p>
            <div class="sign"><span>Заказчик: __________________</span><span>Исполнитель: __________________</span></div>
            </html>
            """;
        html = html.Replace("__TITLE__", HtmlEncoder.Default.Encode(title), StringComparison.Ordinal)
            .Replace("__NUMBER__", HtmlEncoder.Default.Encode(project.Number), StringComparison.Ordinal)
            .Replace("__BODY__", body, StringComparison.Ordinal);
        return File(Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8", $"{type}-{project.Number}.html");
    }

    private void PopulateCreateLists()
    {
        ViewBag.Organizations = _workspace.GetOrganizations()
            .Where(item => item.Kind == OrganizationKind.ExpertOrganization)
            .ToList();
        ViewBag.Customers = _workspace.GetParties(PartyType.Customer);
        ViewBag.Executors = _workspace.GetParties(PartyType.Executor);
    }
}
