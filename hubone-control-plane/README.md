# HUBONE SaaS Control Plane — 1~5단계

병원 현장 설치형 HUBONE(서버+데스크톱 앱)과 별도로 동작하는 중앙 Control Plane.

- **1단계**: 장비 등록, 서명된 구독/기능 권한(entitlement) 발급, heartbeat 기반 상태 모니터링, 최소 운영자 API
- **2단계**: 기능별 사용량 계량, 병원별 월 포함량/한도/오프라인 emergency allowance, 사용 전
  Usage Authorization, Local Agent의 내구성 있는 오프라인 usage 큐, 운영자/병원용 사용량 조회 API,
  사용량 알림, 가격표(RateCard) 버전 관리 준비
- **3단계**: 서명된 릴리스 등록·점진 배포(Internal→Beta→Stable), 별도 `Hubone.Updater` 서비스에 의한
  immutable release 전환 + 자동 health check + 자동 rollback, DB backward-compatible 정책 강제,
  업데이트 이력·진행 상태의 중앙 보고
- **4단계**: 병원 승인형 원격 진단 로그 수집, 안전한 원격 지원(허용된 조치만), redaction, 보존기간
  관리, 접근 감사 로그
- **5단계**: 병원별 계약·플랜·옵션 관리, 정기구독료·종량 사용료·일회성 비용의 청구 주기별 집계,
  Draft→검토→확정→납부확인 흐름, 미납/grace 정책의 entitlement 반영(항상 운영자 확인 필요),
  운영자/병원용 과금 API, 향후 PG·전자세금계산서 연동을 위한 adapter 구조

**핵심 원칙**: 병원 현장은 인터넷/중앙 SaaS/구독 결제 상태와 무관하게 항상 동작해야 한다.
이 리포지토리는 그 원칙을 지키기 위해 다음을 강제한다.

- 중앙은 병원 데이터(환자명, 전화번호, 메시지, 통화, 진료 기록)를 절대 저장/전송받지 않는다.
- `core.local_operations` 기능은 어떤 상황(중앙 장애, 서명 검증 실패, 구독 만료, 캐시 없음, 사용량 초과, 업데이트 실패)에서도 항상 활성으로 평가된다.
- entitlement 만료 후 기본 30일 grace 기간 동안 구독 기능이 유지되고, grace 이후에도 로컬 핵심 기능은 잠기지 않는다.
- 중앙 → 병원 장비로의 접속 경로는 존재하지 않는다. 항상 Local Agent/Updater가 outbound HTTPS(또는 로컬 파일)로만 정보를 주고받는다.
- 원격 쉘, 임의 명령 실행 기능은 없다.
- **(2단계)** 중앙이 대신 결제/중계하는 유료 기능은 중앙 접속이 끊기면 사용할 수 없다. 병원이 자체
  API key로 직접 쓰는 외부 서비스는 애초에 이 체계를 거치지 않으므로 영향받지 않는다 (자세한 내용은
  "오프라인 정책 차등" 절 참고).
- **(3단계)** 실행 중인 HUBONE 앱은 자기 자신의 파일을 절대 수정하지 않는다. 업데이트는 별도 프로세스
  (`Hubone.Updater`)가 immutable release 디렉터리 + 원자적 symlink 전환으로만 수행하며, Updater나
  중앙 SaaS가 죽어도 현재 실행 중인 HUBONE/PBX는 계속 동작한다.

## 이번 단계에서 구현한 것 / 하지 않은 것

**구현함(1단계)**: 중앙 Control Plane API, 병원 서버용 Local Agent, Ed25519 서명 entitlement +
오프라인 캐시, 최소 운영자 API(Swagger UI), enrollment token / device credential 흐름, audit log,
Docker Compose 개발환경.

**구현함(2단계)**: 사용량 이벤트 원장(`UsageEvent`, EventId 기준 idempotent), 병원별 월별 포함량/
한도/초과정책(`UsagePlanAllowance` + `TenantUsagePolicy`), 사용 전 판단(`UsageAuthorization`,
온라인/오프라인 공용 `UsageAuthorizationEvaluator`), Local Agent의 SQLite 내구 큐 + loopback
전용 `/local/usage/*` API, 운영자/병원 사용량 조회 API, 규칙 기반 임계치 알림(`UsageAlert`,
50/80/100% 및 오프라인 emergency allowance 초과, 큐 동기화 정체), 가격표 버전 관리(`RateCard`) +
단순 추정 초과 비용.

**구현함(3단계)**: 서명된 릴리스 등록·발행(`SoftwareRelease`, Ed25519 — entitlement/usage와
별개 키), 점진 배포 ring(`UpdateRing`: Internal/Beta/Stable) + `Deployment`, 장비별 정책
(`DeviceUpdatePolicy`: maintenance window, 자동/수동 승인, 최대 연기일), 서명된 update plan API,
별도 `Hubone.Updater` 서비스(SQLite/systemd 아닌 순수 파일 상태 머신)가 담당하는 다운로드→검증→
사전점검(통화 수, 디스크, DB backup, schema 호환)→정상종료→원자적 symlink 전환→health check→
성공/실패 시 자동 rollback, crash-safe `update-state.json`을 통한 전원장애 복구, `DeviceUpdateAttempt`
이력 및 운영자 API, release publishing CLI(`Hubone.ReleaseTool`).

**구현하지 않음** (요구사항에 따라 범위 밖):
PG 결제·자동 청구·세금계산서, 실제 결제 처리, Windows 클라이언트 자동 업데이트, OS/커널/드라이버/Asterisk
패키지 업데이트, 원격 쉘/임의 명령 실행, 환자 정보·통화 녹취·메시지 본문·진료 데이터의 중앙 전송,
클라우드 AI 공급자별 실제 API 호출 구현, 사용량 급증 AI 탐지(초기엔 규칙 기반 임계치만), 파괴적 DB migration
자동 실행(정책만 강제 — 실제 파괴적 변경은 범위 밖).

---

## 리포지토리 구조

```text
hubone-control-plane/
  src/
    Hubone.Shared/
      Entitlements/                  entitlement 모델, EntitlementEvaluator(순수 함수)
      Usage/                         UsageAuthorizationEvaluator(순수 함수), UsageServiceCodes,
                                      UsagePolicySnapshot/Result — Api/LocalAgent 공용
      Crypto/                        Ed25519 signer/verifier
      Dto/                           Device API + Device Usage API DTO, 공용 인증 헤더/오류코드
      Util/DeterministicGuid.cs      authorizationId → EventId 결정적 파생 (report 재시도 idempotency)
    Hubone.ControlPlane.Domain/
      (1단계) Tenant/Site/Device/Subscription/FeatureEntitlement/DeviceHeartbeat/AuditLog
      Usage/                         UsageServiceCatalog/UsagePlanAllowance/TenantUsagePolicy/
                                      UsageEvent/UsageMonthlySummary/UsageAuthorization/UsageAlert/
                                      RateCard/RateCardItem/TenantPortalApiKey
      Updates/                       SoftwareRelease/UpdateRing/DeviceUpdatePolicy/Deployment/
                                      DeviceUpdateAttempt/DeviceUpdateCommand/UpdateAlert
    Hubone.ControlPlane.Infrastructure/
      Persistence/                   EF Core DbContext, PostgreSQL 마이그레이션 3개(1~3단계)
      Services/                      entitlement 발급, audit log
      Services/Usage/                정책 병합(UsagePolicyResolver), idempotent 원장 반영
                                      (UsageEventIngestionService), 월별 집계(UsageSummaryService),
                                      임계치 알림(UsageAlertService), 온라인 authorize/complete
                                      (UsageAuthorizationService), entitlement 게이팅(UsageEntitlementGate)
      Services/Updates/              릴리스 발행(ReleaseService, artifact 해시/manifest/서명은
                                      서버가 계산), update plan 계산(UpdatePlanService), 로컬 파일
                                      기반 artifact storage(LocalFileArtifactStorage), 업데이트 알림
      Seed/                          seed data (1~2단계 + 3단계 update ring 3종)
    Hubone.ControlPlane.Api/
      Auth/                          Admin API key, Device credential, TenantPortalApiKey 3개 스킴
      Controllers/                   Admin/Devices(1단계) + AdminUsage/DeviceUsage/PortalUsage(2단계)
                                      + AdminReleases/AdminDeployments/AdminDeviceUpdates/DeviceUpdate/
                                      ArtifactDownload(3단계)
    Hubone.LocalAgent/                Worker Service + loopback 전용 ASP.NET Core 미니멀 API
      AgentWorker.cs                 enroll/heartbeat/entitlement 갱신 (usage 큐 요약을 heartbeat에 포함)
      Usage/                         UsageQueueStore(SQLite 내구 큐), LocalUsagePolicyCacheStore,
                                      LocalUsageAuthorizationService(온라인 우선, 오프라인 폴백),
                                      UsageQueueSyncWorker, "/local/usage/*" 엔드포인트
      Updates/UpdatePlanPollingWorker  update plan을 조회해 로컬 공유 파일로 Updater에 인계,
                                      Updater 진행 상태 파일을 관찰해 중앙에 보고 (중앙 통신은 이 클래스만)
    Hubone.Updater/                   3단계 핵심 — 별도 Worker Service, device credential을 갖지 않음
      Abstractions/                  ISystemdServiceController/ICallActivityChecker(Asterisk 읽기전용)/
                                      IReleaseFileSystem(immutable release + 원자적 symlink 전환)/
                                      IDatabaseBackupService(외부 스크립트 훅)/IHealthChecker
      Orchestration/UpdateOrchestrator  다운로드→검증→사전점검→백업→종료→전환→시작→health check→
                                      (실패 시)자동 rollback 상태 머신 + 전원장애 복구
      State/UpdateStateStore         crash-safe update-state.json (임시파일 쓰고 rename)
    Hubone.ReleaseTool/                릴리스 발행 CLI (얇은 클라이언트 — 서명 키를 갖지 않음)
  tests/
    Hubone.ControlPlane.Tests/        Api 통합 테스트(WebApplicationFactory) + Evaluator 단위 테스트
                                       (1단계 20 + 2단계 24 + 3단계 16 = 60개)
    Hubone.LocalAgent.Tests/          캐시 서명 검증, backoff, API 클라이언트 복원력, usage 큐/오프라인
                                       authorization 테스트 (1단계 8 + 2단계 9 = 17개)
    Hubone.Updater.Tests/             실제 파일시스템(symlink 전환) + fake systemd/Asterisk/backup/
                                       health check로 구성한 통합 테스트 (3단계 11개)
  deploy/
    docker-compose.yml                PostgreSQL + Api 로컬 개발환경 (artifact storage 볼륨 포함)
    .env.example                      환경변수 예시 (실제 비밀값 아님, 개발 전용 키 포함)
    systemd/hubone.service            HUBONE 앱 자체가 따라야 할 unit 계약 예시(참고용)
    systemd/hubone-agent.service      Local Agent systemd unit 예시
    systemd/hubone-updater.service    Updater systemd unit 예시
    local-agent/environment.example   Local Agent EnvironmentFile 예시 (2~3단계 설정 포함)
    updater/environment.example       Updater EnvironmentFile 예시
    updater/hooks/backup.sh.example   DB backup 훅 스크립트 예시 (pg_dump)
```

---

## 사전 준비

- .NET 8 SDK
- Docker + Docker Compose (로컬 PostgreSQL 실행용; 이미 PostgreSQL이 있다면 생략 가능)
- (선택) `dotnet-ef` CLI: `dotnet tool install --global dotnet-ef`

> 이 환경에서는 Docker가 설치되어 있지 않아 `docker compose up`을 실제로 기동해 검증하지
> 못했다. `docker-compose.yml`은 `python3 -c "import yaml; yaml.safe_load(...)"`로 YAML
> 문법만 검증했다. Docker가 있는 환경에서 아래 "Docker Compose로 실행" 절을 따라 최초 1회
> 검증을 권장한다.

---

## 로컬 실행 방법 (Docker 없이, PostgreSQL이 이미 있는 경우)

```bash
cd hubone-control-plane

# appsettings.Development.json의 ConnectionStrings:ControlPlaneDb를 로컬 DB에 맞게 조정하거나
# 환경변수로 덮어쓴다.
export ConnectionStrings__ControlPlaneDb="Host=localhost;Port=5432;Database=hubone_control_plane;Username=hubone;Password=hubone_dev_password"

dotnet run --project src/Hubone.ControlPlane.Api
```

- `ControlPlane:SigningKeySeedBase64` / `ControlPlane:AdminApiKey`를 비워두면 API가 시작 시
  **임시 개발용** Ed25519 키를 생성하고 콘솔에 경고와 함께 seed/public key를 출력한다.
  재시작할 때마다 값이 바뀌므로, Local Agent와 연동 테스트를 하려면 반드시 고정값을
  `ControlPlane:SigningKeySeedBase64` 환경변수로 지정해야 한다 (아래 "Docker Compose" 절 참고).
- 최초 기동 시 (Testing 환경이 아닌 한) `Database.Migrate()`로 스키마를 적용하고,
  Tenant가 하나도 없으면 seed data(데모 병원 1개, Site 1개, `beta` plan, 예시 entitlement, 2단계
  usage 서비스 catalog 9종 + `beta` plan 포함량, 예시 `RateCard`)를 넣는다.
- `https://localhost:{port}/swagger`에서 Swagger UI로 모든 API를 확인/호출할 수 있다.

## Docker Compose로 실행

```bash
cd hubone-control-plane
cp deploy/.env.example deploy/.env
# deploy/.env 값 확인 (로컬 개발 전용 기본값이 이미 채워져 있음 — 운영에는 절대 재사용 금지)

docker compose --env-file deploy/.env -f deploy/docker-compose.yml up --build
```

- API: http://localhost:8080/swagger (개발 편의상 평문 HTTP로 노출됨 — 아래 "운영 배포 시 변경할 값" 참고)
- PostgreSQL: localhost:5432 (`deploy/.env`의 `POSTGRES_*` 값)
- 컨테이너 시작 시 API가 자동으로 마이그레이션을 적용하고 seed data를 넣는다.

### 운영 업데이트 순서와 자동 migration

운영 API는 Testing 환경이 아니면 시작 과정에서 `Database.Migrate()`를 호출한다. 따라서 DB migration을 앱 배포 뒤 별도로 적용하는 순서는 성립하지 않는다.

1. 운영 DB와 artifact 저장소를 백업하고, 격리된 환경에 복구해 백업을 실제로 읽을 수 있는지 확인한다.
2. 새 버전의 migration을 검토한다. additive migration이면 이전 앱 버전이 새 schema에서 기동하고 주요 경로를 처리하는지 사전 확인한다.
3. 새 버전을 시작한다. API startup이 migration을 적용한 뒤 seed와 요청 처리를 시작한다.
4. health check와 핵심 API를 확인한다.
5. 문제가 생기면 이전 앱 버전으로 돌아가기 전에 새 schema 호환성을 확인한다. 이전 버전이 호환되지 않는 migration이면 새 앱만 되돌리지 말고, 쓰기를 멈춘 뒤 백업 DB와 artifact를 함께 복구하고 이전 앱을 시작한다. DB를 되돌리면 migration 뒤 생성된 데이터가 사라질 수 있으므로 복구 시점을 정하고 검증한다.

새 앱을 되돌리는 절차에는 **migration 뒤 schema에서 이전 앱이 그대로 동작하는지** 확인하는 단계가 포함되어야 한다. EF migration의 `Down` 메서드가 있다는 사실만으로 자동 rollback을 안전하다고 간주하지 않는다.

현재 HuboneChart 분리 이전 앱 버전은 `UpdatePlanService`에서 제품을 구분하지 않는다. schema 변경 자체는 nullable 필드와 기본값 컬럼 추가라 구버전의 기존 쿼리와 쓰기를 막지 않지만, 활성 배포된 HuboneChart가 남아 있으면 구버전 Updater에 제시될 수 있다. 앱을 되돌리기 전에 HuboneChart 배포를 회수해 구버전 plan에서 제외하고, 구버전 시작 후 서버용 update-plan이 HuboneServer만 반환하는지 확인한다.

## 완전히 새 기기에 설치 (운영 배포)

완전히 백지 상태의 Ubuntu 22.04/24.04 기기에 중앙 Control Plane을 설치하는 경우 `deploy/install.sh`가
아래 과정을 자동화한다: 시스템 패키지 업데이트, Docker 설치, (선택) ufw 방화벽, `deploy/.env` 생성
+ **운영용 Ed25519 서명 키/Admin API key/DB 비밀번호를 실제로 새로 생성**해서 채워 넣기, `docker compose
up`, (선택) nginx + Let's Encrypt TLS 리버스 프록시까지.

```bash
git clone <이 저장소> hubone-control-plane
cd hubone-control-plane

# HTTP(8080)만 열고 TLS는 나중에 직접 붙일 경우
./deploy/install.sh

# 도메인이 있고 바로 TLS까지 끝내고 싶은 경우 (권장)
./deploy/install.sh --domain control-plane.example.com --email ops@example.com

# ufw 방화벽까지 스크립트가 설정하게 하려면 (OpenSSH + 80/443만 허용)
./deploy/install.sh --configure-ufw --domain control-plane.example.com --email ops@example.com
```

**키/비밀값 생성 방법**: `Hubone.ReleaseTool`에 DB/네트워크 없이 동작하는 `keygen` 서브커맨드를 추가해
사용한다(`dotnet run --project src/Hubone.ReleaseTool -- keygen`) — entitlement 서명 키와 update
manifest 서명 키 두 쌍을 그 자리에서 생성해 `deploy/.env`에 정확한 변수명으로 채워 넣는다. **반복 실행해도
안전**하다 — `deploy/.env`에 이미 `.env.example`이 아닌 실제 값이 들어있는 항목은 절대 덮어쓰지 않고,
아직 개발용 placeholder로 남아있는 항목만 교체한다(이 동작은 `replace_if_still_placeholder` 함수 하나로
구현되어 있다).

