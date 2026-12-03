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
var ytDlp = builder.Configuration["Media:YtDlpPath"] ?? "yt-dlp";
builder.Services.AddSingleton<IVideoSourceDownloader>(new YtDlpVideoSourceDownloader(ytDlp));

var whisper = builder.Configuration["Transcription:Command"] ?? "whisper";
var whisperModel = builder.Configuration["Transcription:Model"] ?? "base";
builder.Services.AddSingleton<ITranscriptionService>(new WhisperCliTranscriptionService(whisper, whisperModel));

var llmHttp = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
var languageModel = LanguageModelServiceFactory.Create(builder.Configuration, llmHttp);
if (Environment.GetEnvironmentVariable("LECTURESEARCH_CHECK_LLM") == "1")
{
    if (languageModel is null)
    {
        Console.Error.WriteLine("LLM test failed: no LLM provider endpoint or provider credentials are configured.");
        return 2;
    }

    try
    {
        var response = await languageModel.GenerateAsync("Ответь только словом OK.");
        Console.WriteLine($"LLM test succeeded: provider={builder.Configuration["LLM:Provider"] ?? "OpenAICompatible"}, model={builder.Configuration["LLM:Model"] ?? "configured-model"}, responseCharacters={response.Length}.");
        return 0;
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        var status = ex is HttpRequestException { StatusCode: { } statusCode }
            ? $" HTTP {(int)statusCode} ({statusCode})"
            : "";
        Console.Error.WriteLine($"LLM test failed ({ex.GetType().Name}).{status} Check the provider, endpoint, model, credentials, and Worker logs.");
        return 1;
    }
}

if (languageModel is not null)
    builder.Services.AddSingleton<ILanguageModelService>(languageModel);

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
await host.RunAsync();
return 0;
