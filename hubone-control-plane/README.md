# HUBONE SaaS Control Plane — 1단계

병원 현장 설치형 HUBONE(서버+데스크톱 앱)과 별도로 동작하는 중앙 Control Plane.
장비 등록, 서명된 구독/기능 권한(entitlement) 발급, heartbeat 기반 상태 모니터링,
최소 운영자 API를 제공한다.

**핵심 원칙**: 병원 현장은 인터넷/중앙 SaaS/구독 결제 상태와 무관하게 항상 동작해야 한다.
이 리포지토리는 그 원칙을 지키기 위해 다음을 강제한다.

- 중앙은 병원 데이터(환자명, 전화번호, 메시지, 통화, 진료 기록)를 절대 저장/전송받지 않는다.
- `core.local_operations` 기능은 어떤 상황(중앙 장애, 서명 검증 실패, 구독 만료, 캐시 없음)에서도 항상 활성으로 평가된다.
- entitlement 만료 후 기본 30일 grace 기간 동안 구독 기능이 유지되고, grace 이후에도 로컬 핵심 기능은 잠기지 않는다.
- 중앙 → 병원 장비로의 접속 경로는 존재하지 않는다. 항상 Local Agent가 outbound HTTPS로만 접속한다.
- 원격 쉘, 임의 명령 실행 기능은 없다.

## 이번 단계에서 구현한 것 / 하지 않은 것

**구현함**: 중앙 Control Plane API, 병원 서버용 Local Agent, Ed25519 서명 entitlement +
오프라인 캐시, 최소 운영자 API(Swagger UI), enrollment token / device credential 흐름,
audit log, Docker Compose 개발환경.

**구현하지 않음** (요구사항에 따라 이번 단계 범위 밖):
PG 결제·자동 청구·세금계산서, 실제 사용량 과금, 실제 원격 업데이트/롤백 실행, 원격 쉘/임의 명령
실행, 환자 정보·통화 녹취·메시지 본문·진료 데이터의 중앙 전송, Windows 클라이언트 자동 업데이트.

---

## 리포지토리 구조

```text
hubone-control-plane/
  src/
    Hubone.Shared/                    entitlement 모델, EntitlementEvaluator(순수 함수),
                                       Ed25519 signer/verifier, Device API DTO — Api/LocalAgent 공용
    Hubone.ControlPlane.Domain/       Tenant/Site/Device/Subscription/FeatureEntitlement/
                                       DeviceHeartbeat/AuditLog 엔터티
    Hubone.ControlPlane.Infrastructure/  EF Core DbContext, PostgreSQL 마이그레이션,
                                       entitlement 발급 서비스, audit log 서비스, seed data
    Hubone.ControlPlane.Api/          ASP.NET Core Web API (운영자 API + Device API), Swagger
    Hubone.LocalAgent/                Worker Service (systemd로 실행). enroll/heartbeat/
                                       entitlement 갱신, 서명 검증 캐시, 시스템 상태 수집
  tests/
    Hubone.ControlPlane.Tests/        Api 통합 테스트(WebApplicationFactory) + Evaluator 단위 테스트
    Hubone.LocalAgent.Tests/          캐시 서명 검증, backoff, API 클라이언트 복원력 테스트
  deploy/
    docker-compose.yml                PostgreSQL + Api 로컬 개발환경
    .env.example                      환경변수 예시 (실제 비밀값 아님, 개발 전용 키 포함)
    systemd/hubone-agent.service      Local Agent systemd unit 예시
    local-agent/environment.example   Local Agent EnvironmentFile 예시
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
  Tenant가 하나도 없으면 seed data(데모 병원 1개, Site 1개, `beta` plan, 예시 entitlement)를 넣는다.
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
(이번 구현 완료 시점 기준 pending 없음).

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

# 5) heartbeat (Local Agent가 5분마다 자동 전송하는 것과 동일)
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
   토큰 파일 삭제(1회용 보장) → 5분 간격 heartbeat 시작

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

---

## 다음 단계에서 구현할 범위 (이번 단계 밖)

- PG 결제 연동, 자동 청구/세금계산서, 실사용량 과금
- 실제 원격 업데이트 배포/롤백 실행 (`remote.updates` feature는 이번 단계에서 데이터 모델과
  entitlement 플래그만 존재하고 실행 로직은 없음)
- `remote.diagnostics` 등 진단 기능의 실제 원격 조회 (원격 쉘/임의 명령 실행은 어떤 단계에서도 넣지 않을 것)
- Windows 클라이언트(HuBone 앱) 자체의 Control Plane 연동 및 자동 업데이트
- 운영자 대시보드 UI (현재는 Swagger + API만 제공)
- mTLS/디바이스 인증서 기반 강화된 device 인증으로 전환
- Object Storage 연동 (릴리스 아티팩트, 로그 번들)

---

## 빌드 / 테스트

```bash
cd hubone-control-plane
dotnet build                      # 전체 솔루션 빌드 — 0 Warning / 0 Error 확인됨
dotnet test                       # Hubone.ControlPlane.Tests(20) + Hubone.LocalAgent.Tests(8) = 28 통과 확인됨
```

### 완료 기준 테스트 매핑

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
