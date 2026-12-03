namespace LectureSearch.Application.Abstractions.AI;

public interface ILanguageModelService
{
    Task<string> GenerateAsync(string prompt, CancellationToken ct = default);
}
