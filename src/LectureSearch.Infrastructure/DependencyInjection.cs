using LectureSearch.Application.Abstractions.Persistence;
using LectureSearch.Application.Abstractions.Storage;
using LectureSearch.Infrastructure.Persistence;
using LectureSearch.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LectureSearch.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("DefaultConnection")
            ?? "Host=localhost;Database=lecture_search;Username=lecture_search;Password=lecture_search";

        services.AddDbContext<LectureSearchDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));

        services.AddScoped<IProcessingJobRepository, ProcessingJobRepository>();

        var storagePath = config["Storage:LocalPath"] ?? "./storage/videos";
        services.AddSingleton<IVideoStorage>(new LocalVideoStorage(storagePath));

        return services;
    }
}