설치가 끝나면 `deploy/backup-db.sh`를 `crontab`에 등록하는 것을 권장한다(스크립트가 crontab을 직접
건드리지는 않는다 — 설치 스크립트 마지막 출력에 등록할 줄이 그대로 나온다).

## Cloudflare Tunnel로 노출하기

nginx+certbot(인바운드 80/443을 직접 받는 전통적인 방식) 대신, **인바운드 포트를 하나도 열지 않고**
Cloudflare Tunnel로 외부에 노출하는 방법이다. `cloudflared`가 서버에서 Cloudflare로 아웃바운드
연결만 만들고, TLS는 Cloudflare 엣지가 담당한다 — 공인 IP도, 방화벽 인바운드 규칙도 필요 없다.

### 아키텍처

```
사용자 브라우저 --(HTTPS)--> Cloudflare 엣지 --(터널, 아웃바운드)--> cloudflared 컨테이너
                                                                       (network_mode: host)
                                                                            │
                                                                            ▼
                                                              nginx :80 (호스트, TLS 없음)
                                                                   /metrics 차단, 대용량 body 허용
                                                                            │
                                                                            ▼
                                                              api 컨테이너 127.0.0.1:8080
```

nginx를 굳이 계속 거치는 이유: `/metrics` 외부 차단과 진단 번들 업로드용 대용량 body 허용을
이미 nginx 템플릿이 갖고 있어서(Cloudflare WAF 규칙으로 새로 만드는 대신) 그대로 재사용한다.
`cloudflared`는 nginx 없이 `api` 컨테이너에 직접 붙을 수도 있지만, 그러면 이 두 보호장치를
Cloudflare 쪽에서 따로 설정해야 한다.

### 1) Cloudflare 쪽 설정 (Cloudflare Zero Trust 대시보드)

1. **Networks → Tunnels → Create a tunnel** → 이름 지정 → **Docker** 선택
2. 나오는 `docker run cloudflare/cloudflared:latest tunnel run --token <토큰>` 명령에서
   `<토큰>` 부분만 복사해둔다(이 리포지토리는 그 토큰을 `docker compose`로 실행하는 쪽을 쓴다).
3. **Public Hostname** 탭에서 도메인/서브도메인을 추가하고, **Service**를 `HTTP://localhost:80`으로
   지정한다 — nginx가 듣는 포트다. (nginx 없이 직접 붙이려면 `HTTP://localhost:8080`.)

### 2) 서버 쪽 설정

**새 기기에 처음 설치하는 경우** — `install.sh`가 한 번에 처리한다:
```bash
./deploy/install.sh --cloudflare-tunnel-token <1번에서 받은 토큰> --domain control-plane.example.com
```
`--domain`은 nginx `server_name` 값으로만 쓰이고(요청 헤더 검증용), 생략해도 동작한다.
certbot은 이 흐름에서 아예 실행되지 않는다(Cloudflare가 TLS를 담당하므로).

**이미 nginx 없이 떠 있는 서버에 나중에 추가하는 경우** (기존 설치를 되돌릴 필요 없음):
```bash
git pull
CLOUDFLARE_TUNNEL_TOKEN=<토큰> ; \
  if grep -qE '^CLOUDFLARE_TUNNEL_TOKEN=' deploy/.env; then \
    sed -i "s|^CLOUDFLARE_TUNNEL_TOKEN=.*|CLOUDFLARE_TUNNEL_TOKEN=$CLOUDFLARE_TUNNEL_TOKEN|" deploy/.env; \
  else \
    echo "CLOUDFLARE_TUNNEL_TOKEN=$CLOUDFLARE_TUNNEL_TOKEN" >> deploy/.env; \
  fi

sudo apt-get install -y nginx
sed "s/__DOMAIN__/_/g" deploy/nginx/hubone-control-plane.conf.template | \
  sudo tee /etc/nginx/sites-available/hubone-control-plane > /dev/null
sudo ln -sf /etc/nginx/sites-available/hubone-control-plane /etc/nginx/sites-enabled/hubone-control-plane
sudo nginx -t && sudo systemctl reload nginx

# api 포트 바인딩이 127.0.0.1로 바뀐 최신 docker-compose.yml을 반영하며 재기동 + cloudflared 기동
docker compose --env-file deploy/.env -f deploy/docker-compose.yml --profile cloudflare up -d --build
```

### 3) 확인

```bash
docker compose -f deploy/docker-compose.yml --profile cloudflare ps    # cloudflared도 running인지
curl -s -o /dev/null -w "%{http_code}\n" https://<Public Hostname>/health
curl -s -o /dev/null -w "%{http_code}\n" https://<Public Hostname>/metrics   # 403이어야 정상(외부 차단)
```

### 참고

- `cloudflared` 서비스는 `docker-compose.yml`에 **profile("cloudflare")로 묶여 있어서** 평소
  `docker compose up -d`로는 뜨지 않는다 — `--profile cloudflare`를 명시하거나 `install.sh`가
  `.env`에 `CLOUDFLARE_TUNNEL_TOKEN`이 있을 때만 자동으로 붙여준다.
- `api` 컨테이너의 포트 바인딩 기본값이 `127.0.0.1`로 바뀌었다(이전엔 `0.0.0.0`으로 인터넷에 그대로
  노출됐었다 — nginx/cloudflared를 앞에 두는 걸 전제로 한 변경). 리버스 프록시 없이 로컬 개발용으로
  8080을 직접 열어야 한다면 `deploy/.env`의 `API_BIND_ADDRESS=0.0.0.0`을 명시적으로 설정해야 한다.
- 토큰을 회전(재발급)하고 싶으면 `install.sh --cloudflare-tunnel-token <새토큰>`을 그대로 다시
  실행하면 된다(재실행해도 안전하게 설계됨 — 다른 값은 안 건드림).

## 서버 시간대

`install.sh`가 호스트 시간대를 기본 **`Asia/Seoul`(KST)** 로 설정하고(`timedatectl set-timezone`,
이미 맞으면 건너뜀), `docker-compose.yml`의 두 컨테이너에도 같은 값을 `TZ` 환경변수로 전달한다
(`deploy/.env`의 `SERVER_TIMEZONE`, 기본값 `Asia/Seoul`). 다른 시간대가 필요하면
`./deploy/install.sh --timezone Asia/Tokyo`처럼 지정한다.

**단, DB에 실제로 저장되는 모든 시각 컬럼(`CreatedAtUtc`, `RequestedAtUtc` 등 전부)은 서버 시간대와
무관하게 항상 UTC다** — 애플리케이션 코드 전체가 `DateTime.UtcNow`만 쓴다는 것을 grep으로 확인했다
(`DateTime.Now`/`DateTime.Today` 사용처는 0건). 이건 의도된 설계다 — 여러 시간대의 병원이 붙을 수
있는 SaaS 구조에서 저장 시각이 서버 로케일에 따라 흔들리면 안 되기 때문이다. `SERVER_TIMEZONE`/`TZ`는
오직 **사람이 보는** 값(컨테이너 로그 타임스탬프, `pg_dump` 실행 시각, crontab 스케줄 해석)에만
영향을 준다. 운영 콘솔/Swagger 응답의 시각 필드는 모두 UTC로 내려오므로, 화면에 KST로 표시하고
싶다면 그건 클라이언트(브라우저) 쪽에서 변환해야 한다 — 지금 Admin UI(`js/util.js`의 `fmtDate`)는
아직 UTC 그대로 표시한다(다음 단계 후보).

## 백업 및 재해복구

로컬 백업(`deploy/backup-db.sh`)과 NAS 오프사이트 반출(`deploy/backup-offsite.sh`) 두 스크립트로
구성된다. 서버 자체가 죽어도 데이터가 남아있으려면 **둘 다** 필요하다 — 로컬 백업만으로는 서버
장애/도난/화재에 무력하다.

### 백업 대상

| 데이터 | 백업 여부 | 방법 |
|---|---|---|
| PostgreSQL (tenant/device/usage/audit/entitlement/진단요청 메타데이터 등) | ✅ | `pg_dump` → `db.sql.gz` |
| `artifacts` 볼륨 (release 아티팩트 + 4단계 진단 번들) | ✅ | 임시 alpine 컨테이너로 볼륨 마운트 후 tar (호스트 마운트 경로를 몰라도 됨) |
| `deploy/.env` (서명 키 2쌍, admin key, DB 비밀번호) | ✅ (조건부) | `BACKUP_ENV_PASSPHRASE_FILE`이 설정된 경우에만 `openssl enc -aes-256-cbc -pbkdf2`로 암호화해서 포함. **평문으로는 절대 백업하지 않는다** |

`deploy/.env`를 백업 대상에서 빼면 안 되는 이유: 서명 키(entitlement/update manifest)가 유실되면
이미 배포된 모든 병원 서버의 entitlement 캐시 검증과 release manifest 서명이 전부 깨져서, 사실상
이 백업만으로는 재해복구가 불가능해진다.

### 설정

`deploy/.env`에 추가:
```bash
# .env 자체를 암호화해서 백업에 포함하려면 (강력 권장) — 패스프레이즈는 리포지토리 밖 파일에 둔다
sudo sh -c 'openssl rand -base64 48 > /etc/hubone-backup-passphrase && chmod 600 /etc/hubone-backup-passphrase'
```
```
BACKUP_ENV_PASSPHRASE_FILE=/etc/hubone-backup-passphrase

# NAS 반출 (rsync-over-ssh) — NAS 쪽에 이 서버 전용 계정/디렉터리를 미리 만들어두고,
# 이 서버에서 NAS로만 쓸 수 있는 전용 SSH 키를 새로 발급해 등록한다(다른 용도 키 재사용 금지).
BACKUP_NAS_SSH_TARGET=hubone-backup@nas.local:/volume1/backups/hubone-control-plane
BACKUP_NAS_SSH_KEY=/home/uwilmsme/.ssh/hubone-backup-nas
BACKUP_NAS_SSH_PORT=22
```

```bash
ssh-keygen -t ed25519 -f ~/.ssh/hubone-backup-nas -N "" -C "hubone-control-plane-backup"
ssh-copy-id -i ~/.ssh/hubone-backup-nas.pub -p 22 hubone-backup@nas.local
```

### crontab 등록

```bash
crontab -e
# 새벽 3시 로컬 백업, 3시 30분 NAS 반출 (SERVER_TIMEZONE 기준 — 기본 KST)
0 3 * * *  /path/to/hubone-control-plane/deploy/backup-db.sh       >> /var/log/hubone-cp-backup.log 2>&1
30 3 * * * /path/to/hubone-control-plane/deploy/backup-offsite.sh  >> /var/log/hubone-cp-backup-offsite.log 2>&1
```

`backup-offsite.sh`는 기본적으로 `--delete` 없이 rsync한다 — 로컬에서 보존기간(`BACKUP_RETENTION_DAYS`,
기본 14일)이 지나 지운 백업이 NAS에서도 같이 삭제되지는 않는다. 로컬-NAS를 완전히 동일하게 유지하고
싶다면 `--mirror`를 명시적으로 줘야 한다(로컬 실수가 NAS 백업까지 지울 수 있음을 이해한 뒤 사용).

### 복구 절차 (아직 실제로 리허설하지 않았다 — 운영 전 반드시 1회 실행해볼 것)

```bash
# 1) DB 복구
gunzip -c db.sql.gz | docker exec -i <postgres_container> psql -U hubone -d hubone_control_plane

# 2) artifacts 볼륨 복구 (새 볼륨에 풀어넣기)
docker run --rm -v hubone-control-plane_hubone_control_plane_artifacts:/data \
  -v $(pwd):/backup alpine tar xzf /backup/artifacts.tar.gz -C /data

# 3) .env 복구
openssl enc -d -aes-256-cbc -pbkdf2 -in env.enc -out deploy/.env -pass file:/etc/hubone-backup-passphrase

# 4) 기동
docker compose --env-file deploy/.env -f deploy/docker-compose.yml up -d
```

**이번 구현에서 하지 않은 것**: 복구 절차 자동화 스크립트, 실제 복구 리허설(운영 배포 전 최소 1회
직접 해보는 것을 강력 권장 — 백업이 있다는 것과 복구가 된다는 것은 별개다), NAS 자체의 스냅샷/보존
정책(그건 NAS 쪽에서 별도 설정), 애플리케이션 시각 필드를 서버 시간대로 변환해 보여주는 UI.

## 모니터링 (Prometheus / Grafana)

지금까지는 Critical 알림이 DB(`UsageAlert`/`UpdateAlert`/`SupportAlert`)에만 쌓이고, 사람이 Admin
콘솔을 직접 열어봐야만 알 수 있었다. `docker-compose.yml`에 Prometheus + Grafana를 추가해 API의
`/metrics`를 스크레이프하고, 외부 알림/대시보드로 이어갈 수 있는 기반을 만들었다.

### 노출되는 지표

`GET /metrics` (`prometheus-net.AspNetCore`)가 자동으로 계측하는 표준 지표
(`http_requests_received_total`, `http_request_duration_seconds`, `dotnet_collection_count_total`,
`process_*` 등)에 더해, 도메인 전용 gauge를 `MetricsUpdaterWorker`(30초 주기, `AdminController.
GetDashboardSummary`와 같은 값)가 갱신한다.

| Gauge | 의미 |
|---|---|
| `hubone_tenants_total` | 등록된 가입병원 수 |
| `hubone_devices_active` / `hubone_devices_revoked` | 활성/회수된 병원 서버 수 |
| `hubone_devices_stale` | 24시간 이상 heartbeat 없는 활성 병원 서버 수 |
| `hubone_usage_alerts_unacknowledged` / `hubone_update_alerts_unacknowledged` / `hubone_support_alerts_unacknowledged` | 단계별 미확인 알림 수 |
| `hubone_diagnostic_requests_pending_approval` / `hubone_remote_actions_pending_approval` | 병원 승인 대기 중인 4단계 요청 수 |

gauge 이름(과 도움말 텍스트)은 `MetricsUpdaterWorker`의 정적 필드로 정의되어 있어, 실제 워커가 아직
한 번도 안 돌았어도(막 기동한 직후, 또는 테스트 환경) `/metrics`에 항상 나타난다 — 값만 0일 뿐이다
(`AdminConsoleApiTests.Metrics_IsExposed_WithDomainGauges`로 검증).

### 접근 방법 — 외부에 노출하지 않는다

- `/metrics`는 인증 없이 열려 있지만, `deploy/nginx/hubone-control-plane.conf.template`이
  `location = /metrics { return 403; }`로 **외부 접근을 막는다** — Prometheus는 nginx를 거치지 않고
  docker 내부망(`api:8080`)으로 직접 스크레이프한다.
- Prometheus(9090)/Grafana(3000) 컨테이너 자체도 `127.0.0.1`에만 포트를 바인딩한다 — 서버 밖에서
  직접 접속할 수 없다. 접근은 SSH 터널로:
  ```bash
  ssh -L 3000:localhost:3000 -L 9090:localhost:9090 <user>@<서버 주소>
  # 이후 로컬 브라우저에서 http://localhost:3000 (Grafana) / http://localhost:9090 (Prometheus)
  ```
- Grafana는 Prometheus 데이터소스가 자동 프로비저닝되어 있다(`deploy/grafana/provisioning/datasources/`)
  — 로그인 후 바로 Explore 탭에서 위 `hubone_*` 지표를 조회할 수 있다. **대시보드 패널/알림 규칙은
  아직 만들지 않았다** — 필요해지면 `deploy/grafana/provisioning/dashboards/`에 JSON을 추가해 같은
  방식으로 프로비저닝하면 된다.

### 이번 구현에서 하지 않은 것

Grafana 알림 규칙(Slack/Telegram/이메일 연동 포함 — 지금은 사람이 대시보드를 열어봐야 안다), 사전
구성된 Grafana 대시보드 패널, Postgres/Docker 자체의 지표(`postgres_exporter`/`cadvisor` 등 별도
exporter 미포함 — 지금은 API 프로세스 지표만), 로그 중앙화(Loki 등 — 지금은 `docker compose logs`뿐).

## Migration 적용 방법

```bash
cd hubone-control-plane
dotnet tool install --global dotnet-ef   # 최초 1회
export PATH="$PATH:$HOME/.dotnet/tools"

# 신규 migration 추가 (모델 변경 시)
dotnet ef migrations add <Name> \
  --project src/Hubone.ControlPlane.Infrastructure \
  --startup-project src/Hubone.ControlPlane.Infrastructure \
  --output-dir Persistence/Migrations

# DB에 적용 (API를 직접 기동하면 Program.cs가 자동으로도 적용한다)
CONTROLPLANE_DB_CONNECTION="Host=localhost;Port=5432;Database=hubone_control_plane;Username=hubone;Password=hubone_dev_password" \
dotnet ef database update \
  --project src/Hubone.ControlPlane.Infrastructure \
  --startup-project src/Hubone.ControlPlane.Infrastructure
```

모델과 마지막 migration이 일치하는지는 `dotnet ef migrations has-pending-model-changes`로 확인했다
(이번 구현 완료 시점 기준 pending 없음). 현재 마이그레이션은 5개다: `InitialCreate`(1단계) →
`AddUsageMetering`(2단계 — Usage 관련 8개 테이블 + `DeviceHeartbeat`의 usage 큐 요약 컬럼 3개 추가) →
`AddSoftwareUpdates`(3단계 — SoftwareRelease/UpdateRing/DeviceUpdatePolicy/Deployment/
DeviceUpdateAttempt/DeviceUpdateCommand/UpdateAlert 7개 테이블 추가) →
`AddSupportDiagnostics`(4단계 — DiagnosticProfile/DiagnosticRequest/DiagnosticBundle/
DiagnosticBundleAccessLog/RemoteActionRequest/SupportAlert 6개 테이블 추가) →
`AddTenantSignupRequests`(가입 신청 접수 — `TenantSignupRequest` 테이블 1개 추가). 모든 마이그레이션이
테이블/컬럼 추가만 있고 삭제 연산이 없다는 것을 `MigrationSafetyTests`가 자동으로 검사한다
(아래 "자동 rollback 가능한 DB 정책" 절 참고).

