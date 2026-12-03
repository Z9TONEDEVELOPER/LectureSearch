using LectureSearch.Application.Abstractions.AI;
using LectureSearch.Application.Abstractions.Media;
using LectureSearch.Infrastructure;
using LectureSearch.Infrastructure.AI;
using LectureSearch.Infrastructure.Media;
using LectureSearch.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);

var ffmpeg = builder.Configuration["Media:FfmpegPath"] ?? "ffmpeg";
var ffprobe = builder.Configuration["Media:FfprobePath"] ?? "ffprobe";
builder.Services.AddSingleton<IMediaProcessor>(new FfmpegMediaProcessor(ffmpeg, ffprobe));

var whisper = builder.Configuration["Transcription:Command"] ?? "whisper";
var whisperModel = builder.Configuration["Transcription:Model"] ?? "base";
builder.Services.AddSingleton<ITranscriptionService>(new WhisperCliTranscriptionService(whisper, whisperModel));

var embeddingEndpoint = builder.Configuration["Embedding:Endpoint"];
if (!string.IsNullOrWhiteSpace(embeddingEndpoint))
{
    builder.Services.AddSingleton<IEmbeddingService>(new OpenAiCompatibleEmbeddingService(
        new HttpClient(), embeddingEndpoint,
        builder.Configuration["Embedding:Model"] ?? "text-embedding-3-small",
        int.Parse(builder.Configuration["Embedding:Dimensions"] ?? "768")));
}
else builder.Services.AddSingleton<IEmbeddingService, HashEmbeddingService>();

var llmEndpoint = builder.Configuration["LLM:Endpoint"];
if (!string.IsNullOrWhiteSpace(llmEndpoint))
{
    builder.Services.AddSingleton<ILanguageModelService>(new OpenAiCompatibleLanguageModelService(
        new HttpClient(), llmEndpoint,
        builder.Configuration["LLM:Model"] ?? "local-model"));
}

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
