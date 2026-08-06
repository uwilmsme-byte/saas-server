# HUBONE SaaS Control Plane — 1~2단계

병원 현장 설치형 HUBONE(서버+데스크톱 앱)과 별도로 동작하는 중앙 Control Plane.

- **1단계**: 장비 등록, 서명된 구독/기능 권한(entitlement) 발급, heartbeat 기반 상태 모니터링, 최소 운영자 API
- **2단계**: 기능별 사용량 계량, 병원별 월 포함량/한도/오프라인 emergency allowance, 사용 전
  Usage Authorization, Local Agent의 내구성 있는 오프라인 usage 큐, 운영자/병원용 사용량 조회 API,
  사용량 알림, 가격표(RateCard) 버전 관리 준비

**핵심 원칙**: 병원 현장은 인터넷/중앙 SaaS/구독 결제 상태와 무관하게 항상 동작해야 한다.
이 리포지토리는 그 원칙을 지키기 위해 다음을 강제한다.

- 중앙은 병원 데이터(환자명, 전화번호, 메시지, 통화, 진료 기록)를 절대 저장/전송받지 않는다.
- `core.local_operations` 기능은 어떤 상황(중앙 장애, 서명 검증 실패, 구독 만료, 캐시 없음, 사용량 초과)에서도 항상 활성으로 평가된다.
- entitlement 만료 후 기본 30일 grace 기간 동안 구독 기능이 유지되고, grace 이후에도 로컬 핵심 기능은 잠기지 않는다.
- 중앙 → 병원 장비로의 접속 경로는 존재하지 않는다. 항상 Local Agent가 outbound HTTPS로만 접속한다.
- 원격 쉘, 임의 명령 실행 기능은 없다.
- **(2단계)** 중앙이 대신 결제/중계하는 유료 기능은 중앙 접속이 끊기면 사용할 수 없다. 병원이 자체
  API key로 직접 쓰는 외부 서비스는 애초에 이 체계를 거치지 않으므로 영향받지 않는다 (자세한 내용은
  "오프라인 정책 차등" 절 참고).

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

**구현하지 않음** (요구사항에 따라 범위 밖):
PG 결제·자동 청구·세금계산서, 실제 결제 처리, 실제 원격 업데이트/롤백 실행, 원격 쉘/임의 명령
실행, 환자 정보·통화 녹취·메시지 본문·진료 데이터의 중앙 전송, 클라우드 AI 공급자별 실제 API 호출
구현, Windows 클라이언트 자동 업데이트, 사용량 급증 AI 탐지(초기엔 규칙 기반 임계치만).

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
    Hubone.ControlPlane.Infrastructure/
      Persistence/                   EF Core DbContext, PostgreSQL 마이그레이션 2개(1단계+2단계)
      Services/                      entitlement 발급, audit log
      Services/Usage/                정책 병합(UsagePolicyResolver), idempotent 원장 반영
                                      (UsageEventIngestionService), 월별 집계(UsageSummaryService),
                                      임계치 알림(UsageAlertService), 온라인 authorize/complete
                                      (UsageAuthorizationService), entitlement 게이팅(UsageEntitlementGate)
      Seed/                          seed data (1단계 + 2단계 usage catalog/plan/rate card)
    Hubone.ControlPlane.Api/
      Auth/                          Admin API key, Device credential, TenantPortalApiKey 3개 스킴
      Controllers/                   Admin/Devices(1단계) + AdminUsage/DeviceUsage/PortalUsage(2단계)
    Hubone.LocalAgent/                Worker Service + loopback 전용 ASP.NET Core 미니멀 API
      AgentWorker.cs                 enroll/heartbeat/entitlement 갱신 (usage 큐 요약을 heartbeat에 포함)
      Usage/                         UsageQueueStore(SQLite 내구 큐), LocalUsagePolicyCacheStore,
                                      LocalUsageAuthorizationService(온라인 우선, 오프라인 폴백),
                                      UsageQueueSyncWorker, "/local/usage/*" 엔드포인트
  tests/
    Hubone.ControlPlane.Tests/        Api 통합 테스트(WebApplicationFactory) + Evaluator 단위 테스트
                                       (1단계 20개 + 2단계 24개 = 44개)
    Hubone.LocalAgent.Tests/          캐시 서명 검증, backoff, API 클라이언트 복원력, usage 큐/오프라인
                                       authorization 테스트 (1단계 8개 + 2단계 9개 = 17개)
  deploy/
    docker-compose.yml                PostgreSQL + Api 로컬 개발환경
    .env.example                      환경변수 예시 (실제 비밀값 아님, 개발 전용 키 포함)
    systemd/hubone-agent.service      Local Agent systemd unit 예시
    local-agent/environment.example   Local Agent EnvironmentFile 예시 (2단계 usage 큐 설정 포함)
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
(이번 구현 완료 시점 기준 pending 없음). 현재 마이그레이션은 2개다: `InitialCreate`(1단계) →
`AddUsageMetering`(2단계 — Usage 관련 8개 테이블 + `DeviceHeartbeat`의 usage 큐 요약 컬럼 3개 추가).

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

---

## 운영 배포 시 반드시 변경해야 할 값

