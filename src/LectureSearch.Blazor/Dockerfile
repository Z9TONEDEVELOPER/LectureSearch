FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/LectureSearch.Blazor/LectureSearch.Blazor.csproj -c Release -o /out

FROM nginx:alpine AS final
COPY --from=build /out/wwwroot /usr/share/nginx/html
COPY deploy/nginx/nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
