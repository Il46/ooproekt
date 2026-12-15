using System.Text.Json;
using Nciskve.Models;

namespace Nciskve.Services;

public sealed class WorkspaceService
{
    private readonly object _sync = new();
    private readonly string _dataFile;
    private WorkspaceData _data;

    public WorkspaceService()
    {
        var storage = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Nciskve");
        Directory.CreateDirectory(storage);
        _dataFile = Path.Combine(storage, "workspace.json");
        _data = Load() ?? CreateSeedData();
        if (!File.Exists(_dataFile)) Save();
    }

    public string UploadDirectory
    {
        get
        {
            var path = Path.Combine(Path.GetDirectoryName(_dataFile)!, "uploads");
            Directory.CreateDirectory(path);
            return path;
        }
    }

    public string DataFilePath => _dataFile;

    public IReadOnlyList<ExpertProject> GetProjects(ProjectStatus? status = null, string? search = null)
    {
        lock (_sync)
        {
            var query = search?.Trim();
            return _data.Projects
                .Where(project => !status.HasValue || project.Status == status.Value)
                .Where(project => string.IsNullOrWhiteSpace(query) || MatchesSearch(project, query))
                .OrderByDescending(project => project.CreatedAt)
                .ToList();
        }
    }

    public ExpertProject? GetProject(int id)
    {
        lock (_sync) return _data.Projects.FirstOrDefault(project => project.Id == id);
    }

    public IReadOnlyList<ExpertOrganization> GetOrganizations()
    {
        lock (_sync) return _data.Organizations.ToList();
    }

    public IReadOnlyList<BusinessParty> GetParties(PartyType type)
    {
        lock (_sync)
        {
            return _data.Parties.Where(party => party.Type == type)
                .OrderBy(party => party.Name)
                .ToList();
        }
    }

    public IReadOnlyList<ProjectChat> GetProjectChats()
    {
        lock (_sync) return _data.ProjectChats.ToList();
    }

    public ProjectChat GetOrCreateProjectChat(int projectId)
    {
        lock (_sync)
        {
            var project = FindProject(projectId);
            var chat = _data.ProjectChats.FirstOrDefault(item => item.ProjectId == project.Id);
            if (chat is null)
            {
                chat = new ProjectChat { ProjectId = project.Id };
                _data.ProjectChats.Add(chat);
                Save();
            }
            return chat;
        }
    }

    public ChatMessage AddProjectMessage(
            int projectId,
            string senderName,
            AccountRole senderRole,
            string text,
            IReadOnlyList<ChatAttachment> attachments)
        {
            lock (_sync)
            {
                var chat = GetOrCreateProjectChatUnsafe(projectId);
                var message = CreateMessage(
                    chat.Messages.Count == 0 ? 1 : chat.Messages.Max(item => item.Id) + 1,
                    senderName,
                    senderRole,
                    text,
                    attachments);
                chat.Messages.Add(message);
                AddActivity(FindProject(projectId), senderName, "Отправлено сообщение в чат проекта");
                Save();
                return message;
            }
        }

    public IReadOnlyList<SupportTicket> GetSupportTickets()
        {
            lock (_sync) return _data.SupportTickets.OrderByDescending(item => item.UpdatedAt).ToList();
        }

    public SupportTicket? GetSupportTicket(int id)
        {
            lock (_sync) return _data.SupportTickets.FirstOrDefault(item => item.Id == id);
        }