---

## 흐름: Tenant 생성 → enrollment token 발급 → Local Agent 등록 → heartbeat 확인

모든 예시는 API가 `http://localhost:8080`에서 떠 있고, 운영자 API key가
`dev-admin-key-change-me`라고 가정한다 (`deploy/.env.example` 기본값).

```bash
BASE=http://localhost:8080
ADMIN_KEY=dev-admin-key-change-me

# 1) Tenant(병원) 생성
TENANT_ID=$(curl -s -X POST "$BASE/api/admin/tenants" \
  -H "X-Hubone-Admin-Api-Key: $ADMIN_KEY" -H "Content-Type: application/json" \
  -d '{"name":"서울프라임치과"}' | jq -r .id)

# 2) Site(지점) 생성
SITE_ID=$(curl -s -X POST "$BASE/api/admin/tenants/$TENANT_ID/sites" \
  -H "X-Hubone-Admin-Api-Key: $ADMIN_KEY" -H "Content-Type: application/json" \
  -d '{"name":"본원"}' | jq -r .id)

# 3) 1회용 enrollment token 발급 (기본 60분 유효)
TOKEN=$(curl -s -X POST "$BASE/api/admin/sites/$SITE_ID/enrollment-tokens" \
  -H "X-Hubone-Admin-Api-Key: $ADMIN_KEY" | jq -r .token)

# 4) Local Agent 등록 (병원 서버에서 실행되는 것을 흉내)
curl -s -X POST "$BASE/api/devices/enroll" -H "Content-Type: application/json" \
  -d "{\"enrollmentToken\":\"$TOKEN\",\"hostname\":\"clinic-server-1\",\"deviceType\":\"Server\"}"
# 응답의 deviceId / deviceCredential을 Local Agent의 credential 저장 파일에 기록 (아래 참고)

# 5) heartbeat (Local Agent가 20분마다 자동 전송하는 것과 동일)
curl -s -X POST "$BASE/api/devices/heartbeat" \
  -H "X-Hubone-Device-Id: <deviceId>" -H "X-Hubone-Device-Credential: <deviceCredential>" \
  -H "Content-Type: application/json" -d '{"healthStatus":"Healthy"}'

# 6) 운영자 화면에서 확인
curl -s "$BASE/api/admin/tenants/$TENANT_ID/devices" -H "X-Hubone-Admin-Api-Key: $ADMIN_KEY"
```

### Local Agent를 실제로 설치하는 경우

1. `dotnet publish src/Hubone.LocalAgent -c Release -o /opt/hubone-agent` (병원 서버에서, 또는 빌드 후 배포)
2. `deploy/systemd/hubone-agent.service`를 `/etc/systemd/system/`에 복사 (파일 안 주석에 설치 절차 전체 포함)
3. `deploy/local-agent/environment.example`을 `/etc/hubone-agent/environment`로 복사 후
   `ControlPlaneBaseUrl`, `SigningPublicKeyBase64`(Control Plane 운영자가 out-of-band로 전달)를 채운다
4. 3번 단계에서 발급한 enrollment token 원문을 `/etc/hubone-agent/enrollment-token.txt`에 저장
5. `systemctl enable --now hubone-agent.service`
6. Local Agent가 기동하며 토큰으로 자동 enroll → credential을
   `/etc/hubone-agent/device-credential.json`에 저장(파일 권한 `rw-------`) →
   토큰 파일 삭제(1회용 보장) → 20분 간격 heartbeat 시작 (2단계: 60초 간격 usage 큐 동기화도 함께 시작)

---

## Entitlement 갱신과 오프라인 캐시 동작 방식

1. Local Agent는 기동 시 및 이후 24시간마다(`EntitlementRefreshIntervalSeconds`) `GET /api/devices/entitlement`를 호출한다.
2. API는 Tenant의 Subscription + FeatureEntitlement 레코드로부터 raw feature map과 만료 시각을 계산하고
   (`EntitlementIssuer`), 그 payload를 Ed25519로 서명해 반환한다(`SignedEntitlement`).
3. Local Agent는 응답을 받는 즉시 서명을 **다시 검증**하고(`EntitlementCacheStore.Verify`), 검증에
   실패하면 절대 캐시하지 않고 이전 캐시를 그대로 유지한다.
4. 검증에 성공하면 캐시 파일(`EntitlementCacheFilePath`)에 저장한다. 파일을 읽을 때도 매번 서명을
   재검증하므로, 캐시 파일이 디스크에서 변조되어도 무효 취급된다.
5. **오프라인 판단 로직은 API와 Local Agent가 절대 따로 구현하지 않는다.** 둘 다
   `Hubone.Shared.Entitlements.EntitlementEvaluator.Evaluate(features, expiresAtUtc, gracePeriod, now)`
   라는 동일한 순수 함수를 사용한다.
   - `now <= expiresAtUtc` → `Active` (구독 기능 그대로)
   - `expiresAtUtc < now <= expiresAtUtc + gracePeriod` (기본 30일) → `Grace` (구독 기능 유지, 상태만 `Grace`로 표시)
   - 그 이후 → `Expired` (구독형 기능 전부 off)
   - **어느 상태든 `core.local_operations`는 항상 `true`로 강제된다.**
6. 인터넷이 끊기면 Local Agent는 새 payload를 받지 못할 뿐, 마지막으로 검증에 성공해 저장해 둔
   캐시를 계속 읽어 `EntitlementEvaluator`로 재평가한다 — 중앙 API가 완전히 죽어도 최소 grace
   기간(기본 30일)까지는 구독 기능이 유지되고, 그 이후에도 로컬 핵심 기능은 절대 잠기지 않는다.

---

## 인증 모델

- **운영자 API**: `X-Hubone-Admin-Api-Key` 헤더 + `IAdminAuthorizationService` (현재
  구현체는 고정 API key 비교). 인터페이스만 교체하면 OAuth/관리자 계정 시스템으로 전환 가능.
- **Device API**: `X-Hubone-Device-Id` + `X-Hubone-Device-Credential` 헤더. `enroll`만 익명 허용
  (엔롤 토큰이 곧 1회용 인증 수단). 나머지 엔드포인트는 credential 해시 일치 + `EnrollmentStatus == Active`를
  모두 요구한다(정책 `ActiveDeviceOnly`) — credential 자체가 틀리면 401, 맞지만 revoke된 경우 403으로
  구분된다.
- enrollment token과 device credential은 **원문을 절대 DB에 저장하지 않고 SHA-256 해시만 저장**한다
  (`SecretHasher`). 초기 MVP는 고엔트로피 랜덤 secret 기반이며, `IAdminAuthorizationService`처럼
  향후 mTLS/디바이스 인증서로 교체하기 쉽도록 인증 판단을 핸들러 계층에 모아뒀다.

---

## 운영 콘솔 (Admin UI)

Swagger만으로 운영하기 번거로운 일상 작업(가입병원 등록, 병원 서버 상태 확인, 진단 요청, 원격조치,
릴리스 발행)을 위한 정적 웹 UI. 별도 프론트엔드 빌드체인 없이 `Hubone.ControlPlane.Api/wwwroot/admin/`
아래 바닐라 HTML/CSS/JS로 구현했고, HUBONE 직원포털(`macai/deskchat/static/portal/`)의 색상·컴포넌트
패턴(`.p-header`/`.p-card`/`.p-tabs`/`.pill` 배지 등)을 그대로 이식해 톤을 맞췄다.

**접속**: API가 뜬 상태에서 `http://localhost:8080/admin/` (Swagger와 같은 호스트, 별도 포트 없음).