`deploy/.env.example`과 `appsettings.Development.json`에 들어있는 값은 **전부 로컬 개발 전용**이다.
운영 배포 전 최소한 다음을 교체해야 한다.

| 값 | 이유 |
|---|---|
| `ControlPlane__SigningKeySeedBase64` | 새 Ed25519 키 쌍 생성 필요 (`Ed25519Signer.GenerateNew()` 참고). 유출 시 임의 entitlement 위조 가능 |
| `ControlPlane__AdminApiKey` | 운영자 API 전체를 보호하는 유일한 값. 충분히 긴 랜덤값으로 교체 + 향후 OAuth로 전환 검토 |
| `POSTGRES_PASSWORD` | 운영 DB 비밀번호 |
| TLS 종료 | `docker-compose.yml`은 API를 평문 HTTP(8080)로 노출한다. 운영에서는 반드시 리버스 프록시/로드밸런서에서 HTTPS를 종료해야 한다 ("모든 API는 HTTPS를 전제로 한다") |
| Local Agent의 `SigningPublicKeyBase64` | 위 개인키에 대응하는 public key를 **API와 별개 경로로(out-of-band)** 배포해야 한다. Device API로 동적 조회하지 않는다 — 같은 채널로 배포하면 키 자체가 위조 공격에 노출되기 때문 |
| `TenantPortalApiKey` (2단계) | `POST /api/admin/tenants/{tenantId}/portal-api-keys`로 발급되는 원문은 응답에서 한 번만 노출된다. 병원 포털 통합 시 반드시 안전한 채널로 전달하고, 유출 의심 시 `portal-api-keys/revoke-all`로 즉시 폐기 |
| Local Agent의 `LocalHttpListenAddress` (2단계) | 반드시 `127.0.0.1`(기본값) 유지. `0.0.0.0` 등으로 바꾸면 다른 호스트에서 usage authorization을 호출/조작할 수 있게 된다 |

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

---

## 다음 단계에서 구현할 범위 (이번 단계 밖)

- **다음 단계(안전한 원격 업데이트 시스템)와의 연결점**: `remote.updates` FeatureCode, `UsageServiceCatalog`의
  확장 가능한 구조, `RateCard`/`RateCardItem`(업데이트 배포 자체는 과금 대상이 아니지만 버전 관리 패턴은
  재사용 가능), `AuditLog`의 append-only 감사 패턴, Local Agent의 exponential backoff + 내구성 큐
  패턴(업데이트 다운로드 상태도 동일하게 큐잉 가능)을 그대로 이어받을 수 있도록 설계했다. 다만 실제
  다운로드/적용/롤백 실행 로직은 이번 2단계에도 없다.
- PG 결제 연동, 자동 청구/세금계산서, 실제 결제 처리
- 클라우드 AI 공급자(Azure Speech, Grok/LLM 등)·SMS/LMS/MMS/알림톡/WhatsApp의 실제 API 호출 구현
  (이번 단계는 이들이 공통으로 붙을 수 있는 사용량 계량 체계만 준비)
- 사용량 급증 탐지의 AI/통계 기반 고도화 (이번 단계는 규칙 기반 임계치만; 학습 데이터가 쌓이는
  최초 2주는 단순 임계치만 쓰라는 요구사항도 코드가 아니라 운영 가이드로 남겨둠)
- `remote.diagnostics` 등 진단 기능의 실제 원격 조회 (원격 쉘/임의 명령 실행은 어떤 단계에서도 넣지 않을 것)
- Windows 클라이언트(HuBone 앱) 자체의 Control Plane 연동 및 자동 업데이트
- 운영자 대시보드 UI, 병원 포털 인증 UI (현재는 Swagger + API만 제공)
- mTLS/디바이스 인증서 기반 강화된 device 인증으로 전환
- Object Storage 연동 (릴리스 아티팩트, 로그 번들)
- `UsageMonthlySummary`/`UsageAuthorization` 갱신 경로의 명시적 행 잠금 (현재는 트랜잭션만)

---

## 빌드 / 테스트

```bash
cd hubone-control-plane
dotnet build                      # 전체 솔루션 빌드 — 0 Warning / 0 Error 확인됨
dotnet test                       # Hubone.ControlPlane.Tests(44) + Hubone.LocalAgent.Tests(17) = 61 통과 확인됨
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

### Docker Compose 기동 검증

이 환경에는 Docker가 설치되어 있지 않아 실제 `docker compose up`은 실행하지 못했다.
대신 다음을 확인했다.

- `deploy/docker-compose.yml`을 PyYAML로 파싱해 문법 오류 없음을 확인
- Dockerfile이 참조하는 프로젝트/csproj 경로가 실제 솔루션 구조와 일치하는지 확인
- API가 `Testing` 환경이 아닐 때 `Database.Migrate()` + seed를 실행하도록 되어 있어,
  compose로 최초 기동 시 별도 조작 없이 스키마/샘플 데이터가 준비됨

Docker가 있는 환경에서는 다음으로 최종 검증할 것을 권장한다.

```bash
cd hubone-control-plane
cp deploy/.env.example deploy/.env
docker compose --env-file deploy/.env -f deploy/docker-compose.yml up --build
curl http://localhost:8080/health
```
