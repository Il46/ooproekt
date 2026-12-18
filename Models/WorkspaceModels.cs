namespace Nciskve.Models;

public enum ProjectStatus
{
    Draft,
    Submitted,
    UnderReview,
    AwaitingResponse,
    Approved,
    Returned
}

public enum OrganizationKind
{
    ExpertOrganization,
    Customer,
    Designer
}

public enum PartyType
{
    Customer,
    Executor
}

public enum AccountRole
{
    Customer,
    Executor,
    Support
}

public sealed class EcpAccount
{
    public string Identifier { get; init; } = "";
    public string Name { get; init; } = "";
    public string Role { get; init; } = "";
}

public sealed class EcpOptions
{
    public List<EcpAccount> Accounts { get; init; } = new();
    public List<string> TrustedRootCertificates { get; init; } = new();
}

public sealed class DemoAccount
{
    public string Identifier { get; init; } = "";
    public string Name { get; init; } = "";
    public string Role { get; init; } = "";
}

public sealed class DemoOptions
{
    public bool Enabled { get; init; }
    public List<DemoAccount> Accounts { get; init; } = new();
}

public sealed record EcpVerificationResult(
    string Identifier,
    string Name,
    AccountRole Role,
    string CertificateSubject);

public enum WorkflowStage
{
    Request,
    ContractSigning,
    InProgress,
    ActSigning,
    Completed
}

public sealed class BusinessParty
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public PartyType Type { get; set; }
    public string ContactName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
}

public sealed class ProjectDocument
{
    public int Id { get; set; }
    public string OriginalName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public string Category { get; set; } = "";
    public long Size { get; set; }
    public DateTime UploadedAt { get; set; }
}

public sealed class ExpertOrganization
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public OrganizationKind Kind { get; init; }
    public bool IsActive { get; init; } = true;
}

public sealed class ExpertRemark
{
    public int Id { get; init; }
    public string Section { get; init; } = "";
    public string Document { get; init; } = "";
    public string Text { get; init; } = "";
    public string LegalBasis { get; init; } = "";
    public string Status { get; init; } = "Подготовлено";
    public DateTime CreatedAt { get; init; }
}

public sealed class ProjectActivity
{
    public DateTime At { get; init; }
    public string Actor { get; init; } = "";
    public string Text { get; init; } = "";
}

public sealed class ChatAttachment
{
    public int Id { get; init; }
    public string OriginalName { get; init; } = "";
    public string StoredName { get; init; } = "";
    public string ContentType { get; init; } = "application/octet-stream";
    public long Size { get; init; }
}

public sealed class ChatMessage
{
    public int Id { get; init; }
    public string SenderName { get; init; } = "";
    public AccountRole SenderRole { get; init; }
    public string Text { get; init; } = "";
    public DateTime SentAt { get; init; }
    public List<ChatAttachment> Attachments { get; init; } = new();
}

public sealed class ProjectChat
{
    public int ProjectId { get; init; }
    public List<ChatMessage> Messages { get; set; } = new();
}

public sealed class SupportTicket
{
    public int Id { get; init; }
    public string Subject { get; set; } = "";
    public string UserName { get; set; } = "";
    public AccountRole UserRole { get; set; }
    public string Status { get; set; } = "Открыта";
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; set; }
    public List<ChatMessage> Messages { get; set; } = new();
}

public sealed class ChatThreadViewModel
{
    public IReadOnlyList<ChatMessage> Messages { get; init; } = Array.Empty<ChatMessage>();
    public int? ProjectId { get; init; }
    public int? TicketId { get; init; }
}

public sealed class ExpertProject
{
    public int Id { get; init; }
    public string Number { get; init; } = "";
    public string Name { get; set; } = "";
    public string Customer { get; set; } = "";
    public int CustomerId { get; set; }
    public string Executor { get; set; } = "";
    public int ExecutorId { get; set; }
    public string Designer { get; set; } = "";
    public string Location { get; set; } = "";
    public string Stage { get; set; } = "";
    public ProjectStatus Status { get; set; } = ProjectStatus.Draft;
    public WorkflowStage Workflow { get; set; } = WorkflowStage.Request;
    public int OrganizationId { get; set; }
    public string OrganizationName { get; set; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.Now;
    public DateTime DueDate { get; set; } = DateTime.Now.AddDays(30);
    public int Progress { get; set; }
    public List<ExpertRemark> Remarks { get; set; } = new();
    public List<ProjectActivity> Activities { get; set; } = new();
    public List<ProjectDocument> Documents { get; set; } = new();
}

public sealed class ProjectCreateModel
{
    public string Name { get; set; } = "";
    public int CustomerId { get; set; }
    public int ExecutorId { get; set; }
    public string Designer { get; set; } = "";
    public string Location { get; set; } = "";
    public string Stage { get; set; } = "Рабочая документация";
    public int OrganizationId { get; set; } = 1;
    public DateTime DueDate { get; set; } = DateTime.Now.AddDays(30);
}

public sealed class BusinessPartyCreateModel
{
    public string Name { get; set; } = "";
    public PartyType Type { get; set; }
    public string ContactName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
}
