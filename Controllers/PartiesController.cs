using Microsoft.AspNetCore.Mvc;
using Nciskve.Models;
using Nciskve.Services;

namespace Nciskve.Controllers;

public sealed class PartiesController : Controller
{
    private readonly WorkspaceService _workspace;

    public PartiesController(WorkspaceService workspace)
    {
        _workspace = workspace;
    }

    public IActionResult Customers() => View("Index", BuildViewModel(PartyType.Customer));

    public IActionResult Executors() => View("Index", BuildViewModel(PartyType.Executor));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(BusinessPartyCreateModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Name) ||
            (model.Type != PartyType.Customer && model.Type != PartyType.Executor))
        {
            TempData["Notice"] = "Укажите название и корректный тип контрагента.";
            return RedirectToAction(model.Type == PartyType.Executor ? nameof(Executors) : nameof(Customers));
        }
        _workspace.CreateParty(model);
        TempData["Notice"] = "Контрагент добавлен в справочник.";
        return RedirectToAction(model.Type == PartyType.Executor ? nameof(Executors) : nameof(Customers));
    }

    private PartiesViewModel BuildViewModel(PartyType type)
        => new(type, _workspace.GetParties(type));
}

public sealed record PartiesViewModel(PartyType Type, IReadOnlyList<BusinessParty> Parties);
