#!/usr/bin/env bash
# deploy/install-local-agent.sh — 병원 서버(온프레미스 HUBONE 스택)에 Local Agent를 설치한다.
# 반복 실행해도 안전하도록(idempotent) 만들었다 — 서비스 계정/디렉터리는 이미 있으면 건너뛰고,
# 빌드/배포/systemd 유닛/설정 파일은 매번 최신 값으로 다시 씌운다(운영자가 직접 만든
# /etc/hubone-agent/environment의 커스텀 튜닝 값은 이 스크립트가 건드리지 않는다 — 최초 설치 때만
# 이 스크립트가 파일을 만들고, 이후 값 변경은 운영자가 직접 /etc/hubone-agent/environment를 편집).
#
# 사용법 (최초 설치, 필수 3개 값):
#   ./deploy/install-local-agent.sh \
#     --control-plane-url https://saas.example.com/ \
#     --signing-public-key <CONTROLPLANE_SIGNING_PUBLIC_KEY_BASE64 값> \
#     --enrollment-token <Admin 콘솔/API에서 발급받은 1회용 토큰>
#
# 선택 값 (이 호스트에서 실제 systemd로 관리되는 서비스만 넣는다 — 여러 번 지정 가능):
#   --managed-service asterisk.service \
#   --managed-service hubone-pbx-guard.service \
#   --hubone-service-unit <deskchat systemd unit 이름, 아직 없으면 생략>
#   --pbx-service-unit asterisk.service
#   --database-service-unit <DB systemd unit 이름, sqlite 파일 기반이면 생략>
#   --asterisk-log-path /var/log/asterisk/full
#
# 중요: --hubone-service-unit / --pbx-service-unit / --database-service-unit에 실제로 존재하지
# 않는 이름을 넣으면 절대 안 된다 — SystemStatusCollector는 --managed-service 목록만 systemctl로
# 직접 조회하고, 이 세 값은 그 조회 결과에서 "찾아보기"만 한다. 목록에 없는 이름을 여기 넣으면
# systemctl이 조회조차 안 해서 안전하게 "unknown"으로 보고되지만, 반대로 존재하는데 --managed-service
# 목록에 빠뜨리면 아예 조회가 안 되어 상태를 놓친다. 생략하면 자동으로 "unknown" 처리된다.
#
# 이 스크립트는 리포지토리 루트(deploy/의 부모 디렉터리)를 기준으로 동작한다.

set -euo pipefail

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

CONTROL_PLANE_URL=""
SIGNING_PUBLIC_KEY=""
ENROLLMENT_TOKEN=""
MANAGED_SERVICES=()
HUBONE_SERVICE_UNIT="hubone-service-not-configured"
PBX_SERVICE_UNIT="pbx-service-not-configured"
DATABASE_SERVICE_UNIT="database-service-not-configured"
ASTERISK_LOG_PATH=""
HEARTBEAT_INTERVAL_SECONDS=1200

while [[ $# -gt 0 ]]; do
  case "$1" in
    --control-plane-url) CONTROL_PLANE_URL="$2"; shift 2 ;;
    --signing-public-key) SIGNING_PUBLIC_KEY="$2"; shift 2 ;;
    --enrollment-token) ENROLLMENT_TOKEN="$2"; shift 2 ;;
    --managed-service) MANAGED_SERVICES+=("$2"); shift 2 ;;
    --hubone-service-unit) HUBONE_SERVICE_UNIT="$2"; shift 2 ;;
    --pbx-service-unit) PBX_SERVICE_UNIT="$2"; shift 2 ;;
    --database-service-unit) DATABASE_SERVICE_UNIT="$2"; shift 2 ;;
    --asterisk-log-path) ASTERISK_LOG_PATH="$2"; shift 2 ;;
    --heartbeat-interval-seconds) HEARTBEAT_INTERVAL_SECONDS="$2"; shift 2 ;;
    -h|--help)
      sed -n '2,28p' "${BASH_SOURCE[0]}"
      exit 0
      ;;
    *) echo "[ERROR] Unknown option: $1" >&2; exit 1 ;;
  esac
done

