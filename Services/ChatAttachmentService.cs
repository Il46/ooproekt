using Nciskve.Models;

namespace Nciskve.Services;

public sealed class ChatAttachmentService
{
    private static readonly IReadOnlyDictionary<string, string> AllowedExtensions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".gif"] = "image/gif",
            [".mp4"] = "video/mp4",
            [".webm"] = "video/webm",
            [".pdf"] = "application/pdf",
            [".doc"] = "application/msword",
            [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            [".xls"] = "application/vnd.ms-excel",
            [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            [".txt"] = "text/plain",
            [".zip"] = "application/zip"
        };

    private readonly WorkspaceService _workspace;

    public ChatAttachmentService(WorkspaceService workspace)
    {
        _workspace = workspace;
    }

    public async Task<IReadOnlyList<ChatAttachment>> SaveAsync(IFormFileCollection files)
    {
        if (files.Count > 5)
            throw new InvalidOperationException("Можно прикрепить не более 5 файлов к одному сообщению.");

        var validatedFiles = new List<(IFormFile File, string Extension, string ContentType)>();
        foreach (var file in files)
        {
            if (file.Length == 0)
                throw new InvalidOperationException("Пустые файлы нельзя отправлять.");
            if (file.Length > 20 * 1024 * 1024)
                throw new InvalidOperationException($"Файл «{file.FileName}» превышает ограничение 20 МБ.");

            var extension = Path.GetExtension(file.FileName);
            if (!AllowedExtensions.TryGetValue(extension, out var contentType))
                throw new InvalidOperationException($"Формат «{extension}» не поддерживается.");
            validatedFiles.Add((file, extension, contentType));
        }

        var attachments = new List<ChatAttachment>();
        foreach (var (file, extension, contentType) in validatedFiles)
        {
            var storedName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
            var directory = Path.Combine(_workspace.UploadDirectory, "chat");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, storedName);
            await using (var stream = File.Create(path))
                await file.CopyToAsync(stream);

            attachments.Add(new ChatAttachment
            {
                Id = attachments.Count + 1,
                OriginalName = Path.GetFileName(file.FileName),
                StoredName = storedName,
                ContentType = contentType,
                Size = file.Length
            });
        }

        return attachments;
    }

    public string GetPath(ChatAttachment attachment)
        => Path.Combine(_workspace.UploadDirectory, "chat", attachment.StoredName);
}
