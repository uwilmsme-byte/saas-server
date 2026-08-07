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
# 위 restore와 별개로 --no-restore 없이 다시 restore+publish를 한 번에 돈다 — NSec.Cryptography처럼
# 네이티브(libsodium) 런타임 자산을 RID별로 갖는 패키지는, RID를 지정 안 한 사전 `dotnet restore`만으로는
# publish가 실제로 필요로 하는 RID-특정 자산까지 restore 그래프에 안 잡히는 경우가 있다(NETSDK1064:
# "Package NSec.Cryptography ... was not found" — 이미 다운로드된 패키지가 캐시에 있어도 재현됨,
# --no-cache로도 안 고쳐짐 — 캐시 문제가 아니라 restore/publish RID 불일치 문제였다).
# --no-restore를 빼서 publish가 스스로 일관된 restore를 다시 하게 하면 해결된다(패키지는 이미
# NuGet 캐시에 있어 이 두 번째 restore는 네트워크 재다운로드 없이 빠르게 끝난다).
RUN dotnet publish src/Hubone.ControlPlane.Api/Hubone.ControlPlane.Api.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "Hubone.ControlPlane.Api.dll"]