log() { echo -e "\n\033[1;34m==> $*\033[0m"; }
warn() { echo -e "\033[1;33m[WARN] $*\033[0m" >&2; }
err() { echo -e "\033[1;31m[ERROR] $*\033[0m" >&2; }

if [[ -z "$CONTROL_PLANE_URL" || -z "$SIGNING_PUBLIC_KEY" ]]; then
  err "--control-plane-url 과 --signing-public-key 는 필수입니다."
  exit 1
fi

# enrollment-token은 최초 설치 시에만 필요하다 — 이미 등록된 재설치(binary 업데이트 등)라면
# device-credential.json이 이미 있으므로 생략 가능하게 한다.
if [[ -z "$ENROLLMENT_TOKEN" && ! -f /etc/hubone-agent/device-credential.json ]]; then
  err "--enrollment-token 이 필요합니다 (최초 설치이고 device-credential.json이 아직 없음)."
  exit 1
fi

log "1) 서비스 계정 + 디렉터리"
if ! id hubone &>/dev/null; then
  sudo useradd --system --no-create-home --shell /usr/sbin/nologin hubone
  echo "  hubone 시스템 계정 생성 완료"
else
  echo "  hubone 계정 이미 존재 — 건너뜀"
fi
sudo mkdir -p /opt/hubone-agent /etc/hubone-agent /var/lib/hubone-agent
sudo chown -R hubone:hubone /opt/hubone-agent /etc/hubone-agent /var/lib/hubone-agent
sudo chmod 700 /etc/hubone-agent /var/lib/hubone-agent

log "2) 빌드 + 배포"
if ! command -v dotnet &>/dev/null; then
  err ".NET SDK가 없습니다 — 먼저 설치하세요 (https://dotnet.microsoft.com/download)."
  exit 1
fi
SERVICE_WAS_RUNNING=0
if systemctl is-active --quiet hubone-agent.service 2>/dev/null; then
  SERVICE_WAS_RUNNING=1
  sudo systemctl stop hubone-agent.service