**용어**: 화면에서는 코드의 `Tenant`/`Device`를 각각 **가입병원**/**병원 서버**로 표기한다 — `Device`는
물리적 PC가 아니라 "병원 현장에 설치된 HUBONE 서버(우분투) 한 대"를 뜻하며, SaaS 입장에서는 이것이
곧 그 병원의 클라이언트다(`DeviceType.WindowsClient`는 향후 직원 PC까지 확장하기 위해 이미 열어둔
값이고 아직 미사용).

**인증**: 아직 세션/로그인 시스템이 없어, 최초 진입 시 `X-Hubone-Admin-Api-Key` 값을 입력하면
`localStorage`에 저장해두고 이후 모든 API 호출에 자동으로 첨부한다(`js/auth.js` 한 파일에 격리 —
나중에 실제 로그인/OAuth로 바꿀 때 이 파일만 교체하면 된다). 정적 파일 자체는 인증 없이 서빙되지만
(`app.UseStaticFiles()`), 데이터 조회/변경은 전부 Admin API key 없이는 401이라 안전하다.

**화면 구성**:

| 메뉴 | 내용 |
|---|---|
| 대시보드 | 가입병원/병원 서버 수, 24시간 이상 연락 끊긴 서버, 미확인 알림(사용량/업데이트/원격지원), 승인 대기 중인 진단·원격조치 건수 |
| 가입병원 | 목록/검색/등록, 상세 화면 안에 지점·병원 서버·사용량·entitlement·원격지원 서브탭 |
| 요금 정책 | 서비스 카탈로그(신규 과금 항목 추가/수정)·플랜 기본 포함량·Rate Card(생성/발행/은퇴) 관리 |
| 업데이트 | 릴리스 등록(artifact 업로드)/발행/철회, 배포 Ring 관리, 배포 이력(일시정지/재개/취소) |
| 감사 로그 | 전체 또는 특정 가입병원 기준 AuditLog 조회 |

가입병원 상세의 "병원 서버" 탭에서 지점별 1회용 등록 토큰을 발급하고, 서버 클릭 시 heartbeat 이력과
회수(revoke) 버튼이 있는 상세 화면으로 이동한다. "원격지원" 탭에서 진단 요청/원격조치를 생성하면
병원 승인 전까지는 4단계 설계대로 어떤 수집·실행도 시작되지 않는다 — 이 화면은 요청을 "만들기"만
할 뿐, 승인은 여전히 병원 쪽 HUBONE 앱(Local UI)에서만 이뤄진다.

**이번 구현에서 추가한 백엔드 엔드포인트** (UI가 필요로 해서 새로 만든 것, 그 외는 기존 Admin API 재사용):
- `GET /api/admin/tenants` — 가입병원 목록(검색, 지점/서버 수 포함)
- `GET /api/admin/dashboard-summary` — 대시보드 요약 집계
- `DeviceSummaryResponse.SiteId` 필드 추가 — UI가 병원 서버 목록에서 바로 진단 요청을 만들 때 지점을 알아야 하기 때문

**실시간 갱신**: 대시보드 화면은 20초마다 자동으로 다시 조회해 그린다(`views/dashboard.js`가
`setInterval`을 걸고, `router.js`가 다른 라우트로 이동할 때 정리 함수를 호출해 타이머를 정리한다).
그리고 로그인해 있는 동안은 어느 화면에 있든 30초마다 `dashboard-summary`를 조회해 네비게이션의
"대시보드" 항목에 승인 대기 건수 배지를 띄운다(`app.js`의 `startNavBadgePolling`). 둘 다 WebSocket 없이
단순 폴링이다 — 이 규모에서는 충분하다고 판단했다. 가입병원 상세의 사용량/업데이트/원격지원 서브탭은
아직 탭 진입 시 1회 조회만 한다(다음 단계 후보).

**다음 단계로 남긴 것**: 실제 로그인/세션(OAuth), 사용량/업데이트/원격지원 서브탭의 자동 갱신,
알림 목록 자체를 클릭해 상세로 이동하는 기능(지금은 숫자만 표시).

## 가입 신청 접수 (셀프서비스 신청 → 운영자 승인)

지금까지 새 가입병원은 운영자가 admin API를 직접 호출해서만 만들 수 있었다. 병원이 스스로 신청할 수
있는 공개 페이지를 추가했다 — 다만 **"신청 접수"까지만 셀프서비스이고, 실제 활성화는 항상 운영자
승인을 거친다.** 신원 확인이나 구독 계약 없이 아무나 즉시 Tenant를 만들 수 있게 하는 완전 자동 가입은
의도적으로 하지 않았다.

### 흐름

```text
[병원 담당자] http://<서버>/signup/ 접속 → 병원명/담당자/이메일/연락처/메시지 입력 → 제출
             → POST /api/public/signup (인증 없음, IP당 5회/시간 rate limit, 허니팟 스팸 방지)
             → TenantSignupRequest(Status=Pending) 생성. 이 시점엔 Tenant/Site/token 전혀 안 만들어짐.

[운영자] Admin 콘솔 "가입 신청" 탭 (또는 GET /api/admin/signup-requests?status=Pending)
       → 신청 내용 검토
       → 승인: POST .../approve → Tenant + Site("본원") + enrollment token을 한 번에 생성,
                토큰 원문은 이 응답에서 딱 한 번만 노출(기존 토큰 발급 API와 동일한 원칙) →
                운영자가 안전한 채널로 병원에 전달
       → 거부: POST .../reject { reason } → Status=Rejected, 아무 것도 생성되지 않음
```

### 스팸/남용 방지

- **Rate limiting**: `api/public/signup`은 IP당 시간당 5회로 제한된다(`AddPolicy("signup", ...)`,
  `System.Threading.RateLimiting`의 `FixedWindowLimiter`를 IP로 파티션). 초과하면 `429`.
  전역 카운터가 아니라 IP별이라 한 명의 남용이 다른 병원의 정상 신청을 막지 않는다.
- **허니팟**: 신청 폼에 `website`라는, 사람 눈에는 안 보이는 필드가 하나 숨어 있다. 봇이 이걸
  채워서 제출하면 서버는 아무 것도 저장하지 않지만 정상 응답처럼 보이게 돌려준다(봇이 "막혔다"는
  신호를 얻지 못하게).
- 서버 쪽에서도 필수 필드/이메일 형식/길이 제한을 다시 검증한다(클라이언트 검증은 우회 가능하므로).
- 제출자의 IP는 원문이 아니라 해시만 `TenantSignupRequest.SubmitterIpHash`에 남긴다.

### 감사 로그 및 지표

`tenant_signup_request.submitted/approved/rejected`가 `AuditLog`에 남고, 승인 시점에는 기존
`tenant.created`/`site.created`/`enrollment_token.issued`도 함께 기록된다(승인 = 이 세 액션을
한 트랜잭션처럼 묶어서 실행하는 것과 같다). 대시보드/네비게이션 배지, `hubone_signup_requests_
pending_approval` Prometheus gauge에도 승인 대기 건수가 반영된다("모니터링" 절 참고).

---

## 2단계: 사용량 계량 · 월 한도 · 과금 원장

### 데이터 흐름 개요

```text
[HUBONE 앱 / 메시징·AI 연동 모듈]
   │ POST /local/usage/authorize  (사용 전 판단, 항상 로컬에 먼저 묻는다)
   ▼
[Local Agent]
   │ 온라인이면 → 중앙 POST /api/devices/usage-authorizations 로 즉시 위임 (최신 소비량 기준)
   │ 실패/오프라인이면 → 캐시된 usage policy + 로컬 큐 미확정분으로 자체 판단
   ▼
[호출부가 실제로 기능을 사용 (또는 실패/취소)]
   │ POST /local/usage/report/{authorizationId}  (성공/실패/취소 보고)
   ▼
[Local Agent 로컬 SQLite 큐] → 60초 간격으로 → POST /api/devices/usage-events/batch (EventId 기준 idempotent)
   ▼
[중앙 UsageEvent 원장] → UsageMonthlySummary 갱신 → 임계치 넘으면 UsageAlert 생성
```

### 서비스 카탈로그와 정책 병합

`UsageServiceCatalog`(서비스 정의, DB 기반이라 배포 없이 서비스 추가 가능) +
`UsagePlanAllowance`(plan 기본 포함량) + `TenantUsagePolicy`(병원별 override, nullable 필드는
plan 기본값을 그대로 씀)를 `UsagePolicyResolver`가 병합해 하나의 `UsagePolicySnapshot`을 만든다.
이 값이 Device API `GET /api/devices/usage-policy` 응답이자 Local Agent 오프라인 캐시의 기준이다.

### 사용 전 권한 판단(Usage Authorization)과 사후 확정의 분리

요구사항대로 "판단"과 "확정 과금"을 분리했다.

1. `POST /local/usage/authorize` (또는 온라인 경로에서는 중앙의 `POST /api/devices/usage-authorizations`)가
   먼저 `UsageAuthorization` 판단 레코드를 만든다 — 아직 과금 원장에는 아무것도 안 남는다.
2. 호출부가 실제로 기능을 사용해보고 성공/실패/취소 결과를 `POST /local/usage/report/{authorizationId}`로 보고한다.
3. 그때 비로소 `UsageEvent`가 생성된다. **`Outcome: Failed`/`Cancelled`는 `Status: Rejected`/`Cancelled`로
   저장되어 `UsageMonthlySummary.ConsumedQuantity`에 전혀 반영되지 않는다** — 실패한 외부 API 호출이
   과금되지 않는다.
4. 판단 로직(`Hubone.Shared.Usage.UsageAuthorizationEvaluator`)은 순수 함수 하나를 중앙 API와
   Local Agent가 그대로 공유한다 (entitlement의 `EntitlementEvaluator`와 동일한 설계 원칙).

### 오프라인 정책 차등 — "중앙이 대신 결제하는 기능"은 접속이 끊기면 막는다

`UsageServiceCatalog.SupportsOfflineAllowance`가 이 구분을 담당한다.

- **`SupportsOfflineAllowance = true`** (예: SMS/LMS, 진단 로그 보관): 중앙 접속이 끊겨도
  포함량 잔여분 + `OfflineEmergencyAllowance`(작은 비상 한도) 안에서는 `ApprovedOffline`으로 계속 쓸 수 있다.
- **`SupportsOfflineAllowance = false`** (seed 기본값: `ai.stt.seconds`, `ai.llm.*_tokens`,
  `messaging.mms.count`, `messaging.alimtalk.count`, `messaging.whatsapp.template.count` — 전형적으로
  "중앙이 대신 결제해서 중계"하는 유형): 중앙 접속이 끊기면 잔여 포함량이 남아있어도 **무조건 `Denied`**
  (`OFFLINE_NOT_SUPPORTED_FOR_SERVICE`)다. `core.local_operations`는 이 판단과 완전히 무관하게 항상 유지된다.
- 병원이 **자체 API key로 직접** 클라우드 AI/메시징을 호출하는 경우는 애초에 이 Control Plane
  authorization을 거치지 않는다 — 그 판단/과금은 이 시스템의 책임이 아니다. 이 구분(중앙 대납 vs
  병원 자체 구독)은 **HUBONE 클라이언트 쪽 구현이 최종적으로 결정**하지만, 서버는 위 플래그로 "중앙이
  대납하는 경로"만 오프라인에서 차단할 수 있는 구조를 이미 제공한다.

### Local Agent 로컬 큐 (SQLite, 메모리 큐 아님)

`Hubone.LocalAgent.Usage.UsageQueueStore`가 `usage-queue.db`(SQLite, WAL 모드)에 두 테이블을 관리한다.

- `usage_queue`: 이벤트 자체. **`Status`**(Accepted/Rejected/Cancelled — 서버로 나가는 업무적 결과)와
  **`QueueState`**(Queued/Sent/Acknowledged/RetryScheduled/PermanentlyRejected/Cancelled — 이 행의
  로컬 전송 생애주기)를 별도 컬럼으로 분리해, "무엇을 서버에 보고할지"와 "이 전송 자체가 지금
  어디까지 갔는지"를 혼동하지 않는다.
- `pending_authorizations`: `/local/usage/authorize`가 만든 판단을 `/local/usage/report`가 찾아
  실제 이벤트로 바꿀 때까지의 짧은 연결고리.
- 전송 실패한 배치는 항목 단위 attempts 기반 지수 backoff로 `RetryScheduled` 처리된다. 한 이벤트가
  중앙에서 최종 거부(`PermanentlyRejected`)돼도 나머지 배치 항목의 전송을 막지 않는다.
- `authorizationId → EventId`는 `DeterministicGuid.FromName`으로 결정적으로 파생된다 — `/local/usage/report`가
  네트워크 재시도로 여러 번 불려도 항상 같은 `EventId`가 나와 중앙의 idempotent ingestion과 자연스럽게 맞물린다.
- 큐 길이/가장 오래된 미전송 시각/마지막 동기화 성공 시각은 20분 heartbeat에 함께 실려 운영자가 볼 수 있다.
- `UsageQueueMaxPendingItems`(기본 20,000)를 넘으면 새 usage 기록만 거부하고 로그를 남긴다 —
  `core.local_operations`를 비롯한 로컬 핵심 기능은 전혀 영향받지 않는다.

### API 요약 (2단계 신규)

```text
# Device API (device credential 인증)
POST /api/devices/usage-events/batch                          # EventId 기준 idempotent
GET  /api/devices/usage-policy
POST /api/devices/usage-authorizations
POST /api/devices/usage-authorizations/{id}/complete
POST /api/devices/usage-authorizations/{id}/cancel

# Local Agent loopback 전용 (127.0.0.1:7089 기본값 — 외부 노출 금지)
POST /local/usage/authorize
POST /local/usage/report/{authorizationId}

# 운영자 API (admin API key 인증)
GET  /api/admin/tenants/{tenantId}/usage/summary               # 포함량/초과분/추정비용(Estimated)
GET  /api/admin/tenants/{tenantId}/usage/events
GET  /api/admin/tenants/{tenantId}/usage/policies
PUT  /api/admin/tenants/{tenantId}/usage/policies/{serviceCode}
GET  /api/admin/tenants/{tenantId}/usage/alerts
POST /api/admin/tenants/{tenantId}/usage/adjustments            # 별도 ManualAdjustment 이벤트, 원장 미수정
POST /api/admin/tenants/{tenantId}/portal-api-keys              # 병원 포털용 키 발급(2단계 인증 경계)

# 병원 포털 API (TenantPortalApiKey 인증 — Tenant 자기 범위만)
GET /api/portal/usage/current
GET /api/portal/usage/history?months=3
GET /api/portal/usage/limits
```

### 사용량 흐름 예시

**1) 온라인 상태에서 SMS 1건**
```bash
DEVICE_ID=<enroll 응답의 deviceId>
CRED=<enroll 응답의 deviceCredential>

AUTH=$(curl -s -X POST "$BASE/api/devices/usage-authorizations" \
  -H "X-Hubone-Device-Id: $DEVICE_ID" -H "X-Hubone-Device-Credential: $CRED" \
  -H "Content-Type: application/json" \
  -d '{"serviceCode":"messaging.sms.count","requestedQuantity":1}')
# => {"decision":"Approved","approvedQuantity":1,"isOfflineDecision":false, ...}
AUTH_ID=$(echo "$AUTH" | jq -r .authorizationId)

# 실제 SMS 발송 성공 후 확정 보고
curl -s -X POST "$BASE/api/devices/usage-authorizations/$AUTH_ID/complete" \
  -H "X-Hubone-Device-Id: $DEVICE_ID" -H "X-Hubone-Device-Credential: $CRED" \
  -H "Content-Type: application/json" -d '{"actualQuantity":1,"outcome":"Succeeded"}'
```

**2) SaaS 장애 중 SMS 1건** — Local Agent가 대신 판단(로컬 `/local/usage/authorize`를 썼다면):
중앙 연결 실패 → 캐시된 policy로 오프라인 평가 → `messaging.sms.count`는
`SupportsOfflineAllowance=true`이므로 잔여 포함량 또는 emergency allowance 안에서 `ApprovedOffline`.
`/local/usage/report`로 보고하면 로컬 SQLite 큐에 `Queued`로 쌓이고, core.local_operations·PBX·예약표는
전혀 영향받지 않는다.

**3) 한도 초과 요청** — 포함량+overage까지 소진된 상태에서 요청하면 `hardLimit` 설정에 따라
`Denied`(`INCLUDED_QUANTITY_EXCEEDED_NO_OVERAGE`) 또는 `RequiresApproval`(`HARD_LIMIT_EXCEEDED_REQUIRES_APPROVAL`)이
반환된다. 오프라인이면서 emergency allowance까지 소진됐다면 `Denied`(`OFFLINE_EMERGENCY_ALLOWANCE_EXCEEDED`)이고,
이때 `UsageOfflineEmergencyAllowanceExceeded` AuditLog + `OfflineAllowanceExceeded` UsageAlert가 함께 남는다.

**4) 통신 복구 후 재전송** — `UsageQueueSyncWorker`가 60초 간격으로 `Queued`/`RetryScheduled` 항목을
생성 순서대로(`ORDER BY CreatedAtUtc`) 배치 전송한다. 응답의 `AcceptedEventIds`/`AlreadyExistedEventIds`는
`Acknowledged`로, `Rejected`는 개별적으로 `PermanentlyRejected`로 마크되어 나머지 배치를 막지 않는다.
같은 이벤트가 재시도로 여러 번 전송돼도 `EventId` unique 인덱스 덕분에 원장에는 한 번만 반영된다.

### 요금 정책 관리 (서비스 카탈로그 / 플랜 기본값 / Rate Card)

처음에는 이 세 가지가 전부 `SeedData.cs`에만 하드코딩되어 있어서 바꾸려면 코드 수정 + 재배포가
필요했다. Admin API/콘솔("요금 정책" 탭)로 관리할 수 있게 만들었다 — **병원별 override**(`TenantUsagePolicy`,
`/api/admin/tenants/{tenantId}/usage/policies/*`)는 이미 1단계부터 API가 있었지만, 그 위 단계(플랜
자체의 기본값, 서비스 카탈로그, 단가표)는 이번에 추가됐다.

```
① 서비스 카탈로그   "무엇을 계량 대상으로 할 것인가"        GET/POST/PUT  /api/admin/usage-catalog
② Feature Entitlement "그 기능을 이 병원이 쓸 수 있는가"     PUT /api/admin/tenants/{id}/entitlements/{code}  (1단계부터 있음)
③ Plan Allowance     "플랜 기본 포함량/한도"                GET/PUT/DELETE /api/admin/usage-plans/{planCode}/{serviceCode}
   Tenant 정책override "병원별 예외"                         GET/PUT /api/admin/tenants/{id}/usage/policies/*  (2단계부터 있음)
④ Rate Card          "단가 — 추정 비용 표시 전용, 실제 청구 아님"  POST /api/admin/rate-cards, .../activate, .../retire
```

- **서비스 카탈로그는 DB 테이블이라 배포 없이 즉시 반영된다.** `UsagePolicyResolver`가 캐시 없이
  매 요청마다 DB를 직접 읽는다(`AiSttSeconds` 같은 상수는 seed 기본값/오타 방지용일 뿐, 실제 판단
  기준은 항상 DB). `ServiceCode`는 `UsageEvent`/`RateCardItem` 등에서 계속 자연키로 참조되므로
  삭제 API는 없다 — 그만 쓰게 하려면 `defaultEnabled: false`로 끈다.
- **플랜(Plan)에는 별도 마스터 테이블이 없다.** `PlanCode` 문자열 하나로 `UsagePlanAllowance` 행들을
  묶는 것 자체가 "플랜 정의"다 — `Subscription.PlanCode`도 같은 문자열을 참조한다. 그래서 "새 플랜
  만들기"는 그냥 새로운 `planCode`로 `PUT /api/admin/usage-plans/{새코드}/{serviceCode}`를 호출하는
  것과 같다.
- **Rate Card는 항상 `Draft`로 생성되고, `/activate`를 호출해야 `Active`가 된다**(실수로 바로 적용되는
  것 방지). 발행 시 기존에 `Active`였던 카드는 자동으로 `Retired` 처리된다 — "Active는 최대 1개"를
  항상 보장해야, 운영자 화면의 추정 비용 계산이 "최신 Active 하나"를 신뢰하고 조회할 수 있다
  (`AdminUsageController.GetSummary`가 이 가정에 의존함 — `ActivatingNewRateCard_RetiresThePreviouslyActiveOne`
  테스트로 고정해둠). **여전히 실제 결제/청구서 발행과는 무관** — PG 연동은 범위 밖이다.

**다음 단계로 남긴 것**: 실제 결제/청구 연동, Rate Card 변경 이력의 "지난달엔 얼마였는지" 조회 화면
(지금은 `GET /api/admin/rate-cards`로 전체 목록은 보이지만 "이 기간엔 이 카드가 적용됐다"는 계산은
안 함), 서비스 카탈로그 삭제(현재는 의도적으로 없음 — 위 이유 참고).

---

## 3단계: 안전한 원격 서버 업데이트 및 자동 rollback

### 핵심 안전 원칙 요약

1. **hubone.service와 Updater는 완전히 다른 프로세스다.** HUBONE 앱은 자기 파일을 절대 고치지 않는다.
2. **중앙은 서명된 plan만 준다. 실행은 항상 병원 서버가 한다.** 중앙이 병원 장비에 접속하는 경로는 없다.
3. **파일을 덮어쓰지 않는다.** immutable release 디렉터리(`/opt/hubone/releases/{version}`)를
   완전히 준비한 뒤 `current`/`previous` 심볼릭 링크만 원자적으로 바꾼다.
4. **자동 배포되는 migration은 반드시 backward-compatible해야 한다.** 파괴적 변경은 이 시스템의
   자동 rollback 대상이 아니다 — 별도 수동 승인 절차(expand/contract, 2회 이상 릴리스에 걸쳐)로 처리한다.

### 디렉터리 구조 (병원 서버)

```text
/opt/hubone/
  releases/{version}/           # 완전히 준비된 릴리스. current가 여기를 가리킨다.
  staging/{version}/            # 다운로드 직후, 검증 전 임시 준비 공간.
  current -> releases/1.0.1     # 심볼릭 링크. hubone.service가 항상 이 경로로 실행됨.
  previous -> releases/1.0.0    # 직전 정상 버전 — 자동 rollback 대상.
  shared/
    appsettings.production.json
    secrets/
    logs/updater/                # Updater 구조화 JSON 로그
    backups/                     # DB backup/snapshot (보존 개수/기간 설정 가능)
    update-state.json            # Updater의 crash-safe 상태 (전원장애 복구의 핵심)
    update-plan.json             # Local Agent → Updater 인계 파일
    update-progress.json         # Updater → Local Agent 진행 상태 파일
    hooks/backup.sh              # DB backup 훅 (배포판이 채움, deploy/updater/hooks/backup.sh.example 참고)
```

`hubone.service`는 항상 `/opt/hubone/current/...`를 실행한다(`deploy/systemd/hubone.service` 참고 —
이 리포지토리는 HUBONE 앱 자체를 포함하지 않으므로 참고용 unit 계약만 제공한다).

### Release manifest와 서명

Release 서명 키는 **entitlement 서명 키와 완전히 분리**된다 (`ControlPlane:UpdateSigningKeySeedBase64`,
`.env.example`의 `CONTROLPLANE_UPDATE_SIGNING_KEY_SEED_BASE64`/`_PUBLIC_KEY_BASE64` 쌍 참고). 이번
구현은 **private key를 CLI/CI가 아니라 Control Plane API 안에만 보관**하는 쪽을 택했다 —
`POST /api/admin/releases`가 업로드된 artifact의 SHA-256/크기를 서버에서 직접 계산하고,
`POST /api/admin/releases/{id}/publish`가 그 값들로 manifest를 만들어 서명한다. CLI/CI는 서명 키를
전혀 다루지 않는다(요구사항의 "CI/CD 또는 Control Plane에만 키 보관"을 Control Plane 쪽으로 택한 것).

```json
{
  "product": "HuboneServer", "version": "1.2.0", "channel": "Beta",
  "artifactSha256": "…", "artifactSizeBytes": 123456789,
  "minimumSupportedVersion": "1.0.0",
  "minimumDatabaseSchemaVersion": 12, "maximumDatabaseSchemaVersion": 13,
  "rollbackCompatible": true,
  "healthCheck": { "timeoutSeconds": 180, "requiredEndpoints": ["/healthz", "/readyz"] }
}
```

Updater는 전환 전에 이 manifest에 대해 **서명(Ed25519) → product → 현재 버전이
minimumSupportedVersion을 만족하는지 → DB schema 호환성 → artifact SHA-256/크기**를 순서대로
검증한다(`Hubone.Shared.Updates.ManifestValidator`, 순수 함수). 하나라도 실패하면 `PreflightFailed`로
멈추고 파일을 전혀 건드리지 않는다.

### Release 발행 CLI (`Hubone.ReleaseTool`)

```bash
cd hubone-control-plane
dotnet build src/Hubone.ReleaseTool

# 해시만 미리 확인
dotnet run --project src/Hubone.ReleaseTool -- hash --artifact ./dist/hubone-1.2.0.zip

# Ed25519 서명 키 쌍 생성 (4단계에서 추가 — DB/네트워크 불필요, deploy/install.sh가 내부적으로 이걸 쓴다)
dotnet run --project src/Hubone.ReleaseTool -- keygen
# 기본값은 이 프로젝트가 실제로 쓰는 두 쌍(entitlement 서명 키 + update manifest 서명 키)을
# 정확한 .env 변수명(KEY=VALUE)으로 출력한다. 다른 용도로 임의의 키 쌍이 필요하면:
dotnet run --project src/Hubone.ReleaseTool -- keygen --pairs MY_SEED_VAR:MY_PUBLIC_VAR

# Draft만 생성 (검토용)
dotnet run --project src/Hubone.ReleaseTool -- release \
  --api-base http://localhost:8080/ --admin-key $ADMIN_API_KEY \
  --product HuboneServer --version 1.2.0 --channel Beta \
  --artifact ./dist/hubone-1.2.0.zip \
  --min-supported-version 1.0.0 --min-db-schema 12 --max-db-schema 13

# Draft 생성 + 즉시 publish(서명)까지
dotnet run --project src/Hubone.ReleaseTool -- publish \
  --api-base http://localhost:8080/ --admin-key $ADMIN_API_KEY \
  --product HuboneServer --version 1.2.0 --channel Beta \
  --artifact ./dist/hubone-1.2.0.zip \
  --min-supported-version 1.0.0 --min-db-schema 12 --max-db-schema 13
```

artifact는 **ZIP 파일**이라고 가정한다(Updater가 `System.IO.Compression.ZipFile`로 압축 해제 —
README "가정" 절에 기록). 최상위에 HUBONE 앱 실행 파일들이 오면 된다.

### Update Plan API 흐름

```text
[Local Agent] → GET /api/devices/update-plan  (자기 자신에게 배정된 plan만 조회 가능)
             → 공유 파일 update-plan.json에 기록
[Hubone.Updater] → update-plan.json을 폴링(PollIntervalSeconds, 기본 300초)
                 → 다운로드/검증/사전점검/백업/전환/재시작/health check/(실패 시) rollback
                 → 매 상태 전이마다 update-state.json 저장 + update-progress.json 기록
[Local Agent] → update-progress.json 변경 감지
             → POST /api/devices/update-attempts/{id}/progress 또는 .../complete
```

Updater는 **device credential을 전혀 갖지 않는다** — 중앙과의 통신은 오직 Local Agent만 담당한다.
운영자의 `install-now` 명령은 `DeviceUpdateCommand`로 저장되고, Local Agent가 다음 update-plan
조회 때 가져와 `ExecutionPolicy.AllowInstallNow`를 강제로 켠다(단, 통화 중 여부·사전 점검 등
나머지 안전장치는 그대로 적용됨 — window 대기만 건너뛴다).

### 정상 업데이트 절차 (수동 검증용)

```bash
BASE=http://localhost:8080
ADMIN_KEY=dev-admin-key-change-me

# 1) release 등록 + 발행 (위 CLI 사용, 또는 curl로 직접)
# 2) UpdateRing 확인 (seed에 Internal/Beta/Stable 기본 생성됨)
curl -s "$BASE/api/admin/update-rings" -H "X-Hubone-Admin-Api-Key: $ADMIN_KEY"

# 3) 장비에 업데이트 정책 부여 (Internal ring, 수동 승인)
curl -s -X PUT "$BASE/api/admin/devices/<deviceId>/update-policy" \
  -H "X-Hubone-Admin-Api-Key: $ADMIN_KEY" -H "Content-Type: application/json" \
  -d '{"updateRingId":"<internalRingId>","autoUpdateEnabled":false,"requireManualApproval":true,"maintenanceWindowStartLocalTime":"03:00","maintenanceWindowEndLocalTime":"05:00","maxDeferralDays":7}'

# 4) 배포 생성 (Manual 모드 — RequireManualApproval이어도 즉시 진행 가능)
curl -s -X POST "$BASE/api/admin/deployments" \
  -H "X-Hubone-Admin-Api-Key: $ADMIN_KEY" -H "Content-Type: application/json" \
  -d '{"releaseId":"<releaseId>","targetType":"Device","targetId":"<deviceId>","mode":"Manual"}'

# 5) Local Agent + Updater가 각자 systemd로 동작 중이면 자동으로 진행된다.
#    진행 상황 확인:
curl -s "$BASE/api/admin/devices/<deviceId>/update-history" -H "X-Hubone-Admin-Api-Key: $ADMIN_KEY"
```

### 자동 rollback 검증 절차

`Hubone.Updater.Tests`가 실제 파일시스템(symlink 전환)과 fake health checker로 이를 자동 검증한다
(`HealthCheckFailure_TriggersAutomaticRollback_AndEndsHealthy` 등). 실제 서버에서 수동으로 재현하려면:

1. health check가 반드시 실패하도록 만든 test release를 만든다(`/healthz` 엔드포인트가 없는 빌드 등).
2. 위 "정상 업데이트 절차"대로 배포한다.
3. Updater 로그(`/opt/hubone/shared/logs/updater/`)에서 `HealthChecking` → `RollingBack` →
   `RolledBack` 전이를 확인한다.
4. `current` 심볼릭 링크가 원래 버전으로 돌아왔는지, `hubone.service`가 정상 기동했는지 확인한다.
5. `GET /api/admin/devices/{deviceId}/update-history`에서 해당 attempt가 `RolledBack`이고
   `rollbackReason`이 채워져 있는지 확인한다.
6. 같은 버전으로 다시 update-plan을 조회해도 재시도되지 않는지 확인한다(운영자가 새 release나
   명시적 재시도를 하기 전까지).

### 서울프라임치과 Internal ring 적용 절차

```text
UpdateRing: Internal
AutoUpdateEnabled: false
RequireManualApproval: true
```

1. 기능 변화 없는 test release로 다운로드 + 서명 검증만 확인 (`allowInstallNow: false`인 상태로 두고
   `WaitingForWindow`까지만 진행되는지 확인).
2. 아주 작은 변경 release를 `Deployment.Mode = Manual`로 수동 설치 → 정상 업데이트, 버전 보고,
   heartbeat(`CurrentAppVersion`) 반영 확인.
3. 의도적으로 health check가 실패하는 test release로 자동 rollback 확인(위 절차).
4. SaaS 연결을 끊고(Api 프로세스 중지) 기존 hubone.service/PBX가 계속 동작하는지 확인 — Updater는
   그냥 폴링에 실패할 뿐, 이미 실행 중인 서비스에는 손대지 않는다.
5. 통화 중(Asterisk `core show channels count` > 0)에 업데이트가 `WaitingForNoActiveCalls`로
   연기되는지 확인.
6. disk 부족(`Updater:MinimumFreeDiskBytes`를 일부러 매우 크게 설정), backup 실패
   (`hooks/backup.sh`를 일부러 실패하게), release withdrawal(발행 후 `POST .../withdraw`)을 각각
   모의 시험 — 셋 다 파일 전환이 일어나지 않아야 한다.
7. 최소 2~4회 정상 업데이트 + 1회 rollback을 검증한 뒤에만 Beta ring에 적용한다.

**서울프라임치과에서 검증되기 전에는 Beta/Stable에 자동 배포(`AutoUpdateEnabled: true`)를 켜지 않는다.**

### 실패·중단·전원 장애 복구 절차

- **통화 중 연기**: `WaitingForNoActiveCalls` 상태로 대기하다 통화가 끝나면 이어서 진행한다.
  `MaxDeferralDays`(기본 7일)를 넘기면 강제 진행하지 않고 관리자 알림(`DeferredTooLong`)만 남긴다
  (실제 "며칠째 연기중" 판단 스윕은 이번 단계에서 자동화하지 않았다 — "다음 단계" 절 참고).
- **정상 종료 실패**: `hubone.service`가 timeout(`GracefulStopTimeoutSeconds`, 기본 60초) 안에
  멈추지 않으면 강제 kill하지 않고, 기존 버전으로 재시작을 시도한 뒤 `Failed`로 종료한다.
- **health check 실패**: 자동으로 `previous`로 rollback하고, rollback 후 health check까지 성공해야
  `RolledBack`으로 끝난다. rollback 후에도 실패하면 `Failed` + `ROLLBACK_HEALTHCHECK_FAILED` +
  Critical 알림(`RollbackFailed`) — 이 경우는 운영자의 수동 개입이 필요하다.
- **전원 장애(Updater가 Switching/Starting/HealthChecking 도중 죽음)**: 재시작된 Updater가 기동 시
  `RecoverIfNeededAsync`를 실행해 `update-state.json`의 `LastKnownGoodVersion`으로 `current`를
  강제 전환하고 `hubone.service`를 시작한 뒤 health check로 최종 상태(`RolledBack`/`Failed`)를
  판정한다. 심볼릭 링크 전환 자체는 "임시 이름으로 링크 생성 → 같은 파일시스템 내 rename"으로
  처리되어(POSIX `rename()`의 원자성) 전환 도중 전원이 나가도 중간 상태가 관측되지 않는다.
- **같은 버전 반복 실패**: 같은 `Deployment` 안에서 특정 target version이 한 번 `Failed`로 끝나면
  `UpdatePlanService`가 그 조합을 다시 제시하지 않는다. 운영자가 새 `Deployment`를 만들거나(재시도
  의사 표시) 더 높은 버전을 배포해야 한다.

### 운영 권한(sudoers/polkit) 안내

`hubone-updater.service`는 `hubone` 시스템 계정으로 실행되며 `systemctl stop/start hubone.service`,
symlink 전환, backup 훅 실행만 할 수 있으면 된다. 일반 사용자는 기본적으로 다른 서비스를 제어할 수
없으므로, 운영 배포 시 다음 중 하나로 권한을 제한적으로 부여해야 한다.

- systemd의 `/etc/systemd/system/hubone.service.d/override.conf`에 `hubone` 그룹의 제어 권한을
  polkit 규칙(`/etc/polkit-1/rules.d/`)으로 `org.freedesktop.systemd1.manage-units`에 한해 허용, 또는
- `/etc/sudoers.d/hubone-updater`에 `hubone ALL=(root) NOPASSWD: /bin/systemctl stop hubone.service, /bin/systemctl start hubone.service`처럼 **정확히 이 두 명령만** 허용 (broad sudo 금지).

이 리포지토리는 어느 쪽도 자동 구성하지 않는다 — 배포 스크립트에서 운영 환경에 맞게 적용해야 한다.

---

## 4단계: 병원 승인형 원격 진단 로그 수집 · 안전한 원격 지원

### 핵심 안전 원칙 요약

1. **병원 승인(Approved) 없이는 어떤 파일도 수집·업로드되지 않는다.** 이건 UI 문구가 아니라 상태
   전이 자체로 강제된다 — `DiagnosticRequestService`/`RemoteActionService`의 전이표에는
   `AwaitingClinicApproval → Approved`를 거치지 않고 `Collecting`/`Executing`으로 가는 경로가
   존재하지 않는다(`DiagnosticRequestInvalidStateException`/`RemoteActionInvalidStateException`).
2. **중앙은 병원 장비에 절대 접속하지 않는다.** 요청은 Local Agent가 폴링(`GET /api/devices/support-requests`)
   해서 가져간다 — 3단계의 update-plan 폴링과 같은 방향성이다.
3. **수집 범위는 allowlist(수집 프로필) 밖으로 나갈 수 없다.** "폴더 전체"나 "전체 journal" 수집
   경로 자체가 코드에 없다 — `DiagnosticCollector`는 프로필 코드별로 고정된 collector id 목록만 순회한다.
4. **환자정보·비밀값은 애초에 수집 대상이 아니고, 우연히 로그에 섞여도 마스킹 후에만 번들에 들어간다.**
   원문은 디스크에 남기지 않는다(redaction 결과만 임시 파일에 쓰고, 업로드 후 임시 파일은 항상 삭제).

### 5개 진단 프로필 (`DiagnosticProfile`, `SeedData.SeedDiagnosticProfiles`)

| ProfileCode | 용도 | 기본 보존 | 최대 번들 크기 |
|---|---|---|---|
| `system.snapshot` | OS/디스크/메모리/네트워크 인터페이스 요약 | 7일 | 10MB |
| `hubone.application` | HUBONE 서버/Local Agent 애플리케이션 로그(마스킹 적용) | 7일 | 50MB |
| `pbx.status` | Asterisk/ARI 연결 상태 + 오류 레벨 로그(통화 상세·전화번호·SIP 인증정보 제외) | 7일 | 30MB |
| `updater.failure` | Hubone.Updater 시도/healthcheck/preflight 로그 | 14일 | 30MB |
| `full.safe.bundle` | 위 4개를 모두 포함한 종합 번들(그래도 allowlist 밖 데이터는 수집 안 함) | 7일 | 80MB |

모든 프로필의 `RequiresClinicApproval = true`, `MaxRetentionDays = 30`. 새 프로필은 배포 없이
`DiagnosticProfile` 행 추가만으로 늘릴 수 있다(단, `DiagnosticCollector`의 로컬 collector map도
함께 갱신해야 한다 — 아래 "가정 사항" 참고).

### Redaction 설계 (`Hubone.Shared.Support`)

`ILogRedactor.Redact(string input, RedactionPolicy policy) → RedactionResult`는 **순수 함수**다 —
파일 I/O도, 네트워크도 건드리지 않는다. 구현체 `RegexLogRedactor`는 다음을 마스킹한다.

| 카테고리 | 예시 (before → after) |
|---|---|
| 한국 휴대폰/일반전화 번호 | `010-1234-5678` → `010-****-5678` (앞 3자리·뒤 4자리만 유지) |
| 이메일 | `test.user@example.com` → `[REDACTED_EMAIL]` |
| 주민등록번호 | `901231-1234567` → `[REDACTED_RRN]` |
| 비밀번호/토큰/API key (`key=value`) | `password=mysecret` → `password=[REDACTED]` |
| Authorization 헤더 | `Authorization: Bearer abcd...` → `Authorization: [REDACTED]` |
| SIP URI 인증정보 | `sip:1001:secret@host` → `sip:[REDACTED]@host` (host는 운영 진단에 필요해 유지) |
| 명시적 PII 필드 (`patient_name=`, `phone_number=`, `chart_number=` 등) | `patient_name=Kim` → `patient_name=[REDACTED]` |
| 20자 이상 opaque 토큰 | JWT/API key 등 | `[REDACTED_TOKEN]` |

UUID(장비/요청 id 등 운영에 필요한 식별자)는 마스킹 전에 제어문자 자리표시자로 보호했다가 마지막에
복원한다 — "긴 opaque token" 규칙이 정상적인 운영 식별자까지 지워버리는 것을 막기 위함이다.
`RedactionResult`는 **마스킹 종류별 횟수(`RedactionMatch(Category, Count)`)만** 담고, 원본 매치
텍스트는 이 타입 어디에도 저장할 수 없다(`SupportEventShapeTests.RedactionResult_NeverExposesOriginalMatchedText`).
`MaxLines`(기본 20,000)/`MaxLineLength`(기본 5,000)를 넘는 입력은 잘라내고 `Truncated=true`로 표시한다.

### Local Agent 수집 → 업로드 흐름

```text
[SupportPollingWorker] GET /api/devices/support-requests (주기: SupportPollIntervalSeconds, 기본 300초)
  → 새 요청을 SupportRequestStore(SQLite)에 저장, 서버에 AwaitingClinicApproval 보고
  → Local UI(HUBONE 앱)가 /local/support/pending-requests로 목록 조회(고정 DTO만 렌더링, 임의 HTML 없음)

[Local UI] POST /local/support/diagnostic-requests/{id}/approve  (병원 담당자 승인)
  → 중앙에 Approved 상태 보고
  → DiagnosticCollector.CollectAsync(profileCode)
      1) 프로필별 고정 collector 목록만 순회 (allowlist 밖은 수집 자체가 없음)
      2) 각 collector 출력을 ILogRedactor로 즉시 마스킹 → 임시 디렉터리에 마스킹된 텍스트만 기록
      3) 실패/누락 collector는 안전한 ReasonCode로 bundle-manifest.json에 "제외" 기록
      4) bundle-manifest.json(수집/제외/redaction 집계) 생성 → 전체를 zip
      5) SHA-256 계산
  → POST .../upload-url (Approved 상태에서만 허용 — 이 호출 자체가 Collecting 전이)
  → PUT {presignedUploadUrl}로 zip 바이트 전송 (device credential 불필요, 서명된 URL 자체가 인증)
  → POST .../complete (Sha256/SizeBytes/RedactionSummaryJson/BundleManifestJson 보고)
      → 중앙이 SHA-256을 직접 재계산해 일치할 때만 DiagnosticBundle.Status = Available
  → 성공/실패 무관하게 finally에서 로컬 임시 파일(zip + 작업 디렉터리) 항상 삭제
```

거부(`/local/support/diagnostic-requests/{id}/reject`)는 중앙에 `Rejected` + 사유만 보고하고 끝난다
— 어떤 수집도 시작되지 않는다.

### 원격조치(Remote Action) — 5개 허용 목록만

`RemoteActionCode` enum이 유일한 진입점이다. 이 enum에 없는 문자열로는 `RemoteActionRequest` 자체를
만들 수 없다(`AdminRemoteActionsController.Create`가 `Enum.TryParse` 실패 시 400 반환 — DB에 아무것도
쓰지 않는다). `RemoteActionExecutor`는 각 코드를 고정된 동작에 1:1로 매핑한다 — 문자열을 shell에
그대로 넘기는 코드는 어디에도 없다(`ProcessStartInfo.ArgumentList`에 고정 인자만 채움).

| RemoteActionCode | 실행 내용 |
|---|---|
| `ServiceStatusRefresh` | `SystemStatusCollector.CollectAsync()` 재실행(3단계부터 있던 것 재사용) |
| `HuboneServiceRestart` | `systemctl restart {HuboneServiceUnitName}` + 재시작 후 `is-active` 확인 |
| `HuboneLocalAgentRestart` | `systemctl restart {LocalAgentServiceUnitName}` (자기 자신 — 결과는 낙관적으로 먼저 보고) |
| `HuboneUpdaterRetryHealthCheck` | `systemctl restart {UpdaterServiceUnitName}` |
| `UpdatePlanCheck` | `GetUpdatePlanAsync()`를 즉시 1회 호출해 최신 plan 유무를 보고 |

명세의 5개 액션 문자열(`service.status.refresh` 등 dot-표기)은 C# enum 멤버 이름 관례에 맞춰
PascalCase(`ServiceStatusRefresh` 등)로 옮겼다 — **의미와 허용목록은 동일**하며, "임의 문자열이 아니라
고정된 열거값만 허용한다"는 요구사항의 본질은 그대로 지켜진다(`RemoteActionAllowlistTests`로 5개
값 고정을 회귀 테스트로 고정해뒀다).

승인 흐름은 진단 요청과 동일하다: `AwaitingClinicApproval → Approved → Executing → Completed/Failed`.
`Executing`으로 넘어가기 전에는 `/complete`가 항상 409를 반환한다(`RemoteAction_Complete_IsRejected_BeforeApprovalAndExecution`).

### 저장소/보존/삭제

- 진단 번들은 3단계의 `IArtifactStorage`(release artifact와 동일한 인터페이스)를 재사용하되,
  `diagnostics/{tenantId}/{requestId}/bundle.zip` 네임스페이스를 쓴다. `LocalFileArtifactStorage`는
  이번 단계에서 **업로드 방향 presigned URL**(`CreatePresignedUploadUrl`/`TryValidateUploadToken`)도
  추가로 지원하도록 확장했다 — 다운로드 토큰과 서명 payload에 `purpose`(`download`/`upload`)를 넣어
  교차 사용을 막는다.
- 최소 보장선은 **TLS + private object storage(공개 URL 없음) + server-side encryption**이다
  (`DiagnosticBundle.EncryptionMode = "TlsAndServerSideEncryption"` 기본값). 클라이언트 측
  AES-256 봉투 암호화는 다음 단계 확장 지점으로 남겨뒀다(아래 "다음 단계" 참고).
- 보존기간(`DiagnosticProfile.DefaultRetentionDays`, 최대 30일)이 지난 `Available` 번들은
  `BundleCleanupWorker`(`BundleCleanupIntervalMinutes`, 기본 60분)가 스토리지+DB 양쪽에서 삭제하고
  `DiagnosticBundleAccessLog(Deleted)` + `AuditLog(diagnostic_bundle.deleted)`를 남긴다. 삭제 실패는
  `Available` 상태로 남겨 다음 주기에 재시도하고 즉시 `Critical` 알림(`RetentionDeletionFailed`)을 낸다.
- 관리자 수동 삭제(`DELETE /api/admin/tenants/{tenantId}/diagnostics/bundles/{bundleId}`) 이후에는
  같은 storageKey로 다시 다운로드 URL을 발급하지 않는다(`Status != Available`이면 이미 발급된 URL도
  `ArtifactDownloadController`가 `BUNDLE_UNAVAILABLE`로 거부).
- 다운로드는 항상 "운영자 인증(Admin API key) → 짧은 유효기간 presigned URL 발급 → 그 URL로 다운로드"
  2단계 절차를 거친다. presigned URL 자체에는 admin key가 없다(3단계 release artifact와 같은 패턴).

### Local UI ↔ Local Agent IPC (`/local/support/*`)

`/local/usage/*`와 같은 이유로 **loopback(127.0.0.1)에만 바인딩**된다.

| 엔드포인트 | 설명 |
|---|---|
| `GET /local/support/pending-requests` | 승인 대기 진단/원격조치 목록 (고정 DTO — 중앙이 보낸 HTML을 렌더링하지 않는다) |
| `POST /local/support/diagnostic-requests/{id}/approve` | 승인 → 수집/업로드까지 이 호출 안에서 완결 |
| `POST /local/support/diagnostic-requests/{id}/reject` | 거부 (사유 포함) |
| `POST /local/support/remote-actions/{id}/approve` | 승인 → 실행까지 이 호출 안에서 완결 |
| `POST /local/support/remote-actions/{id}/reject` | 거부 (사유 포함) |

### 감사 로그

`request created / approved / rejected / cancelled`, `bundle uploaded / download-url issued / deleted`,
`remote action requested / approved / rejected / cancelled / completed`가 모두 `AuditLog`에 append-only로
남는다(`AuditActions`의 `Diagnostic*`/`RemoteAction*` 상수, `SupportDiagnosticFlowTests.FullFlow_ProducesCompleteAuditTrail`로 검증).

### 서울프라임치과 검증 절차

1. `system.snapshot` 프로필로 진단 요청을 만들고, **승인하지 않은 채** upload-url을 시도해 409가
   나는지 확인한다(수집이 시작되지 않았는지 확인).
2. 같은 요청을 승인하고 실제 zip이 업로드되는지, `bundle-manifest.json`에 4개 collector 항목이
   모두 `CollectedItems`로 들어있는지 확인한다.
3. `hubone.application` 프로필로 요청해 애플리케이션 로그 안의 전화번호/비밀번호 패턴이 실제로
   마스킹된 채 번들에 들어가는지(원문이 없는지) 직접 압축 해제해서 확인한다.
4. 요청을 거부하고 어떤 파일도 생성/업로드되지 않는지 확인한다.
5. `ServiceStatusRefresh` 원격조치를 승인해 결과(ResultJson)가 실제 서비스 상태를 반영하는지 확인한다.
6. `HuboneServiceRestart`를 (점검 시간대에) 승인해 서비스가 실제로 재시작되고 `Completed`로 보고되는지 확인한다.
7. Local Agent를 재시작한 뒤에도 승인 대기 목록이 `/local/support/pending-requests`에 그대로
   남아있는지 확인한다(SQLite 저장소 검증).
8. SaaS(Api 프로세스)를 잠시 내려도 이미 진행 중인 HUBONE 서비스/PBX/승인 흐름과 무관하게 로컬
   운영이 계속되는지 확인한다 — Local Agent는 폴링에 실패할 뿐 다른 무엇도 건드리지 않는다.

**서울프라임치과에서 개인정보 마스킹과 승인 흐름이 충분히 검증되기 전에는 베타 병원에 자동 진단
수집 기능을 활성화하지 않는다.**

---

## 5단계: 구독·과금·청구 관리 시스템

### 핵심 설계 원칙 요약

1. **정확한 금액 계산 + 운영자 수동 청구/입금 처리가 목표다.** 실제 PG 자동결제, 전자세금계산서
   발행, 카드/계좌번호 등 결제수단 저장은 이번 단계에서 하지 않는다 — `IPaymentProvider`/
   `ITaxInvoiceProvider` 인터페이스만 정의하고, `ManualPaymentProvider`(운영자가 `PaymentRecord`를
   기록하면 합계 비교로 Paid/PartiallyPaid를 판정)만 구현한다.
2. **새 가격표 엔티티를 만들지 않았다.** 2단계의 `RateCard`/`RateCardItem`이 이미 버전형 가격표
   구조(Version/Status/EffectiveFrom-ToUtc)였으므로, `RateCardItem`에 `ProductCode`/`VatRate`/
   `BillingUnit`/`IncludedQuantity`/`OverageUnitPriceExcludingVat`를 추가해 실제 청구 계산의
   유일한 가격 소스로 확장했다(예전엔 "추정 비용 표시"용이었다).
3. **미납/grace로 인한 구독 기능 제한은 절대 자동으로 일어나지 않는다.** `BillingWorker`는 grace
   임박/도달을 `BillingAlert`로만 통지하고, 실제 `FeatureEntitlement` 제한은 운영자가
   `POST /api/admin/contracts/{id}/restrict-subscription-features`를 직접 호출해야만 반영된다.
   `core.local_operations`는 이 경로로도 절대 비활성화할 수 없다.
4. **Issued된 Invoice는 절대 직접 수정하지 않는다.** 금액이 바뀌어야 하면 `BillingAdjustment`
   (credit/debit/waiver)만 추가한다 — `InvoiceLineItem`을 쓰는 코드 경로는
   `BillingCalculationService.CalculateDraftInvoiceAsync` 하나뿐이고, 이 메서드는 `BillingPeriod.Status`가
   `Open`/`Draft`가 아니면 즉시 차단한다.
5. **UsageEvent가 종량 청구의 유일한 source of truth다.** `Status == Accepted`이고 청구 주기
   `[PeriodStartUtc, PeriodEndUtc)` 안에 있는 이벤트만 합산한다 — 달력월 버킷인
   `UsageMonthlySummary`(2단계)는 계약의 anchor day/분기/연 주기와 어긋날 수 있어 재사용하지 않고
   `UsageEvent` 원장에서 직접 재집계한다.

### 신규 엔티티 (`Domain.Billing` 네임스페이스)

| 엔티티 | 역할 |
|---|---|
| `ProductCatalogItem` | 판매 가능 상품(OneTime/Recurring/Metered) 카탈로그. `ServiceCode`로 `UsageServiceCatalog`와 느슨하게 연결 |
| `CustomerContract` | 병원별 계약. Activate 시 `Subscription` row를 새로 만들어 1단계 entitlement 파이프라인에 그대로 올라탄다 |
| `ContractLineItem` | 계약에 포함된 상품 한 줄. 단가/포함량 override, 할인(FixedAmount/Percentage)이 여기서 이뤄진다 |
| `BillingPeriod` | 계약의 한 청구 주기. `(CustomerContractId, PeriodStartUtc)` unique index가 "동일 계약·동일 기간 Invoice 중복 생성 금지"의 최종 DB 방어선 |
| `Invoice` / `InvoiceLineItem` | 내부 청구서 — 전자세금계산서가 아니다. LineItem은 Issued 이후 불변 |
| `PaymentRecord` | 운영자가 기록하는 입금 확인. 카드/계좌번호는 저장하지 않는다 |
| `BillingAdjustment` | 수동 조정(credit/debit/waiver/refund-pending). 사유코드+설명+승인자+영향 전후 금액이 AuditLog에 함께 남는다 |
| `BillingAlert` | grace 임박/도달, invoice overdue 등의 운영자용 알림(UsageAlert/SupportAlert와 동일 패턴) |

### Invoice 상태 전이

```
(BillingWorker 자동 또는 POST /billing-periods/generate)
  → Draft ──(재계산은 Draft/ReadyForReview에서만)──┐
      │                                            │
      ├─ POST .../submit-for-review → ReadyForReview
      │                                            │
      └─(둘 다)── POST .../issue → Issued ──(자동, DueDate 경과)──▶ Overdue
                      │                                              │
                      ├─ POST .../payments (부분) → PartiallyPaid ───┤
                      ├─ POST .../payments (전액) → Paid             │
                      ├─ POST .../adjustments (Waiver→잔액0) → WrittenOff
                      └─ POST .../void (Paid 제외 전부 가능) → Voided
                            (같은 BillingPeriod가 Draft로 재오픈되어 재발행 가능)
```

### 구독/청구 상태 → entitlement 반영 정책

| 상태 | 핵심 로컬 기능 | 구독 기능 | 종량 외부 기능 |
|---|---|---|---|
| Active + 정상 납부 | 활성 | 활성 | 한도 내 활성 |
| Overdue(Grace 기간 중) | 활성 | 유지(자동 제한 없음) | `TenantUsagePolicy`로 운영자가 개별 제한 가능 |
| Grace 종료 | 활성 | **운영자가 restrict 호출해야만** 비활성 | 운영자가 개별 제한 가능 |
| 계약 종료/취소 | 활성 | 즉시 종료(Subscription.EndsAtUtc 갱신 허용) | 종료 |
| SaaS 장애 | 활성 | 마지막 캐시 entitlement 유지(1단계 오프라인 캐시 그대로 재사용, 5단계가 이를 변경하지 않음) | 로컬 emergency allowance(2단계 정책 그대로) |

### 운영자 API (`AdminApiKey` 인증)

```
POST/GET/PUT      /api/admin/products
POST/GET/PUT      /api/admin/rate-cards, /activate, /retire      (2단계에서 확장 — ProductCode 항목 지원)
POST/GET/PUT      /api/admin/tenants/{tenantId}/contracts, /api/admin/contracts/{id}
POST              /api/admin/contracts/{id}/activate|end|cancel
POST              /api/admin/contracts/{id}/restrict-subscription-features|restore-subscription-features
POST              /api/admin/billing-periods/generate   (contractId 생략 시 전체 Active 계약 대상)
GET               /api/admin/billing-periods
POST              /api/admin/invoices/{id}/recalculate|submit-for-review|issue|void
GET               /api/admin/invoices, /api/admin/invoices/{id}
POST              /api/admin/invoices/{id}/payments, /api/admin/invoices/{id}/adjustments (또는 /api/admin/adjustments?tenantId=)
GET               /api/admin/receivables
GET               /api/admin/billing/summary, /revenue-by-product, /usage-cost-summary
```

### 병원용 API (`TenantPortalApiKey` 인증 — Tenant 자기 범위만)

```
GET /api/portal/subscription        # 현재 플랜, 다음 청구일, 구독기능 제한 예정 여부/grace 종료일
GET /api/portal/invoices            # 발행된(Draft/ReadyForReview 제외) Invoice 목록
GET /api/portal/invoices/{id}
GET /api/portal/estimated-next-bill # 저장하지 않는 미리보기 — IsFinal=false 항상 포함
```

`PortalSubscriptionResponse`/`PortalInvoiceDetailResponse` 등은 `RateCardId`, `NotesInternal`,
`SourceReferenceId`, `RateCardVersion`, `ApprovedByAdminId` 등 운영자 내부 필드를 절대 포함하지
않는다(`PortalBillingApiTests`가 응답 JSON에 이 키들이 없는지 직접 검증한다).

### 서울프라임치과 shadow billing 검증 절차

1. `SeedData.EnsureSeedAsync`가 데모 Tenant에 `Plan{PlanCode="beta"}`(1단계부터 있던 gap 해소),
   `ProductCatalogItem` 11개(기존 usage 서비스 9개 + 기본구독 + 초기설치비), `RateCardItem`에
   신규 필드를 채운 뒤, `CustomerContract`(Active, Monthly)를 베타 100% 할인 override 라인과 함께
   시딩한다 — **Invoice는 시딩하지 않는다**, `BillingWorker` 최초 tick 또는 수동 트리거로 자연 생성되게 둔다.
2. 실제 운영 흐름 그대로 확인:
   ```bash
   curl -sX POST http://localhost:8080/api/admin/billing-periods/generate \
     -H "X-Hubone-Admin-Api-Key: $ADMIN_API_KEY"
   curl -s http://localhost:8080/api/admin/invoices -H "X-Hubone-Admin-Api-Key: $ADMIN_API_KEY"
   ```
3. Draft invoice의 라인 금액을 검토하고(구독료 할인 override로 0원인지, 종량료가 정확한지),
   `recalculate`를 여러 번 반복 호출해도 결과가 안정적인지 확인한다.
4. **금액과 정책이 충분히 검증되기 전에는 `issue`를 호출하지 않는다** — Draft 상태에서는 병원에도
   노출되지 않는다(`PortalBillingController.ListInvoices`가 Draft/ReadyForReview는 걸러낸다).

### 완료 기준 테스트 매핑 — 5단계

| # | 요구사항 | 테스트 |
|---|---|---|
| 1 | 동일 계약·동일 기간 Invoice 중복 생성 금지 | `ContractOnboardingTests.GeneratePeriods_CalledTwice_DoesNotDuplicatePeriodsOrInvoices` + `AdminBillingApiTests.GeneratePeriods_TwiceInARow_ProducesNoDuplicateInvoices` |
| 2 | 정기구독/일회성/종량 line item이 각각 정확히 생성 | `BillingCalculationEngineTests.CalculateRecurringLine_*` / `..._OneTimeLine` / `..._MeteredLine_*` + `BillingCalculationServiceTests.Calculate_CreatesSubscriptionAndOneTimeLines` |
| 3 | included quantity 이내는 초과료 0원 | `BillingCalculationEngineTests.CalculateMeteredLine_WithinIncluded_ReturnsZeroOverage` |
| 4 | 초과분만 overage 단가로 계산 | `BillingCalculationEngineTests.CalculateMeteredLine_ExceedsIncluded_ChargesOnlyOverage` / `..._UsesOverageUnitPrice_*` |
| 5 | 실패/취소/중복/기간 밖 UsageEvent는 청구되지 않음 | `BillingCalculationServiceTests.Calculate_OnlyCountsAcceptedUsageEvents_WithinPeriod` |
| 6 | RateCard 버전이 바뀌어도 Issued invoice 금액 불변 | `BillingCalculationServiceTests.Issue_ThenChangeRateCardPrice_InvoiceAmountUnchanged` |
| 7 | Draft만 재계산 가능 | `BillingCalculationServiceTests.Recalculate_OnFinalizedPeriod_Throws` / `InvoiceLifecycleTests.SubmitForReview_OnAlreadyIssuedInvoice_Throws` |
| 8 | Issued 금액은 직접수정 불가, adjustment만 | `InvoiceLifecycleTests.Issue_ThenAddCreditAdjustment_LineItemsUnchanged_OutstandingReduced` |
| 9 | manual adjustment/void는 AuditLog 기록 | `BillingAdjustmentAuditTests.AddAdjustment_WritesAuditLog` / `..Void_WritesAuditLog` |
| 10 | 부분납부/완납/미납 상태가 정확히 계산 | `InvoiceLifecycleTests.RecordPayment_Partial_SetsPartiallyPaid` / `..._FullAmount_SetsPaid` / `NoPayment_RemainsIssued_*` |
| 11 | grace 종료가 구독기능만 제한, core.local_operations엔 영향 없음 | `BillingEntitlementLinkageTests.RestrictSubscriptionFeatures_DisablesNonCoreFeatures_CoreStaysTrue` |
| 12 | SaaS 장애 중에도 로컬 HUBONE/PBX/예약 기능은 계속 동작 | 코드 테스트 대상 아님 — 1단계 오프라인 entitlement 캐시(`EntitlementCacheStoreTests`)를 5단계가 변경하지 않는다는 사실로 보증 |
| 13 | Tenant A는 Tenant B의 계약/Invoice/청구 정보를 조회할 수 없음 | `BillingTenantIsolationTests` (portal 404, portal 목록, admin 필터 3건) |
| 14 | Portal API가 내부 할인율/원가/관리자 메모를 비노출 | `PortalBillingApiTests.GetInvoice_ResponseDoesNotContainInternalFields` / `GetSubscription_ResponseDoesNotContainInternalFields` |
| 15 | 모든 금액 계산이 decimal 기반, 반올림 규칙 일관 | `BillingCalculationEngineTests.RoundingPolicy_AppliesConsistently_ForAllRules` + `RoundingPolicy_UnknownRule_DefaultsToRoundUp` |
| 16 | 월경계/timezone 차이로 사용량이 중복·누락 청구되지 않음 | `BillingWorkerPeriodGenerationTests` (anchor=31 짧은 달 보정, quarterly, 계약 중도종료) |
| 17 | 계약 중도시작/종료 시 일할계산 정책이 적용됨 | `BillingCalculationEngineTests.CalculateRecurringLine_ProrationEnabled_ChargesPartialMonth` / `..._ProrationDisabled_*` |
| 18 | beta 무료/할인 override가 정확히 반영됨 | `BillingCalculationServiceTests.Calculate_FullPercentageDiscountOverride_ZerosOutNetAmount` |

`RateCardItem.UnitPrice → UnitPriceExcludingVat` 개명은 `MigrationSafetyTests`가 금지하는
`RenameColumn`을 피하려고 expand 방식으로 처리했다 — 예전 `UnitPrice` 컬럼은 shadow property로
DB에 남아있지만(값 보존, 코드에서는 더 이상 참조하지 않음), 실제 제거는 별도의 수동 승인된
contract 마이그레이션에서 처리한다(3단계 "파괴적 DB migration의 expand/contract" 정책과 동일 원칙).

---

## 운영 배포 시 반드시 변경해야 할 값

`deploy/.env.example`과 `appsettings.Development.json`에 들어있는 값은 **전부 로컬 개발 전용**이다.
운영 배포 전 최소한 다음을 교체해야 한다.

| 값 | 이유 |
|---|---|
| `ControlPlane__SigningKeySeedBase64` | 새 Ed25519 키 쌍 생성 필요 (`Ed25519Signer.GenerateNew()` 참고). 유출 시 임의 entitlement 위조 가능 |
| `ControlPlane__AdminApiKey` | 운영자 API 전체를 보호하는 유일한 값. 충분히 긴 랜덤값으로 교체 + 향후 OAuth로 전환 검토 |
| `POSTGRES_PASSWORD` | 운영 DB 비밀번호 |
| TLS 종료 | `docker-compose.yml`은 API를 평문 HTTP(8080)로 노출한다. 운영에서는 반드시 리버스 프록시/로드밸런서에서 HTTPS를 종료해야 한다 ("모든 API는 HTTPS를 전제로 한다"). 지금 접속이 TLS를 안 거쳤는지는 `GET /health`의 `isSecureConnection` 필드(`ForwardedHeaders` 미들웨어가 nginx의 `X-Forwarded-Proto`를 반영)로 확인 가능하고, 운영 콘솔은 `https://`가 아닌 주소로 열렸을 때(로컬호스트 제외) 상단에 경고 배너를 띄운다 — 강제 차단은 아니고 가시화만 한다 |
| Local Agent의 `SigningPublicKeyBase64` | 위 개인키에 대응하는 public key를 **API와 별개 경로로(out-of-band)** 배포해야 한다. Device API로 동적 조회하지 않는다 — 같은 채널로 배포하면 키 자체가 위조 공격에 노출되기 때문 |
| `TenantPortalApiKey` (2단계) | `POST /api/admin/tenants/{tenantId}/portal-api-keys`로 발급되는 원문은 응답에서 한 번만 노출된다. 병원 포털 통합 시 반드시 안전한 채널로 전달하고, 유출 의심 시 `portal-api-keys/revoke-all`로 즉시 폐기 |
| Local Agent의 `LocalHttpListenAddress` (2단계) | 반드시 `127.0.0.1`(기본값) 유지. `0.0.0.0` 등으로 바꾸면 다른 호스트에서 usage authorization을 호출/조작할 수 있게 된다 |
| `ControlPlane__UpdateSigningKeySeedBase64` (3단계) | entitlement 키와 **별개의** 새 Ed25519 키 쌍 생성 필요. 유출 시 임의 release가 정상 서명된 것처럼 위조되어 병원 서버에 설치될 수 있음 — 가장 민감한 키 |
| Updater의 `UpdateSigningPublicKeyBase64` (3단계) | 위 개인키의 public key를 **API와 별개 경로로(out-of-band)** 배포. Device/Update Plan API로 동적 조회하지 않는다 |
| `Updater:DatabaseBackupScriptPath` (3단계) | 로컬 개발 예시(`deploy/updater/hooks/backup.sh.example`)를 그대로 쓰지 말 것 — 실제 DB 자격증명을 안전하게 다루는 배포판 전용 스크립트로 교체 |
| `hubone-updater` 서비스 계정의 systemctl 권한 (3단계) | "운영 권한(sudoers/polkit) 안내" 절 참고 — `hubone.service` stop/start 두 명령만 최소 권한으로 허용 |
| `hubone-agent` 서비스 계정의 systemctl 권한 (4단계) | `HuboneServiceRestart`/`HuboneLocalAgentRestart`/`HuboneUpdaterRetryHealthCheck` 원격조치를 실행하려면 `hubone-agent`가 정확히 `systemctl restart {hubone,hubone-agent,hubone-updater}.service` 세 명령만 실행할 수 있게 sudoers/polkit로 제한해야 한다 — 3단계와 동일한 원칙(broad sudo 금지) |
| Local Agent의 진단 로그 경로 (4단계) | `HuboneApplicationLogFilePath`/`LocalAgentLogFilePath`/`AsteriskLogFilePath`/`UpdaterAttemptLogFilePath`를 실제 배포판 경로로 채워야 `hubone.application`/`pbx.status`/`updater.failure` 프로필이 의미 있는 데이터를 수집한다(비워두면 안전하게 "수집 불가"로 제외될 뿐 오류는 아니다) |
| `GRAFANA_ADMIN_PASSWORD` | Grafana `admin` 계정 초기 비밀번호. 127.0.0.1에만 바인딩되어 있어도 SSH 접근 권한이 있는 사람은 누구나 로그인 가능하므로 반드시 교체 |

---

## 기존 코드와의 관계 / 가정 사항

- 이 리포지토리(`hubone-control-plane/`)는 기존 HUBONE 데스크톱 앱(`macai/hubone_app`, C#/.NET
  WinForms+WebView2)과는 **완전히 독립된 별도 솔루션**이다. `hubone_app`은 git submodule이며 이번
  작업에서 전혀 수정하지 않았다.
- HUBONE 데스크톱 앱이 이 Control Plane과 실제로 연동하는 것은 이번 1단계 범위 밖이다. Device API의
  `deviceType: "WindowsClient"`는 향후 확장을 위해 이미 열어뒀다.
- Tenant/Site/Device 등 엔터티는 요구사항 명세를 그대로 따랐다. `Device.LastIpAddress`는 명세에서
  "선택적으로 저장"이라고 했으나, 이번 단계에서는 저장하지 않는 쪽을 택했다(개인정보/보안 정책
  최소화 원칙 우선, 필요해지면 필드 추가는 쉬움).
- entitlement payload의 만료 시각(`expiresAtUtc`)은 `Subscription.EndsAtUtc`가 있으면 그 값을,
  없으면(무기한 active 등) `ControlPlane:DefaultEntitlementTtlDays`(기본 35일) 뒤로 설정한다.
  이는 결제/구독 로직이 아직 없는 1단계에서, 중앙의 revoke/plan 변경이 무한정 반영되지 않는 상황을
  막기 위한 설계 선택이다.
- 관리자 API 응답 DTO(`Dto/AdminDto.cs`)는 요구사항의 "운영자 화면에서 보여줄 정보" 목록
  (병원/지점명, 장비 수, 마지막 접속, 버전, health, 구독/grace 상태, entitlement 목록, 최근 오류
  코드, revoke 상태)을 그대로 반영해 향후 대시보드가 추가 가공 없이 붙을 수 있게 정리했다.
- **(2단계)** heartbeat 기본 주기를 1단계 문서의 5분 예시에서 **20분**으로 변경했다(2단계 프롬프트의
  "선행 구현 완료 가정"을 그대로 반영). `ControlPlane:HeartbeatIntervalSeconds` /
  `LocalAgent:HeartbeatIntervalSeconds`로 여전히 조정 가능하다.
- **(2단계)** `UsagePolicyResponse`(오프라인 판단용 policy 캐시)는 entitlement와 달리 **서명하지 않는다**.
  위변조되어도 피해가 작은 `OfflineEmergencyAllowance`(작은 비상 한도) 판단에 국한되고, 온라인 상태에서는
  항상 중앙이 재검증하기 때문이다. entitlement 캐시(서명 필수)와의 이 비대칭은 의도적인 설계 선택이다.
- **(2단계)** 1단계에 범용 `AdminAlert`가 없어 `UsageAlert`를 별도 엔터티로 새로 만들었다. 향후 범용
  관리자 알림 체계가 생기면 통합을 검토해야 한다.
- **(2단계)** 관리자 수동 조정(`POST .../usage/adjustments`)이 만드는 `UsageEvent`는 특정 장비에
  귀속되지 않아 `DeviceId = null`, `SiteId = Guid.Empty`로 기록된다 — Device 필드가 이번 요구사항에서
  nullable로 명시되지 않았기 때문에 택한 절충이며, 조회 시 `Source: ManualAdjustment`로 명확히 구분된다.
- **(2단계)** 병원 포털(`/api/portal/usage/*`) 인증 UI는 아직 없다는 요구사항에 따라, 운영자가
  `portal-api-keys` 엔드포인트로 발급한 키를 향후 HUBONE 설정 화면/고객 포털이 직접 쓰는 것으로 가정했다.
- **(2단계)** 온라인 usage authorization/집계 갱신은 낙관적으로 트랜잭션만으로 보호했고, 진짜 동시
  요청에 대한 행 잠금(`SELECT ... FOR UPDATE` 등)은 아직 넣지 않았다 — 초기 트래픽 규모에서는 위험이
  낮다고 판단했으나, 실사용량이 커지면 `UsageMonthlySummary` 갱신 경로에 명시적 잠금을 추가해야 한다.
- **(3단계)** 이 리포지토리는 HUBONE 앱 자체를 포함하지 않으므로, Updater가 HUBONE 서비스에 대해
  가정하는 계약(SIGTERM으로 정상 종료, `/healthz`·`/readyz` 제공, `/opt/hubone/current`에서 실행)을
  `deploy/systemd/hubone.service`에 참고용으로만 문서화했다. 실제 HUBONE 배포판이 이 계약을 지키도록
  자체적으로 맞춰야 한다.
- **(3단계)** release 서명을 **CLI/CI가 아니라 Control Plane API 안에서** 수행하도록 설계했다(요구사항은
  "CI/CD 또는 Control Plane 중 하나"를 허용). artifact 업로드 시 SHA-256/크기를 서버가 직접 계산하고
  publish 시점에 서버가 서명하므로, private key가 CLI 실행 환경(개발자 PC, CI 러너)에 노출될 필요가
  전혀 없다 — 더 안전한 선택이라 판단했다.
- **(3단계)** artifact storage는 로컬 파일시스템(`LocalFileArtifactStorage`) + HMAC 서명 presigned
  URL로 구현했다. `IArtifactStorage` 인터페이스 뒤에 있어 운영 배포 시 S3/Azure Blob 등 실제 object
  storage로 교체하기 쉽다.
- **(3단계)** artifact는 **ZIP 파일**이라고 가정한다(`ReleaseFileSystem`이 `ZipFile.ExtractToDirectory`
  사용). tar.gz 등 다른 포맷이 필요해지면 `IReleaseFileSystem` 구현체만 교체하면 된다.
- **(3단계)** DB backup은 외부 스크립트 훅(`Updater:DatabaseBackupScriptPath`)으로 위임했다 — 어떤
  DB 엔진을 쓰든(HUBONE 자체 백업 도구 포함) `IDatabaseBackupService` 인터페이스 뒤에서 교체 가능하다.
  이 리포지토리는 실제 pg_dump 스크립트의 예시(`deploy/updater/hooks/backup.sh.example`)만 제공한다.
- **(3단계)** 로컬 HUBONE 앱의 DB schema 버전은 `{SharedDirectory}/db-schema-version` 파일에서 읽는다고
  가정했다(`ILocalEnvironmentInfo`). 이 파일을 HUBONE 앱이 자신의 migration 적용 시 갱신해야 한다 —
  이 리포지토리 밖의 구현 사항이며, 파일이 없으면 schema 호환성 검사를 경고만 남기고 통과시킨다
  (과도한 차단보다 가용성을 우선한 절충).
- **(3단계)** Local Agent와 Updater는 HTTP/IPC가 아니라 **공유 파일**(`update-plan.json`,
  `update-progress.json`)로만 연결했다 — Updater가 device credential을 전혀 갖지 않아도 되게 하는
  것이 목적이다. 두 서비스가 반드시 같은 `/opt/hubone/shared` 경로를 봐야 하므로, 설정에서 이 경로가
  어긋나지 않도록 배포 스크립트가 보장해야 한다.
- **(3단계)** `MaxDeferralDays` 초과 시 "강제 실행하지 않고 알림만" 요구사항은 구현했지만(`DeferredTooLong`
  알림 서비스는 존재), "며칠째 연기 중인지"를 자동으로 스윕해 알림을 발생시키는 스케줄러는 이번 단계에
  넣지 않았다 — Updater가 매 tick마다 관측한 시점 기준으로만 판단한다. 실사용에서는 별도 배치/타이머로
  보강이 필요하다.
- **(3단계)** `UpdatePlanService`의 온라인 판단(어떤 배포가 적용 가능한지)에도 명시적 행 잠금은 넣지
  않았다 — 2단계와 같은 이유로 초기 규모에서는 허용 가능한 위험으로 판단했다.
- **(3단계)** `DeviceUpdateAttempt`처럼 2단계의 `UsageAlert`와 같은 이유로 `UpdateAlert`도 별도
  엔터티로 새로 만들었다 — 향후 범용 `AdminAlert`가 생기면 두 테이블을 함께 통합 검토해야 한다.
- **(4단계)** 요구사항 명세는 `AdminAlert`/`DeviceIncident`가 이미 존재한다고 가정했지만, 이
  코드베이스에는 둘 다 없다. `SupportAlert`를 `UsageAlert`/`UpdateAlert`와 같은 패턴으로 새로 만들었고,
  `DiagnosticRequest.IncidentId`/`RemoteActionRequest.IncidentId`는 FK가 아닌 **느슨한 상관관계용
  nullable Guid**로만 두었다(`DeviceIncident` 엔터티가 생기면 그때 FK로 승격 검토).
- **(4단계)** 진단 번들 업로드는 3단계 `IArtifactStorage`를 그대로 재사용하되 **업로드 방향
  presigned URL**을 새로 추가했다(release artifact는 다운로드 전용이었음). 같은 HMAC 키에서 파생하되
  서명 payload에 `purpose`(`download`/`upload`)를 넣어 두 종류의 presigned URL이 서로 교차 사용될 수
  없게 했다.
- **(4단계)** `DiagnosticProfile.AllowedCollectorsJson`(DB)과 Local Agent의 `DiagnosticCollector`
  내부 `ProfileCollectors` 매핑(코드)이 **같은 5개 프로필 목록을 나란히 유지**한다 — device가 "이
  프로필에서 뭘 수집할 수 있는지" 조회하는 별도 API(`GET /api/devices/diagnostic-profiles`류)를
  이번 단계에서는 만들지 않고 범위를 좁혔기 때문이다. 새 프로필을 추가하려면 이 두 곳을 함께 갱신해야
  한다 — 다음 단계에서 프로필 카탈로그 조회 API로 통합하면 이 이중 관리를 없앨 수 있다.
- **(4단계)** `RemoteActionCode`의 5개 값은 요구사항 명세의 dot-표기 문자열(`service.status.refresh`
  등)이 아니라 C# enum 관례에 맞는 PascalCase(`ServiceStatusRefresh` 등)로 정의했다 — "임의 문자열이
  아니라 고정된 허용목록"이라는 요구사항의 본질은 동일하게 지켜지며, enum 채택 자체가 문자열 오타/확장
  실수를 컴파일 타임에 막아준다는 이점이 명세의 정확한 문자열 표기보다 크다고 판단했다.
- **(4단계)** `pbx.ari_connection_status` collector는 이번 단계에서 항상 "수집 불가"로 제외된다 —
  ARI 연결 상태는 `pbx` 서비스 프로세스 안에 있고 Local Agent가 그 프로세스 상태를 조회하는 경로가
  아직 없기 때문이다(범위를 넘는 교차 서비스 연동). 통화 상세/전화번호/SIP 인증정보는 애초에 이
  collector의 대상이 아니었으므로 이 제한이 안전성에 영향을 주지는 않는다.
- **(4단계)** `hubone.local_agent_restart` 원격조치는 자기 자신을 재시작시키므로, 실행 결과를
  **낙관적으로(재시작이 트리거됐다는 사실만)** 먼저 보고한 뒤 `systemctl restart`를 발화한다 — 재시작이
  실제로 성공했는지의 최종 확인은 다음 heartbeat/ServiceStatusRefresh로 넘어간다.

---

## 다음 단계에서 구현할 범위 (이번 단계 밖)

- **Windows 클라이언트 자동 업데이트** — 이번 3단계는 Ubuntu 현장 서버(`hubone.service`)만 다룬다.
  `SoftwareRelease.Product`를 문자열로 두고 `DeviceType: WindowsClient`를 이미 열어둔 것이 연결점이다.
- **실제 PG 자동결제 / 전자세금계산서 발행** — 5단계에서 계약·청구서 생성/발행/입금 기록·수동 조정까지는
  구현했지만(`IPaymentProvider`/`ITaxInvoiceProvider` adapter 인터페이스만 정의), 실제 카드/계좌이체
  자동 수금과 전자세금계산서 발행은 여전히 범위 밖이다. 지금은 운영자가 입금을 확인하고
  `PaymentRecord`를 수동으로 남긴다.
- **고객 셀프서비스 설치 포털 — 신청 접수까지는 구현됨, 완전 자동 가입은 여전히 범위 밖.** 공개
  신청 페이지(`wwwroot/signup/`, "가입 신청 접수" 절 참고)로 병원이 스스로 신청서를 낼 수는 있지만,
  실제 Tenant/Site/enrollment token 생성은 항상 운영자 승인을 거친다 — 신원 확인/구독 계약 없이
  누구나 즉시 tenant를 만들 수 있게 하는 완전 자동 가입은 의도적으로 하지 않았다. 다음 단계로 남는
  것은 승인 후 이메일 자동 발송(지금은 운영자가 콘솔에서 직접 복사해 전달), 신청 시 플랜/구독 정보
  선택(지금은 항상 기본 플랜 없이 Tenant만 생성 — Subscription은 운영자가 별도로 만들어야 함).
- 파괴적 DB migration의 expand/contract 수동 승인 워크플로 (지금은 "자동 migration에 파괴적 연산이
  없어야 한다"는 규칙만 `MigrationSafetyTests`로 강제 — 실제로 파괴적 변경이 필요할 때의 2단계 배포
  절차/승인 UI는 없음)
- `MaxDeferralDays` 초과를 자동으로 스윕해 알림을 내는 스케줄러 (현재는 tick 시점 판단만)
- OS/커널/드라이버 업데이트, Asterisk 자체의 패키지 업데이트 (범위에서 명시적으로 제외)
- 클라우드 AI 공급자(Azure Speech, Grok/LLM 등)·SMS/LMS/MMS/알림톡/WhatsApp의 실제 API 호출 구현
- 사용량 급증 탐지의 AI/통계 기반 고도화 (2단계와 동일 — 규칙 기반 임계치만)
- 병원 포털 인증 UI (운영자 대시보드는 "운영 콘솔(Admin UI)" 절 참고 — API key 기반으로 구현됨. 실제
  로그인/세션(OAuth) 전환은 여전히 다음 단계)
- mTLS/디바이스 인증서 기반 강화된 device 인증으로 전환
- 실제 object storage(S3/Azure Blob) 연동 — 현재는 `IArtifactStorage`의 로컬 파일시스템 구현체만 존재
  (release artifact와 4단계 진단 번들이 함께 이 인터페이스를 쓰므로, 교체 시 두 용도 모두 자동 이전됨)
- `UsageMonthlySummary`/`UsageAuthorization`/`UpdatePlanService`의 온라인 판단 경로에 대한 명시적 행 잠금
- **(4단계에서 넘어온 항목)** 진단 번들의 클라이언트 측 AES-256 봉투 암호화(현재는 TLS + private
  storage + server-side encryption이 최소 보장선), `GET /api/devices/diagnostic-profiles` 같은
  프로필 카탈로그 조회 API(현재는 Local Agent의 로컬 collector map과 중앙 DB 프로필을 나란히
  수동 유지), `pbx.ari_connection_status` collector의 실제 구현(pbx 서비스와의 교차 연동 필요),
  AI 기반 로그 분석/자동 원인 추정, Windows 클라이언트(HUBONE 데스크톱 앱)의 진단 수집 지원

---

## 빌드 / 테스트

```bash
cd hubone-control-plane
dotnet build                      # 전체 솔루션 빌드 — 0 Warning / 0 Error 확인됨
dotnet test                       # ControlPlane.Tests(172) + LocalAgent.Tests(36) + Updater.Tests(11) = 219 통과 확인됨
```

### 완료 기준 테스트 매핑 — 1단계

| # | 요구사항 | 테스트 |
|---|---|---|
| 1 | enrollment token 1회용 | `EnrollmentTests.EnrollmentToken_CannotBeUsedTwice` |
| 2 | 만료 토큰 등록 실패 | `EnrollmentTests.ExpiredEnrollmentToken_FailsEnrollment` |
| 3 | revoke된 Device 거부 | `DeviceAuthTests.RevokedDevice_HeartbeatAndEntitlementAreRejected` |
| 4 | 유효한 credential만 heartbeat 가능 | `DeviceAuthTests.ValidCredential_CanSendHeartbeat` / `InvalidCredential_HeartbeatIsRejected` |
| 5 | 서명 변조 시 거부 | `EntitlementCacheStoreTests.TamperedCacheFile_IsRejectedBySignatureVerification` / `EntitlementSignedByDifferentKey_IsRejected` |
| 6 | 오프라인 시 마지막 유효 entitlement 사용 | `EntitlementCacheStoreTests.ValidSignedEntitlement_CanBeSavedAndReloaded_EvenWithoutNetworkAccess` |
| 7 | grace 기간 중 구독 기능 유지 | `EntitlementEvaluatorTests.WithinGracePeriod_SubscriptionFeaturesRemainEnabled` |
| 8 | grace 이후 구독 기능 비활성 | `EntitlementEvaluatorTests.AfterGracePeriod_SubscriptionFeaturesAreDisabled` |
| 9 | `core.local_operations` 항상 활성 | `EntitlementEvaluatorTests.CoreLocalOperations_*` (2건) |
| 10 | heartbeat에 환자 정보 필드 없음 | `HeartbeatPayloadShapeTests` (2건, 화이트리스트 필드 검증) |
| 11 | entitlement 변경 audit log 기록 | `AdminEntitlementTests.UpdatingFeatureEntitlement_WritesAuditLogEntry` |
| 12 | 중앙 접속 일시 실패 시 서비스 중단 없이 재시도 | `ExponentialBackoffTests` (3건) + `ControlPlaneApiClientResilienceTests` (2건) |

### 완료 기준 테스트 매핑 — 2단계

| # | 요구사항 | 테스트 |
|---|---|---|
| 1 | 같은 EventId 중복 전송 → 1회만 반영 | `UsageIngestionTests.SameEventId_SubmittedMultipleTimes_IsOnlyAppliedOnce` |
| 2 | 오프라인 이벤트 로컬 큐 보존, 재시작 후에도 유지 | `UsageQueueStoreTests.EnqueuedItem_SurvivesCreatingANewStoreInstance_SimulatingProcessRestart` |
| 3 | 복구 후 순차 동기화 | `UsageQueueStoreTests.DueBatch_ReturnsItemsInCreationOrder_ForSequentialSyncing` / `AcknowledgedItems_AreExcludedFromFutureDueBatches` |
| 4 | SaaS 장애가 로컬 핵심 기능을 막지 않음 | `LocalUsageAuthorizationServiceTests.CentralUnreachable_DoesNotThrow_AndRespondsPromptlyWithOfflineDecision` |
| 5 | entitlement 비활성 시 authorization 거부 | `UsageAuthorizationEvaluatorTests.EntitlementInactive_IsDenied` + `UsageAuthorizationApiTests.Authorize_WhenRequiredFeatureEntitlementInactive_IsDenied` |
| 6 | 포함량 이내 요청 승인 | `UsageAuthorizationEvaluatorTests.WithinIncludedQuantity_IsApproved` + `UsageAuthorizationApiTests.Authorize_WithinIncludedQuantity_IsApproved` |
| 7 | hard limit 초과 시 거부/승인대기 | `UsageAuthorizationEvaluatorTests.ExceedsHardLimit_RequiresApproval` / `ExceedsIncludedQuantity_WithoutOverage_IsDenied` |
| 8 | 오프라인 emergency allowance 범위 내 `ApprovedOffline` | `UsageAuthorizationEvaluatorTests.Offline_WithinEmergencyAllowance_IsApprovedOffline` |
| 9 | emergency allowance 초과 시 해당 기능만 거부, core 유지 | `UsageAuthorizationEvaluatorTests.Offline_ExceedsEmergencyAllowance_IsDenied_ButOnlyThisService` / `CoreLocalOperations_IsAlwaysApproved_RegardlessOfUsageOrEntitlement` |
| 10 | 실패/취소 시 과금 미반영 | `UsageAuthorizationApiTests.Complete_WithFailedOutcome_DoesNotCountTowardConsumedQuantity` / `UsageIngestionTests.FailedOrCancelledEvents_DoNotCountTowardConsumedQuantity` |
| 11 | 사용량 이벤트에 환자정보 필드 없음 | `UsageEventShapeTests` (2건) |
| 12 | 50/80/100% 임계치 알림 중복 방지 | `UsageAlertDedupeTests.ThresholdAlerts_AreNotDuplicated_AcrossMultipleIngestionsInSamePeriod` |
| 13 | 수동 조정은 별도 adjustment 이벤트로 기록 | `UsageAdjustmentTests.ManualAdjustment_CreatesSeparateEvent_AndDoesNotRewriteLedger` |
| 14 | policy 변경/수동 조정 AuditLog 기록 | `UsageAdjustmentTests.ManualAdjustment_And_PolicyChange_AreBothRecordedInAuditLog` |
| 15 | Tenant 간 사용량 전송/조회 불가 | `UsageTenantIsolationTests.DeviceOfTenantA_CannotAffectOrLeakIntoTenantB_UsageData` |
| 16 | 월 변경 시 새 billing period summary 생성 | `UsageIngestionTests.NewBillingPeriod_CreatesSeparateSummary_WithIsolatedConsumedQuantity` |

추가로 `LocalUsageAuthorizationServiceTests.Offline_ServiceDoesNotSupportOfflineAllowance_IsDenied_WhenCentralUnreachable` /
`Report_EnqueuesUsageEventLocally_ForLaterSync`, `UsageQueueStoreTests.MaxPendingItems_Exceeded_RefusesNewEnqueue_WithoutThrowing`
등이 "중앙 대납 기능의 오프라인 차단"과 "로컬 큐 idempotency/디스크 보호" 요구사항을 보강한다.

### 완료 기준 테스트 매핑 — 3단계

| # | 요구사항 | 테스트 |
|---|---|---|
| 1 | 유효하지 않은 manifest signature는 업데이트되지 않는다 | `UpdateOrchestratorTests.InvalidManifestSignature_DoesNotSwitchCurrent` |
| 2 | SHA-256이 맞지 않는 artifact는 설치되지 않는다 | `UpdateOrchestratorTests.ArtifactShaMismatch_DoesNotInstall` |
| 3 | 실행 중인 current release 파일을 직접 덮어쓰지 않는다 | `UpdateOrchestratorTests.SuccessfulUpdate_NeverModifiesThePreviousReleaseFilesInPlace` |
| 4 | backup 실패 시 버전 전환이 일어나지 않는다 | `UpdateOrchestratorTests.BackupFailure_PreventsVersionSwitch` |
| 5 | 통화 중이면 설치가 연기된다 | `UpdateOrchestratorTests.ActiveCalls_DefersInstallation` |
| 6 | maintenance window 밖에서는 설치되지 않는다 | `UpdateOrchestratorTests.OutsideMaintenanceWindow_PreparesButDoesNotInstall` + `MaintenanceWindowEvaluatorTests`(순수 함수, 4건) |
| 7 | 정상 종료 실패 시 기존 버전 재시작 + update 중단 | `UpdateOrchestratorTests.GracefulStopTimeout_RestartsOldVersionAndAbortsUpdate` |
| 8 | health check 실패 시 자동 rollback | `UpdateOrchestratorTests.HealthCheckFailure_TriggersAutomaticRollback_AndEndsHealthy` |
| 9 | rollback 후 health check 성공해야 `RolledBack`으로 종료 | 위 테스트(성공 케이스) + `RollbackHealthCheckAlsoFails_EndsAsFailedWithCriticalErrorCode`(실패 케이스) |
| 10 | 같은 실패 버전은 자동 재시도되지 않음 | `UpdatePlanApiTests.SameFailedTargetVersion_IsNotOfferedAgainWithoutOperatorAction` |
| 11 | 전원 장애 모의 후 재부팅 시 마지막 정상 버전으로 복구 | `UpdateOrchestratorTests.RecoverAfterSimulatedPowerLoss_RestoresLastKnownGoodVersion` |
| 12 | 중앙 SaaS/API 중단되어도 현재 서비스 정상 동작 | `UpdateOrchestratorTests.NoPlan_DoesNothing`(Updater는 plan이 없으면 아무 것도 건드리지 않음) — 1단계 `ControlPlaneApiClientResilienceTests`와 같은 원칙 |
| 13 | Device는 자신에게 배정된 plan만 조회 가능 | `UpdatePlanApiTests.Device_OnlySeesItsOwnAssignedPlan` |
| 14 | Withdrawn release는 미설치 장비에서 설치되지 않음 | `UpdatePlanApiTests.WithdrawnRelease_IsNotServedToDeviceThatHasNotStartedInstalling` |
| 15 | update status/rollback 결과가 heartbeat/운영자 API에 반영 | `UpdatePlanApiTests.CompletionIsReflectedInDeviceVersionAndAdminHistory` |
| 16 | 자동 migration이 backward-compatible 규칙을 위반하지 않음 | `MigrationSafetyTests.GeneratedMigrations_ContainNoDestructiveOperations` |
| 17 | updater 로그/중앙 전송 데이터에 PII·secret 없음 | `UpdateEventShapeTests` (3건) |

### 완료 기준 테스트 매핑 — 4단계

| # | 요구사항 | 테스트 |
|---|---|---|
| 1 | 병원 승인 전에는 번들이 만들어지지 않는다 | `SupportDiagnosticFlowTests.UploadUrl_IsRejected_WhenRequestNotApproved` |
| 2 | 거부/만료된 요청은 수집되지 않는다 | `SupportDiagnosticFlowTests.UploadUrl_IsRejected_ForTerminalNonApprovedStates` (Rejected/Expired) |
| 3 | device는 자기 앞으로 온 요청만 본다 | `SupportDiagnosticFlowTests.PendingSupportRequests_OnlyReturnsRequestsForThatDevice` |
| 4 | 번들 조회/접근은 tenant로 격리된다 | `SupportDiagnosticFlowTests.AdminBundleAccess_IsIsolatedByTenant` |
| 5 | allowlist 밖 데이터는 애초에 수집되지 않는다 | `DiagnosticCollectorTests.CollectAsync_UnknownProfile_CollectsNothing` / `CollectAsync_SystemSnapshotProfile_OnlyCollectsAllowlistedComputedItems` |
| 6 | 전화/이메일/토큰/비밀번호/SIP/DB 비밀번호 마스킹 | `RegexLogRedactorTests` (9건) |
| 7 | 수집 실패/제외 파일은 안전한 사유로만 기록됨 | `DiagnosticCollectorTests.CollectAsync_UnavailableFileSources_AreExcludedWithSafeReasonCode` |
| 8 | 번들에 환자명/전화번호/메시지/통화녹음이 없음 | `SupportEventShapeTests` (7개 타입) + `DiagnosticCollectorTests.CollectAsync_RedactsSecretsBeforeWritingToBundle_AndCountsAreSafe`(실제 마스킹 결과 확인) |
| 9 | 체크섬 불일치 시 번들이 Available로 전환되지 않음 | `SupportDiagnosticFlowTests.Complete_WithMismatchedChecksum_DoesNotMakeBundleAvailable` |
| 10 | 성공 업로드 후 로컬 임시 파일 삭제 | `DiagnosticCollectorTests.CollectAsync_ProducesZipAndManifest_ThenCleanupRemovesAllLocalArtifacts` |
| 11 | SaaS 중단이 HUBONE/PBX/로컬 DB에 영향 없음 | `DiagnosticCollector`/`SupportRequestStore`가 `ControlPlaneApiClient`/네트워크에 의존하지 않고 동작함(위 `DiagnosticCollectorTests` 전반이 네트워크 없이 통과) — 1/3단계의 같은 원칙 재확인 |
| 12 | 보존기간 만료 번들이 스토리지+DB에서 정리됨 | `SupportBundleCleanupTests.CleanupExpiredBundlesAsync_DeletesFromStorageAndMarksDbDeleted` |
| 13 | 만료된 다운로드 URL은 사용할 수 없음 | `SupportDiagnosticFlowTests.DownloadToken_ExpiredSignature_IsRejected` |
| 14 | 요청/승인/거부/업로드/다운로드URL발급/삭제 전체 감사 로그 | `SupportDiagnosticFlowTests.FullFlow_ProducesCompleteAuditTrail` |
| 15 | `shell.execute`류 액션은 생성/실행될 수 없음 | `SupportDiagnosticFlowTests.RemoteAction_DisallowedActionCode_CannotBeCreated` (4개 금지 코드) |
| 16 | 허용된 액션도 승인 전에는 차단됨 | `SupportDiagnosticFlowTests.RemoteAction_Complete_IsRejected_BeforeApprovalAndExecution` |
| 17 | 원격조치가 임의 문자열을 shell에 넘기지 않음 | `RemoteActionAllowlistTests.RemoteActionCode_HasExactlyTheFiveApprovedValues` (enum 고정) + `RemoteActionExecutor`의 고정 switch/`ArgumentList` 구조 |
| 18 | Local Agent 재시작 후에도 승인 대기 상태 유지 | `SupportRequestStoreTests` (3건 — 진단요청/원격조치/로컬상태 전이 각각 재시작 시뮬레이션) |

### Docker Compose 기동 검증

이 환경에는 Docker가 설치되어 있지 않아 실제 `docker compose up`은 실행하지 못했다.
대신 다음을 확인했다.

- `deploy/docker-compose.yml`을 PyYAML로 파싱해 문법 오류 없음을 확인 (3단계 artifact storage 볼륨 추가 후에도 유효)
- Dockerfile이 참조하는 프로젝트/csproj 경로가 실제 솔루션 구조와 일치하는지 확인
- API가 `Testing` 환경이 아닐 때 `Database.Migrate()` + seed를 실행하도록 되어 있어,
  compose로 최초 기동 시 별도 조작 없이 스키마/샘플 데이터가 준비됨

**`Hubone.Updater`와 `Hubone.LocalAgent`는 docker-compose에 포함하지 않았다** — 둘 다 실제
systemd(`systemctl`)와 로컬 파일시스템(`/opt/hubone/...`)에 의존하는 병원 현장 서버 전용 프로세스라
컨테이너 안에서 의미 있게 재현하기 어렵고, 이 3단계의 검증 대상은 Control Plane API 쪽이기 때문이다.
Local Agent/Updater의 동작은 `Hubone.LocalAgent.Tests`/`Hubone.Updater.Tests`(진짜 파일시스템 사용)로
검증했고, 실제 배포 검증은 위 "서울프라임치과 Internal ring 적용 절차"를 따른다.

4단계(진단 번들)도 같은 이유로 별도 서비스/볼륨을 compose에 추가하지 않았다 — 진단 번들은
`hubone_control_plane_artifacts` 볼륨을 release artifact와 공유(`diagnostics/` 네임스페이스)하므로
API 컨테이너만으로 `AdminDiagnosticsController`/`DeviceSupportController` 흐름 전체(요청 생성 →
승인 시뮬레이션 → presigned upload/download URL)를 검증할 수 있다. Local Agent 쪽 수집/redaction은
`Hubone.LocalAgent.Tests`의 `DiagnosticCollectorTests`/`RegexLogRedactorTests`/`SupportRequestStoreTests`로
검증했다.

Docker가 있는 환경에서는 다음으로 API 쪽을 최종 검증할 것을 권장한다.

```bash
cd hubone-control-plane
cp deploy/.env.example deploy/.env
docker compose --env-file deploy/.env -f deploy/docker-compose.yml up --build
curl http://localhost:8080/health
```
