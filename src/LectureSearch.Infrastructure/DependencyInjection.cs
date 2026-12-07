using LectureSearch.Application.Abstractions.AI;
using LectureSearch.Application.Abstractions.Persistence;
using LectureSearch.Application.Abstractions.Storage;
using LectureSearch.Infrastructure.AI;
using LectureSearch.Infrastructure.Persistence;
using LectureSearch.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.DataProtection;

namespace LectureSearch.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var keyRingPath = config["DataProtection:KeysPath"] ?? "./storage/protection-keys";
        Directory.CreateDirectory(Path.GetFullPath(keyRingPath));
        services.AddDataProtection()
            .SetApplicationName("LectureSearch")
            .PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(keyRingPath)));

        var connectionString = config.GetConnectionString("DefaultConnection")
            ?? "Host=localhost;Database=lecture_search;Username=lecture_search;Password=lecture_search";

        services.AddDbContext<LectureSearchDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));

        services.AddScoped<IProcessingJobRepository, ProcessingJobRepository>();

        var storagePath = config["Storage:LocalPath"] ?? "./storage/videos";
        services.AddSingleton<IVideoStorage>(new LocalVideoStorage(storagePath));

        var embeddingDimensions = int.Parse(config["Embedding:Dimensions"] ?? "768");
        if (embeddingDimensions != 768)
            throw new InvalidOperationException("The current pgvector schema requires 768-dimensional embeddings");

        var embeddingEndpoint = config["Embedding:Endpoint"];
        if (string.IsNullOrWhiteSpace(embeddingEndpoint))
        {
            services.AddSingleton<IEmbeddingService, HashEmbeddingService>();
        }
        else
        {
            services.AddSingleton<IEmbeddingService>(new OpenAiCompatibleEmbeddingService(
                new HttpClient { Timeout = TimeSpan.FromSeconds(60) },
                embeddingEndpoint,
                config["Embedding:Model"] ?? "text-embedding-3-small",
                embeddingDimensions));
        }

        return services;
    }
}
