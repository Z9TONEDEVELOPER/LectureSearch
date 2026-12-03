FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/LectureSearch.Worker/LectureSearch.Worker.csproj -c Release -o /out

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
RUN apt-get update && apt-get install -y --no-install-recommends ffmpeg python3 python3-venv && rm -rf /var/lib/apt/lists/* \
    && python3 -m venv /opt/whisper-venv \
    && /opt/whisper-venv/bin/pip install --no-cache-dir --upgrade pip \
    && /opt/whisper-venv/bin/pip install --no-cache-dir --index-url https://download.pytorch.org/whl/cpu torch \
    && /opt/whisper-venv/bin/pip install --no-cache-dir openai-whisper yt-dlp \
    && /opt/whisper-venv/bin/python -c "import whisper; whisper.load_model('base', device='cpu')"
RUN /opt/whisper-venv/bin/pip install --no-cache-dir 'yt-dlp[default]'
ENV PATH="/opt/whisper-venv/bin:${PATH}"
WORKDIR /app
COPY --from=build /out .
ENTRYPOINT ["dotnet", "LectureSearch.Worker.dll"]
