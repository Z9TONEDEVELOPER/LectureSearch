# LectureSearch

Веб-платформа семантического поиска по видеолекциям.

## Стек

- Blazor WebAssembly
- ASP.NET Core Web API
- .NET Worker
- PostgreSQL + pgvector
- EF Core / Identity
- FFmpeg
- Whisper или совместимый CLI
- OpenAI-compatible Embeddings и LLM

## Запуск через Docker Compose

1. Создайте `.env` на основе `.env.example` и укажите обязательные секреты и адреса AI-сервисов.
2. Соберите образы и запустите весь стек:

```bash
docker compose up --build -d
```

Откройте интерфейс: <http://localhost:5173>. API доступен через интерфейсный reverse proxy по тому же origin; Swagger: <http://localhost:8080/swagger>, health check: <http://localhost:8080/api/v1/health>.

Авторизация хранит access- и refresh-токены в сессии текущей вкладки; access token обновляется автоматически. После первого обновления приложения войдите снова, если старая сессия не содержит refresh token или сервер вернул `401`.

### Обычный запуск и перезапуск

```bash
# Запустить стек
docker compose up -d

# Остановить контейнеры, сохранив данные и видео
docker compose stop

# Запустить остановленные контейнеры
docker compose start

# Перезапустить все сервисы
docker compose restart

# Пересобрать образы после изменений кода или Dockerfile и перезапустить сервисы
docker compose up --build -d

# Пересобрать и перезапустить только интерфейс (например, после изменения Blazor-кода)
docker compose up --build -d blazor

# Посмотреть состояние и логи
docker compose ps
docker compose logs -f --tail=100 api blazor worker
```

Для выхода из просмотра логов нажмите `Ctrl+C` — контейнеры продолжат работу. `docker compose down` удаляет контейнеры и сеть, но сохраняет именованные тома с базой данных и видео. Не добавляйте `-v`, если не хотите удалить эти данные.

Файл `.env` читается при создании/пересоздании контейнеров. После изменения настроек примените их командой `docker compose up -d`; если менялся код или Dockerfile — `docker compose up --build -d`.

Для локального запуска требуются .NET 10 и PostgreSQL с pgvector:

```bash
dotnet run --project src/LectureSearch.Api
dotnet run --project src/LectureSearch.Worker
dotnet run --project src/LectureSearch.Blazor
```

При запуске UI вне Docker задайте `ApiBaseUrl` на доступный браузеру адрес API, например `http://localhost:8080/`. В Docker по умолчанию используется same-origin адрес `/api`, проксируемый через Nginx. Это позволяет открывать интерфейс и по `localhost`, и по сетевому адресу машины, не меняя конфигурацию API в браузере.

## Конфигурация

Скопируйте `.env.example` в `.env`. Секреты передаются через environment или secret manager и не добавляются в Git.

- `Storage__LocalPath` — локальная папка видео.
- `Media__FfmpegPath` — путь или имя FFmpeg.
- `Media__YtDlpPath` — путь или имя yt-dlp для импорта ссылок (в Docker Worker уже установлен).
- `Media__MaxUploadSizeBytes` — максимальный размер видео; по умолчанию 2 ГБ.
- `Transcription__Command` и `Transcription__Model` — Whisper CLI.
- `Embedding__Endpoint`, `Embedding__Model`, `Embedding__Dimensions` — OpenAI-compatible embeddings.
- `LLM__Provider`, `LLM__Endpoint`, `LLM__Model`, `LLM__ApiKey` — LLM provider settings. Any API implementing the OpenAI Chat Completions format is supported; `LLM__Endpoint` must be its API base URL, ending at the version prefix (not `/chat/completions`).
- Gemini example: `LLM__Provider=OpenAICompatible`, `LLM__Endpoint=https://generativelanguage.googleapis.com/v1beta/openai`, `LLM__Model=gemini-2.5-flash`, with the key in `LLM__ApiKey`.
- Qwen example: use `https://dashscope-intl.aliyuncs.com/compatible-mode/v1` (or the compatible-mode endpoint for your region), your Qwen model name, and its API key.
- GigaChat uses OAuth: set `LLM__Provider=GigaChat`, `LLM__Model=GigaChat`, `LLM__ClientId`, `LLM__ClientSecret`, and the matching `LLM__Scope` (`GIGACHAT_API_PERS` by default). Keep TLS certificate validation enabled; install the provider's trusted CA certificate in the container if your environment requires it.
- Validate the Worker’s configured provider without printing its response or API key: `docker compose run --rm -e LECTURESEARCH_CHECK_LLM=1 worker`. This sends a short test prompt to the configured provider and exits with a status code.
- Whisper model is selected with `Transcription__Model`. `tiny` is faster but less accurate; `base` is the current default and `small`/`medium` generally trade speed for better recognition.

## Пайплайн

API сохраняет файл или ставит ссылку на импорт в очередь. Импорт поддерживает публичные HTTPS-видео с YouTube, Vimeo, Dailymotion, Rutube и VK Video; Worker скачивает доступные аудио- и видеодорожки через yt-dlp, затем извлекает аудио FFmpeg, запускает Whisper, создаёт чанки и embeddings, формирует конспект и оглавление. AI-запросы по блокам транскрипта выполняются параллельно с ограничением нагрузки. Если AI временно недоступен, обработка сохраняет транскрипт и строит базовое оглавление из его текста; на странице лекции можно отдельно повторить генерацию без повторной транскрибации. Ссылки на локальные/внутренние адреса и прочие домены отклоняются. Импортируйте только видео, на обработку которых у вас есть права.

## Миграции

```bash
dotnet ef database update \
  --project src/LectureSearch.Infrastructure/LectureSearch.Infrastructure.csproj \
  --startup-project src/LectureSearch.Api/LectureSearch.Api.csproj
```

## Документация

OpenAPI доступен на `/swagger` в Development-среде.