    public SupportTicket CreateSupportTicket(
            string subject,
            string userName,
            AccountRole userRole,
            string text,
            IReadOnlyList<ChatAttachment> attachments)
        {
            lock (_sync)
            {
                var id = _data.SupportTickets.Count == 0 ? 1 : _data.SupportTickets.Max(item => item.Id) + 1;
                var now = DateTime.Now;
                var ticket = new SupportTicket
                {
                    Id = id,
                    Subject = subject.Trim(),
                    UserName = userName.Trim(),
                    UserRole = userRole,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                ticket.Messages.Add(CreateMessage(
                    1,
                    userName,
                    userRole,
                    text,
                    attachments));
                _data.SupportTickets.Add(ticket);
                Save();
                return ticket;
            }
        }

    public ChatMessage AddSupportMessage(
            int ticketId,
            string senderName,
            AccountRole senderRole,
            string text,
            IReadOnlyList<ChatAttachment> attachments)
        {
            lock (_sync)
            {
                var ticket = _data.SupportTickets.FirstOrDefault(item => item.Id == ticketId)
                    ?? throw new KeyNotFoundException($"Обращение с идентификатором {ticketId} не найдено.");
                var message = CreateMessage(
                    ticket.Messages.Count == 0 ? 1 : ticket.Messages.Max(item => item.Id) + 1,
                    senderName,
                    senderRole,
                    text,
                    attachments);
                ticket.Messages.Add(message);
                ticket.Status = "Открыта";
                ticket.UpdatedAt = DateTime.Now;
                Save();
                return message;
            }
        }

    public void CloseSupportTicket(int ticketId)
        {
            lock (_sync)
            {
                var ticket = _data.SupportTickets.FirstOrDefault(item => item.Id == ticketId)
                    ?? throw new KeyNotFoundException($"Обращение с идентификатором {ticketId} не найдено.");
                ticket.Status = "Закрыта";
                ticket.UpdatedAt = DateTime.Now;
                Save();
        }
    }

    public BusinessParty CreateParty(BusinessPartyCreateModel model)
    {
        lock (_sync)
        {
            var party = new BusinessParty
            {
                Id = _data.Parties.Count == 0 ? 1 : _data.Parties.Max(item => item.Id) + 1,
                Name = model.Name.Trim(),
                Type = model.Type,
                ContactName = model.ContactName.Trim(),
                Email = model.Email.Trim(),
                Phone = model.Phone.Trim()
            };
            _data.Parties.Add(party);
            Save();
            return party;
        }
    }

    public ExpertProject Create(ProjectCreateModel model)
    {
        lock (_sync)
        {
            var customer = _data.Parties.FirstOrDefault(item =>
                item.Id == model.CustomerId && item.Type == PartyType.Customer);
            var executor = _data.Parties.FirstOrDefault(item =>
                item.Id == model.ExecutorId && item.Type == PartyType.Executor);
            var organization = _data.Organizations.FirstOrDefault(item => item.Id == model.OrganizationId);
            if (customer is null || executor is null || organization is null)
                throw new InvalidOperationException("Выбранный заказчик, исполнитель или экспертная организация не найдены.");

            var id = _data.Projects.Count == 0 ? 1 : _data.Projects.Max(project => project.Id) + 1;
            var year = DateTime.Now.Year;
            var numberPrefix = $"КВЭ-{year}-";
            var sequence = _data.Projects
                .Select(project => TryGetSequence(project.Number, numberPrefix))
                .DefaultIfEmpty(0)
                .Max() + 1;
            var number = $"{numberPrefix}{sequence:D4}";
            while (_data.Projects.Any(project => project.Number == number))
            {
                sequence++;
                number = $"{numberPrefix}{sequence:D4}";
            }
            var project = new ExpertProject
            {
                Id = id,
                Number = number,
                Name = model.Name.Trim(),
                CustomerId = customer.Id,
                Customer = customer.Name,
                ExecutorId = executor.Id,
                Executor = executor.Name,
                Designer = model.Designer.Trim(),
                Location = model.Location.Trim(),
                Stage = model.Stage,
                Status = ProjectStatus.Submitted,
                Workflow = WorkflowStage.Request,
                OrganizationId = model.OrganizationId,
                OrganizationName = organization.Name,
                DueDate = model.DueDate,
                Progress = 10
            };
            project.Activities.Add(new ProjectActivity
            {
                At = DateTime.Now,
                Actor = "Заказчик",
                Text = "Заявка зарегистрирована"
            });
            _data.Projects.Add(project);
            Save();
            return project;
        }
    }

    public ProjectDocument AddDocument(int projectId, string originalName, string storedName, string category, long size)
    {
        lock (_sync)
        {
            var project = FindProject(projectId);
            var document = new ProjectDocument
            {
                Id = project.Documents.Count == 0 ? 1 : project.Documents.Max(item => item.Id) + 1,
                OriginalName = originalName,
                StoredName = storedName,
                Category = category,
                Size = size,
                UploadedAt = DateTime.Now
            };
            project.Documents.Add(document);
            AddActivity(project, "Пользователь", $"Добавлен документ «{originalName}»");
            Save();
            return document;
        }
    }

    public void AddRemark(int projectId, ExpertRemark remark)
    {
        lock (_sync)
        {
            var project = FindProject(projectId);
            var id = project.Remarks.Count == 0 ? 1 : project.Remarks.Max(item => item.Id) + 1;
            project.Remarks.Add(new ExpertRemark
            {
                Id = id,
                Section = remark.Section.Trim(),
                Document = remark.Document.Trim(),
                Text = remark.Text.Trim(),
                LegalBasis = remark.LegalBasis.Trim(),
                Status = "Подготовлено",
                CreatedAt = DateTime.Now
            });
            AddActivity(project, "Эксперт по разделу", $"Добавлено замечание №{id}");
            Save();
        }
    }

    public bool AdvanceWorkflow(int projectId)
    {
        lock (_sync)
        {
            var project = FindProject(projectId);
            if (project.Workflow == WorkflowStage.Completed) return false;
            project.Workflow = (WorkflowStage)((int)project.Workflow + 1);
            project.Progress = project.Workflow switch
            {
                WorkflowStage.ContractSigning => 25,
                WorkflowStage.InProgress => 50,
                WorkflowStage.ActSigning => 80,
                WorkflowStage.Completed => 100,
                _ => 10
            };
            AddActivity(project, "Пользователь", $"Демо-переход этапа: {WorkflowName(project.Workflow)} (не является подписанием ЭЦП)");
            Save();
            return true;
        }
    }

    public void UpdateStatus(int projectId, ProjectStatus status)
    {
        lock (_sync)
        {
            var project = FindProject(projectId);
            project.Status = status;
            AddActivity(project, "Руководитель экспертной группы", $"Статус экспертного дела изменён: {StatusName(status)}");
            Save();
        }
    }

    public static string StatusName(ProjectStatus status) => status switch
    {
        ProjectStatus.Draft => "Черновик",
        ProjectStatus.Submitted => "Подано",
        ProjectStatus.UnderReview => "На рассмотрении",
        ProjectStatus.AwaitingResponse => "Ожидает ответа",
        ProjectStatus.Approved => "Заключение сформировано",
        ProjectStatus.Returned => "Возвращено",
        _ => status.ToString()
    };

    public static string WorkflowName(WorkflowStage stage) => stage switch
    {
        WorkflowStage.Request => "Заявка",
        WorkflowStage.ContractSigning => "Подписание договора",
        WorkflowStage.InProgress => "В работе",
        WorkflowStage.ActSigning => "Подписание акта выполненных работ",
        WorkflowStage.Completed => "Завершено",
        _ => stage.ToString()
    };

    private ExpertProject FindProject(int id)
        => _data.Projects.FirstOrDefault(project => project.Id == id)
           ?? throw new KeyNotFoundException($"Проект с идентификатором {id} не найден.");

    private ProjectChat GetOrCreateProjectChatUnsafe(int projectId)
    {
        FindProject(projectId);
        var chat = _data.ProjectChats.FirstOrDefault(item => item.ProjectId == projectId);
        if (chat is not null) return chat;
        chat = new ProjectChat { ProjectId = projectId };
        _data.ProjectChats.Add(chat);
        return chat;
    }

    private static ChatMessage CreateMessage(
        int id,
        string senderName,
        AccountRole senderRole,
        string text,
        IReadOnlyList<ChatAttachment> attachments)
    {
        return new ChatMessage
        {
            Id = id,
            SenderName = senderName,
            SenderRole = senderRole,
            Text = text.Trim(),
            SentAt = DateTime.Now,
            Attachments = attachments.ToList()
        };
    }

    private static bool MatchesSearch(ExpertProject project, string query)
        => Contains(project.Number, query)
           || Contains(project.Name, query)
           || Contains(project.Customer, query)
           || Contains(project.Executor, query)
           || Contains(project.Designer, query)
           || Contains(project.Location, query)
           || Contains(project.OrganizationName, query);

    private static bool Contains(string value, string query)
        => value.Contains(query, StringComparison.OrdinalIgnoreCase);

    private static int TryGetSequence(string number, string prefix)
    {
        if (!number.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return 0;

        return int.TryParse(number[prefix.Length..], out var sequence) ? sequence : 0;
    }

    private static void AddActivity(ExpertProject project, string actor, string text)
        => project.Activities.Add(new ProjectActivity { At = DateTime.Now, Actor = actor, Text = text });

    private WorkspaceData? Load()
    {
        if (!File.Exists(_dataFile)) return null;
        var json = File.ReadAllText(_dataFile);
        return JsonSerializer.Deserialize<WorkspaceData>(json)
            ?? throw new InvalidDataException("Файл данных НЦИС-КВЭ повреждён или имеет неверный формат.");
    }

    private void Save()
    {
        var temporaryFile = _dataFile + ".tmp";
        File.WriteAllText(temporaryFile, JsonSerializer.Serialize(_data, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporaryFile, _dataFile, true);
    }

    private static WorkspaceData CreateSeedData()
    {
        var data = new WorkspaceData
        {
            Organizations =
            [
                new() { Id = 1, Name = "ТОО «СтройЭксперт Астана»", Kind = OrganizationKind.ExpertOrganization },
                new() { Id = 2, Name = "ТОО «Независимый инженерный аудит»", Kind = OrganizationKind.ExpertOrganization }
            ],
            Parties =
            [
                new() { Id = 1, Name = "АО «Городской заказчик»", Type = PartyType.Customer, ContactName = "Отдел строительства", Email = "customer@example.kz" },
                new() { Id = 2, Name = "ГУ «Отдел образования»", Type = PartyType.Customer, ContactName = "Управление проектов", Email = "education@example.kz" },
                new() { Id = 3, Name = "ТОО «Проектная мастерская»", Type = PartyType.Executor, ContactName = "Проектный отдел", Email = "executor@example.kz" },
                new() { Id = 4, Name = "ТОО «Архпроект»", Type = PartyType.Executor, ContactName = "Технический директор", Email = "arch@example.kz" }
            ],
            Projects =
            [
                new()
                {
                    Id = 1, Number = "КВЭ-2026-0001", Name = "Многофункциональный комплекс в г. Астана",
                    CustomerId = 1, Customer = "АО «Городской заказчик»",
                    ExecutorId = 3, Executor = "ТОО «Проектная мастерская»", Designer = "ТОО «Проектная мастерская»",
                    Location = "г. Астана, пр. Кабанбай батыра, 12", Stage = "Рабочая документация",
                    Status = ProjectStatus.UnderReview, Workflow = WorkflowStage.InProgress,
                    OrganizationId = 1, OrganizationName = "ТОО «СтройЭксперт Астана»",
                    CreatedAt = DateTime.Now.AddDays(-18), DueDate = DateTime.Now.AddDays(12), Progress = 68,
                    Remarks =
                    [
                        new() { Id = 1, Section = "АР", Document = "АР-разделы.pdf", Text = "Уточнить планировочную связь лестничной клетки.", LegalBasis = "СП РК 2.03-30-2017", Status = "Ответ получен", CreatedAt = DateTime.Now.AddDays(-5) },
                        new() { Id = 2, Section = "КЖ", Document = "КЖ-Модели.zip", Text = "Предоставить расчёт несущей способности колонн.", LegalBasis = "СП РК EN 1992", Status = "Закрыто", CreatedAt = DateTime.Now.AddDays(-7) }
                    ],
                    Activities =
                    [
                        new() { At = DateTime.Now.AddDays(-18), Actor = "Система", Text = "Проект зарегистрирован" },
                        new() { At = DateTime.Now.AddDays(-15), Actor = "Администратор организации", Text = "Назначена экспертная группа" },
                        new() { At = DateTime.Now.AddDays(-5), Actor = "Эксперт по разделу", Text = "Добавлено замечание по разделу АР" }
                    ]
                },
                new()
                {
                    Id = 2, Number = "КВЭ-2026-0002", Name = "Реконструкция школы на 1200 мест",
                    CustomerId = 2, Customer = "ГУ «Отдел образования»",
                    ExecutorId = 4, Executor = "ТОО «Архпроект»", Designer = "ТОО «Архпроект»",
                    Location = "г. Алматы, ул. Розыбакиева", Stage = "Проект",
                    Status = ProjectStatus.AwaitingResponse, Workflow = WorkflowStage.ContractSigning,
                    OrganizationId = 2, OrganizationName = "ТОО «Независимый инженерный аудит»",
                    CreatedAt = DateTime.Now.AddDays(-9), DueDate = DateTime.Now.AddDays(21), Progress = 20
                },
                new()
                {
                    Id = 3, Number = "КВЭ-2026-0003", Name = "Модернизация очистных сооружений",
                    CustomerId = 1, Customer = "АО «Городской заказчик»",
                    ExecutorId = 3, Executor = "ТОО «Проектная мастерская»", Designer = "АО «Инжиниринг Казахстан»",
                    Location = "Карагандинская область", Stage = "Рабочая документация",
                    Status = ProjectStatus.Approved, Workflow = WorkflowStage.Completed,
                    OrganizationId = 1, OrganizationName = "ТОО «СтройЭксперт Астана»",
                    CreatedAt = DateTime.Now.AddDays(-35), DueDate = DateTime.Now.AddDays(-2), Progress = 100
                }
            ]
        };
        return data;
    }

    private sealed class WorkspaceData
    {
        public List<ExpertProject> Projects { get; set; } = new();
        public List<ExpertOrganization> Organizations { get; set; } = new();
        public List<BusinessParty> Parties { get; set; } = new();
        public List<ProjectChat> ProjectChats { get; set; } = new();
        public List<SupportTicket> SupportTickets { get; set; } = new();
    }
}
