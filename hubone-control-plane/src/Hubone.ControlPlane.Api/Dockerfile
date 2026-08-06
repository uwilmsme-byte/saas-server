# 빌드 컨텍스트는 리포지토리 루트(hubone-control-plane/)여야 한다.
# 예: docker build -f src/Hubone.ControlPlane.Api/Dockerfile .  (또는 deploy/docker-compose.yml 사용)

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Hubone.ControlPlane.sln ./
COPY src/Hubone.Shared/Hubone.Shared.csproj src/Hubone.Shared/
COPY src/Hubone.ControlPlane.Domain/Hubone.ControlPlane.Domain.csproj src/Hubone.ControlPlane.Domain/
COPY src/Hubone.ControlPlane.Infrastructure/Hubone.ControlPlane.Infrastructure.csproj src/Hubone.ControlPlane.Infrastructure/
COPY src/Hubone.ControlPlane.Api/Hubone.ControlPlane.Api.csproj src/Hubone.ControlPlane.Api/
COPY src/Hubone.LocalAgent/Hubone.LocalAgent.csproj src/Hubone.LocalAgent/
COPY tests/Hubone.ControlPlane.Tests/Hubone.ControlPlane.Tests.csproj tests/Hubone.ControlPlane.Tests/
COPY tests/Hubone.LocalAgent.Tests/Hubone.LocalAgent.Tests.csproj tests/Hubone.LocalAgent.Tests/
RUN dotnet restore src/Hubone.ControlPlane.Api/Hubone.ControlPlane.Api.csproj

COPY src/ src/
RUN dotnet publish src/Hubone.ControlPlane.Api/Hubone.ControlPlane.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "Hubone.ControlPlane.Api.dll"]