fi
PUBLISH_DIR="$(mktemp -d)"
dotnet publish "$REPO_DIR/src/Hubone.LocalAgent/Hubone.LocalAgent.csproj" -c Release -o "$PUBLISH_DIR"
sudo rm -rf /opt/hubone-agent/*
sudo cp -r "$PUBLISH_DIR"/* /opt/hubone-agent/
sudo chown -R hubone:hubone /opt/hubone-agent
rm -rf "$PUBLISH_DIR"

log "3) 설정 파일 (/etc/hubone-agent/environment)"
# 최초 설치 때만 새로 만든다 — 이미 있으면 운영자가 직접 튜닝한 값(HeartbeatIntervalSeconds 등)을
# 덮어쓰지 않도록 보존한다. 값을 바꾸고 싶으면 이 파일을 직접 편집한 뒤 서비스만 재시작하면 된다.
if [[ ! -f /etc/hubone-agent/environment ]]; then
  MANAGED_SERVICES_ENV=""
  for i in "${!MANAGED_SERVICES[@]}"; do
    MANAGED_SERVICES_ENV+="LocalAgent__ManagedServices__${i}=${MANAGED_SERVICES[$i]}
"
  done

  ENV_TMP="$(mktemp)"
  cat > "$ENV_TMP" <<EOF
# /etc/hubone-agent/environment — install-local-agent.sh가 생성함 ($(date -u +%FT%TZ))
DOTNET_ENVIRONMENT=Production

LocalAgent__ControlPlaneBaseUrl=${CONTROL_PLANE_URL}
LocalAgent__SigningPublicKeyBase64=${SIGNING_PUBLIC_KEY}

LocalAgent__EnrollmentTokenFilePath=/etc/hubone-agent/enrollment-token.txt
LocalAgent__CredentialFilePath=/etc/hubone-agent/device-credential.json
LocalAgent__EntitlementCacheFilePath=/var/lib/hubone-agent/entitlement-cache.json
LocalAgent__StatusFilePath=/var/lib/hubone-agent/status.json

LocalAgent__HeartbeatIntervalSeconds=${HEARTBEAT_INTERVAL_SECONDS}
LocalAgent__EntitlementRefreshIntervalSeconds=86400
LocalAgent__GracePeriodDays=30

LocalAgent__AgentVersion=0.1.0

${MANAGED_SERVICES_ENV}LocalAgent__HuboneServiceUnitName=${HUBONE_SERVICE_UNIT}
LocalAgent__PbxServiceUnitName=${PBX_SERVICE_UNIT}
LocalAgent__DatabaseServiceUnitName=${DATABASE_SERVICE_UNIT}
LocalAgent__DiskPathToMonitor=/

LocalAgent__UsageQueueDbPath=/var/lib/hubone-agent/usage-queue.db
LocalAgent__UsagePolicyCacheFilePath=/var/lib/hubone-agent/usage-policy-cache.json
LocalAgent__UsageQueueSyncIntervalSeconds=60
LocalAgent__UsageQueueBatchSize=50
LocalAgent__UsageQueueRetentionDays=14
LocalAgent__UsageQueueMaxPendingItems=20000

# 반드시 127.0.0.1 유지 — 외부 노출 금지.
LocalAgent__LocalHttpListenAddress=127.0.0.1
LocalAgent__LocalHttpPort=7089
LocalAgent__LocalUsageAuthorizationTtlMinutes=10

LocalAgent__SupportRequestDbPath=/var/lib/hubone-agent/support-requests.db
LocalAgent__SupportPollIntervalSeconds=300
LocalAgent__DiagnosticTempDirectory=/var/lib/hubone-agent/diagnostic-tmp

LocalAgent__HuboneApplicationLogFilePath=
LocalAgent__LocalAgentLogFilePath=
LocalAgent__AsteriskLogFilePath=${ASTERISK_LOG_PATH}
LocalAgent__UpdaterAttemptLogFilePath=
LocalAgent__DiagnosticCollectorMaxLines=2000

LocalAgent__LocalAgentServiceUnitName=hubone-agent.service
LocalAgent__UpdaterServiceUnitName=hubone-updater.service
EOF
  sudo cp "$ENV_TMP" /etc/hubone-agent/environment
  rm -f "$ENV_TMP"
  echo "  새로 생성함"
else
  echo "  이미 존재 — 값 보존, 건드리지 않음 (직접 수정 필요 시 /etc/hubone-agent/environment 편집)"
fi
sudo chown hubone:hubone /etc/hubone-agent/environment
sudo chmod 600 /etc/hubone-agent/environment

sudo cp "$REPO_DIR/deploy/systemd/hubone-agent.service" /etc/systemd/system/hubone-agent.service

log "4) enrollment token 배치"
if [[ -n "$ENROLLMENT_TOKEN" ]]; then
  # -n echo + tee(root 소유로 생성됨) 뒤에 반드시 chown을 해야 한다 — 이 순서를 빠뜨리면
  # hubone 계정이 파일을 못 읽어 "Permission denied"로 계속 재시도만 하다가 등록에 실패한다
  # (2026-08-07 실제 배포에서 겪은 문제 — 재현 방지를 위해 스크립트로 고정).
  echo -n "$ENROLLMENT_TOKEN" | sudo tee /etc/hubone-agent/enrollment-token.txt > /dev/null
  sudo chown hubone:hubone /etc/hubone-agent/enrollment-token.txt
  sudo chmod 600 /etc/hubone-agent/enrollment-token.txt
  # 실제로 hubone 계정이 읽을 수 있는지 여기서 바로 검증 — 조용히 넘어가지 않는다.
  if ! sudo -u hubone test -r /etc/hubone-agent/enrollment-token.txt; then
    err "hubone 계정이 enrollment-token.txt를 읽을 수 없습니다 — 소유권/권한을 다시 확인하세요."
    exit 1
  fi
else
  echo "  --enrollment-token 생략됨 (기존 device-credential.json 사용)"
fi

log "5) 기동"
sudo systemctl daemon-reload
sudo systemctl enable --now hubone-agent.service
sleep 3
sudo systemctl status hubone-agent.service --no-pager -l || true

log "완료"
echo "확인: sudo journalctl -u hubone-agent.service -n 20 --no-pager"
echo "     'Enrolled successfully as device ...' 메시지가 보이면 정상입니다."
echo "기존 시스템 영향 없음도 함께 확인하세요 (deskchat/PBX/카카오 평소처럼 동작하는지)."
