using System.Security.Cryptography;
using System.Text;
using LectureSearch.Application.Abstractions.AI;

namespace LectureSearch.Infrastructure.AI;

public sealed class HashEmbeddingService : IEmbeddingService
{
    public string ModelName => "deterministic-hash-v1";
    public int Dimensions => 768;

    public Task<IReadOnlyList<float[]>> GenerateAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        IReadOnlyList<float[]> result = texts.Select(GenerateVector).ToList();
        return Task.FromResult(result);
    }

    public Task<float[]> GenerateQueryAsync(string text, CancellationToken ct = default) =>
        Task.FromResult(GenerateVector(text));

    private static float[] GenerateVector(string text)
    {
        var vector = new float[768];
        foreach (var word in text.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(word));
            var index = BitConverter.ToInt32(bytes, 0) & 767;
            vector[index] += 1f;
        }
        var norm = Math.Sqrt(vector.Sum(x => x * x));
        if (norm > 0) for (var i = 0; i < vector.Length; i++) vector[i] = (float)(vector[i] / norm);
        return vector;
    }
}
