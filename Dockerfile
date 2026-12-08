# Build
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore LlmChat.Api/LlmChat.Api.csproj
RUN dotnet publish LlmChat.Api/LlmChat.Api.csproj -c Release -o /app /p:UseAppHost=false

# Run
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
# Provide the key at runtime: docker run -e GEMINI_API_KEY=... -p 8080:8080 llmchat-api
ENTRYPOINT ["dotnet", "LlmChat.Api.dll"]
