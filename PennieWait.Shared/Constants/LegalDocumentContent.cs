using System.Text.Json;

namespace PennieWait.Shared.Constants;

public static class LegalDocumentContent
{
    public static string Serialize(IEnumerable<(string Title, string Content)> sections)
    {
        var payload = sections.Select(s => new
        {
            title = s.Title,
            content = s.Content
        }).ToList();

        return JsonSerializer.Serialize(payload);
    }

    public static List<LegalSectionDto> Deserialize(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return new List<LegalSectionDto>();

        try
        {
            return JsonSerializer.Deserialize<List<LegalSectionDto>>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? new List<LegalSectionDto>();
        }
        catch (JsonException)
        {
            return new List<LegalSectionDto>();
        }
    }
}

public sealed class LegalSectionDto
{
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}