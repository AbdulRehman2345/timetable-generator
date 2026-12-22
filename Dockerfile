# Build stage: restore and publish the web project
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN proj=$(grep -rl "Microsoft.NET.Sdk.Web" --include=*.csproj . | head -n 1) \
    && test -n "$proj" \
    && dotnet publish "$proj" -c Release -o /app -p:UseAppHost=false

# Run stage: small runtime image, no SDK and no source code
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["sh", "-c", "exec dotnet $(ls *.runtimeconfig.json | head -n 1 | sed 's/.runtimeconfig.json$//').dll"]
