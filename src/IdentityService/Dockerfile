# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
ARG NUGET_USER
# NuGet.Confi[g] copies the file only if it exists (it is added in Topic 1).
COPY Directory.Build.props NuGet.Confi[g] ./
COPY src/ src/
RUN --mount=type=secret,id=nuget_pat \
    NUGET_PAT="$(cat /run/secrets/nuget_pat 2>/dev/null)" dotnet publish src/IdentityService/IdentityService.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "IdentityService.dll"]
