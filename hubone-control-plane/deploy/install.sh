#!/usr/bin/env bash
# deploy/install.sh — 완전히 새 Ubuntu 기기에 HUBONE SaaS Control Plane(중앙 서버)을 설치한다.
# 반복 실행해도 안전하도록(idempotent) 만들었다 — 이미 되어 있는 단계는 건너뛰고,
# 이미 실서비스 값으로 바뀐 비밀값(.env)은 절대 덮어쓰지 않는다.
#
# 사용법:
#   ./deploy/install.sh                                   # Docker만 설치, 127.0.0.1:8080에만 노출
#   ./deploy/install.sh --domain control-plane.example.com --email ops@example.com
#                                                          # + nginx reverse proxy + Let's Encrypt TLS
#                                                          #   (인바운드 80/443을 직접 받는 전통적인 방식)
#   ./deploy/install.sh --cloudflare-tunnel-token <토큰> [--domain control-plane.example.com]
#                                                          # + nginx(로컬 전용, certbot 없음) + Cloudflare Tunnel
#                                                          #   (인바운드 포트를 전혀 열지 않고 외부 노출, TLS는
#                                                          #    Cloudflare 엣지가 담당 — README "Cloudflare
#                                                          #    Tunnel로 노출하기" 절 참고). --domain은 nginx
#                                                          #    server_name 값으로만 쓰이고 생략 가능하다.
#   ./deploy/install.sh --configure-ufw --domain ... --email ...
#                                                          # + ufw 방화벽도 함께 설정 (OpenSSH+80/443만 허용)
#   ./deploy/install.sh --timezone Asia/Tokyo             # 기본은 Asia/Seoul(한국시간)
#
# --cloudflare-tunnel-token이 있으면 --domain을 같이 줘도 certbot은 돌리지 않는다(Cloudflare가 TLS 담당).
#
# 이 스크립트는 리포지토리 루트(deploy/의 부모 디렉터리)를 기준으로 동작한다 —
# 실행 위치가 아니라 스크립트 자신의 경로로 리포지토리를 찾는다.
#
# 참고: DB에 저장되는 모든 시각(CreatedAtUtc 등)은 서버 시간대와 무관하게 항상 UTC로 기록된다
# (애플리케이션 코드가 DateTime.UtcNow만 사용 — grep으로 확인됨). 여기서 맞추는 시간대는
# 크론 스케줄/로그 타임스탬프처럼 "사람이 보는" 시각에만 영향을 준다.

set -euo pipefail

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ENV_FILE="$REPO_DIR/deploy/.env"
ENV_EXAMPLE="$REPO_DIR/deploy/.env.example"
COMPOSE_FILE="$REPO_DIR/deploy/docker-compose.yml"

DOMAIN=""
CERTBOT_EMAIL=""
CLOUDFLARE_TUNNEL_TOKEN=""
CONFIGURE_UFW=0
SKIP_APT_UPGRADE=0
TIMEZONE="Asia/Seoul"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --domain) DOMAIN="$2"; shift 2 ;;
    --email) CERTBOT_EMAIL="$2"; shift 2 ;;
    --cloudflare-tunnel-token) CLOUDFLARE_TUNNEL_TOKEN="$2"; shift 2 ;;
    --configure-ufw) CONFIGURE_UFW=1; shift ;;
    --skip-apt-upgrade) SKIP_APT_UPGRADE=1; shift ;;
    --timezone) TIMEZONE="$2"; shift 2 ;;
    -h|--help)
      sed -n '2,23p' "${BASH_SOURCE[0]}"
      exit 0
      ;;
    *) echo "[ERROR] Unknown option: $1" >&2; exit 1 ;;
  esac
done

log() { echo -e "\n\033[1;34m==> $*\033[0m"; }
warn() { echo -e "\033[1;33m[WARN] $*\033[0m" >&2; }

if [[ $EUID -eq 0 ]]; then
  warn "root로 실행 중입니다. sudo 권한이 있는 일반 계정으로 실행하는 것을 권장합니다."
fi


# ── 1) 시스템 시간대 ──
log "1/10 시스템 시간대 확인/설정 (${TIMEZONE})"
CURRENT_TZ="$(timedatectl show --property=Timezone --value 2>/dev/null || cat /etc/timezone 2>/dev/null || echo unknown)"
if [[ "$CURRENT_TZ" == "$TIMEZONE" ]]; then
  log "이미 ${TIMEZONE}로 설정되어 있습니다."
else
  log "현재 ${CURRENT_TZ} → ${TIMEZONE}로 변경합니다."
  sudo timedatectl set-timezone "$TIMEZONE"
fi
timedatectl status 2>/dev/null | grep -E "Time zone|Local time" || true

# ── 2) 시스템 업데이트 + 기본 도구 ──
log "2/10 시스템 패키지 업데이트"
sudo apt-get update -y
if [[ $SKIP_APT_UPGRADE -eq 0 ]]; then
  sudo apt-get upgrade -y
fi
sudo apt-get install -y git curl ca-certificates openssl rsync

# ── 3) Docker 설치 ──
log "3/10 Docker 확인/설치"
if ! command -v docker &>/dev/null; then
  curl -fsSL https://get.docker.com | sudo sh
  sudo usermod -aG docker "$USER"
  warn "docker 그룹에 방금 추가됐습니다. 이 셸에서 sudo 없이 docker를 쓰려면 재로그인하거나 'newgrp docker'를 실행하세요."
  warn "이 스크립트의 나머지 docker 명령은 계속 sudo로 실행합니다."
  DOCKER_CMD="sudo docker"
else
  log "Docker가 이미 설치되어 있습니다: $(docker --version)"
  DOCKER_CMD="docker"
fi

# ── 4) (선택) 방화벽 ──
if [[ $CONFIGURE_UFW -eq 1 ]]; then
  log "4/10 ufw 방화벽 설정 (OpenSSH + 80/443만 허용)"
  sudo apt-get install -y ufw
  sudo ufw allow OpenSSH
  sudo ufw allow 80/tcp
  sudo ufw allow 443/tcp
  sudo ufw --force enable
else
  log "4/10 ufw 설정 건너뜀 (--configure-ufw로 활성화 가능)"
fi

# ── 5) .env 준비 ──
log "5/10 deploy/.env 준비"
if [[ ! -f "$ENV_FILE" ]]; then
  cp "$ENV_EXAMPLE" "$ENV_FILE"
  log "deploy/.env를 .env.example에서 새로 만들었습니다."
else
  log "deploy/.env가 이미 있습니다 — 기존 값을 존중하고, 아직 개발용 예시값으로 남아있는 항목만 교체합니다."
fi

# KEY=EXAMPLE_VALUE 형태가 아직 그대로면(=실서비스 값으로 안 바뀌었으면) NEW_VALUE로 교체.
# 이미 다른 값으로 바뀌어 있으면(=운영자가 직접 넣은 값) 절대 건드리지 않는다.
replace_if_still_placeholder() {
  local var_name="$1" placeholder_value="$2" new_value="$3"
  local current_line
  current_line="$(grep -E "^${var_name}=" "$ENV_FILE" || true)"
  if [[ "$current_line" == "${var_name}=${placeholder_value}" ]]; then
    sed -i "s|^${var_name}=.*|${var_name}=${new_value}|" "$ENV_FILE"
    echo "  - ${var_name} 교체됨"
  elif [[ -z "$current_line" ]]; then
    echo "${var_name}=${new_value}" >> "$ENV_FILE"
    echo "  - ${var_name} 추가됨"
  fi
}

replace_if_still_placeholder SERVER_TIMEZONE "Asia/Seoul" "$TIMEZONE"

# CLOUDFLARE_TUNNEL_TOKEN은 "아직 값이 없을 때만" 채우는 게 아니라, --cloudflare-tunnel-token으로
# 명시적으로 준 값이면 항상(재실행 시에도) 그 값으로 맞춘다 — 토큰을 회전시킬 때도 이 스크립트를
# 그대로 다시 쓸 수 있게 하기 위함이다. 플래그를 안 줬으면 기존 .env 값을 그대로 둔다.
if [[ -n "$CLOUDFLARE_TUNNEL_TOKEN" ]]; then
  if grep -qE '^CLOUDFLARE_TUNNEL_TOKEN=' "$ENV_FILE"; then
    sed -i "s|^CLOUDFLARE_TUNNEL_TOKEN=.*|CLOUDFLARE_TUNNEL_TOKEN=${CLOUDFLARE_TUNNEL_TOKEN}|" "$ENV_FILE"
  else
    echo "CLOUDFLARE_TUNNEL_TOKEN=${CLOUDFLARE_TUNNEL_TOKEN}" >> "$ENV_FILE"
  fi
  echo "  - CLOUDFLARE_TUNNEL_TOKEN 설정됨"
fi

# ── 6) .NET SDK 확인/설치 (keygen 1회 실행용 — 이후 dotnet ef 등에도 재사용 가능) ──
log "6/10 .NET SDK 확인/설치 (Ed25519 서명 키 생성용)"
export PATH="$PATH:$HOME/.dotnet:$HOME/.dotnet/tools"
if ! command -v dotnet &>/dev/null; then
  curl -fsSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 8.0 --install-dir "$HOME/.dotnet"
  if ! grep -q '.dotnet' "$HOME/.bashrc" 2>/dev/null; then
    echo 'export PATH="$PATH:$HOME/.dotnet:$HOME/.dotnet/tools"' >> "$HOME/.bashrc"
  fi
else
  log ".NET SDK가 이미 있습니다: $(dotnet --version)"
fi

# ── 7) 서명 키 / 관리자 API key / DB 비밀번호 생성 ──
log "7/10 운영용 비밀값 생성 (이미 실서비스 값으로 바뀐 항목은 건드리지 않습니다)"
KEYGEN_OUTPUT="$(cd "$REPO_DIR" && dotnet run --project src/Hubone.ReleaseTool -- keygen)"
SIGN_SEED="$(grep '^CONTROLPLANE_SIGNING_KEY_SEED_BASE64=' <<<"$KEYGEN_OUTPUT" | cut -d= -f2-)"
SIGN_PUB="$(grep '^CONTROLPLANE_SIGNING_PUBLIC_KEY_BASE64=' <<<"$KEYGEN_OUTPUT" | cut -d= -f2-)"
UPDATE_SEED="$(grep '^CONTROLPLANE_UPDATE_SIGNING_KEY_SEED_BASE64=' <<<"$KEYGEN_OUTPUT" | cut -d= -f2-)"
UPDATE_PUB="$(grep '^CONTROLPLANE_UPDATE_SIGNING_PUBLIC_KEY_BASE64=' <<<"$KEYGEN_OUTPUT" | cut -d= -f2-)"

replace_if_still_placeholder CONTROLPLANE_SIGNING_KEY_SEED_BASE64 "vJWsH7Rv/6Q6YY5Tf33x/TcwBI4eaJ4jgASCGQwUlDs=" "$SIGN_SEED"
replace_if_still_placeholder CONTROLPLANE_SIGNING_PUBLIC_KEY_BASE64 "p4Emuh+7wXM93r6JDTlwkEJ2sWOIWYdV/tT/zofP4t8=" "$SIGN_PUB"
replace_if_still_placeholder CONTROLPLANE_UPDATE_SIGNING_KEY_SEED_BASE64 "ZGr/rFQXuUwW+tVH2/EjocnxgC1uoG4r+vQCA6VU340=" "$UPDATE_SEED"
replace_if_still_placeholder CONTROLPLANE_UPDATE_SIGNING_PUBLIC_KEY_BASE64 "oKUpje6F6JvKNznmekc5OfL7jo/d1VCfDz7TrsAKFqQ=" "$UPDATE_PUB"
replace_if_still_placeholder CONTROLPLANE_ADMIN_API_KEY "dev-admin-key-change-me" "$(openssl rand -hex 32)"
replace_if_still_placeholder POSTGRES_PASSWORD "hubone_dev_password" "$(openssl rand -hex 24)"
replace_if_still_placeholder GRAFANA_ADMIN_PASSWORD "change-me-on-first-login" "$(openssl rand -hex 16)"

warn "위에서 SEED 값이 생성된 키는 이 기기 밖으로 절대 유출되면 안 됩니다 — deploy/.env는 git에 커밋되지 않습니다(확인됨: .gitignore)."
warn "Local Agent 설정에는 SEED가 아니라 PUBLIC KEY만 배포하세요 (README '운영 배포 시 반드시 변경해야 할 값' 절 참고)."

# ── 8) 기동 ──
log "8/10 docker compose 빌드 + 기동"
cd "$REPO_DIR"

COMPOSE_ARGS=(--env-file deploy/.env -f "$COMPOSE_FILE")
# .env에 실제로 토큰이 들어있어야만 cloudflare 프로필을 켠다 — 플래그를 안 줘도 이전 실행에서
# 이미 설정돼 있으면 계속 켜진 채로 재실행되게 하기 위함(idempotent).
if grep -qE '^CLOUDFLARE_TUNNEL_TOKEN=.+' "$ENV_FILE"; then
  COMPOSE_ARGS+=(--profile cloudflare)
fi

$DOCKER_CMD compose "${COMPOSE_ARGS[@]}" up -d --build

log "API가 뜰 때까지 대기 중..."
for i in $(seq 1 30); do
  if curl -fsS "http://localhost:$(grep -E '^API_PORT=' "$ENV_FILE" | cut -d= -f2 || echo 8080)/health" &>/dev/null; then
    log "API가 정상적으로 응답합니다."
    break
  fi
  if [[ $i -eq 30 ]]; then
    warn "60초 넘게 기다렸는데 /health가 응답하지 않습니다. 'docker compose -f deploy/docker-compose.yml logs api'로 확인하세요."
  fi
  sleep 2
done

# ── 9) (선택) nginx + TLS ──
if [[ -n "$CLOUDFLARE_TUNNEL_TOKEN" ]]; then
  log "9/10 nginx(로컬 전용, TLS 없음) 설정 — TLS는 Cloudflare Tunnel이 담당"
  sudo apt-get install -y nginx
  sed "s/__DOMAIN__/${DOMAIN:-_}/g" "$REPO_DIR/deploy/nginx/hubone-control-plane.conf.template" \
    | sudo tee "/etc/nginx/sites-available/hubone-control-plane" > /dev/null
  sudo ln -sf "/etc/nginx/sites-available/hubone-control-plane" "/etc/nginx/sites-enabled/hubone-control-plane"
  sudo nginx -t
  sudo systemctl reload nginx
  warn "Cloudflare Zero Trust 대시보드(Networks > Tunnels > 해당 터널 > Public Hostname)에서"
  warn "  Service를 http://localhost:80 으로 지정해야 실제로 연결됩니다 — 이 스크립트가 대신 해줄 수 없습니다."
elif [[ -n "$DOMAIN" ]]; then
  log "9/10 nginx 리버스 프록시 + Let's Encrypt TLS 설정 (도메인: $DOMAIN)"
  sudo apt-get install -y nginx certbot python3-certbot-nginx
  sed "s/__DOMAIN__/$DOMAIN/g" "$REPO_DIR/deploy/nginx/hubone-control-plane.conf.template" \
    | sudo tee "/etc/nginx/sites-available/hubone-control-plane" > /dev/null
  sudo ln -sf "/etc/nginx/sites-available/hubone-control-plane" "/etc/nginx/sites-enabled/hubone-control-plane"
  sudo nginx -t
  sudo systemctl reload nginx

  CERTBOT_ARGS=(--nginx -d "$DOMAIN" --non-interactive --agree-tos --redirect)
  if [[ -n "$CERTBOT_EMAIL" ]]; then
    CERTBOT_ARGS+=(-m "$CERTBOT_EMAIL")
  else
    CERTBOT_ARGS+=(--register-unsafely-without-email)
    warn "--email 없이 진행합니다 — 인증서 만료 알림을 받지 못합니다. 가능하면 --email을 지정하세요."
  fi
  sudo certbot "${CERTBOT_ARGS[@]}"
else
  log "9/10 nginx/TLS 설정 건너뜀 (--domain <도메인> --email <이메일> 또는 --cloudflare-tunnel-token <토큰>으로 활성화 가능)"
  warn "지금 상태로는 API가 127.0.0.1:8080에만 열려 있어 이 서버 밖에서는 접근할 수 없습니다."
fi

# ── 10) 요약 ──
log "10/10 설치 완료"
API_PORT_VALUE="$(grep -E '^API_PORT=' "$ENV_FILE" | cut -d= -f2 || echo 8080)"
echo "-----------------------------------------------------------------"
if [[ -n "$CLOUDFLARE_TUNNEL_TOKEN" ]]; then
  HOST_LABEL="${DOMAIN:-<Cloudflare Public Hostname>}"
  echo "  Swagger:     https://$HOST_LABEL/swagger"
  echo "  운영 콘솔:    https://$HOST_LABEL/admin/"
  echo "  Health:      https://$HOST_LABEL/health"
  echo "  (Cloudflare 대시보드에서 Public Hostname → http://localhost:80 연결을 반드시 확인하세요)"
elif [[ -n "$DOMAIN" ]]; then
  echo "  Swagger:     https://$DOMAIN/swagger"
  echo "  운영 콘솔:    https://$DOMAIN/admin/"
  echo "  Health:      https://$DOMAIN/health"
else
  echo "  Swagger:     http://localhost:${API_PORT_VALUE}/swagger"
  echo "  운영 콘솔:    http://localhost:${API_PORT_VALUE}/admin/"
  echo "  Health:      http://localhost:${API_PORT_VALUE}/health"
fi
echo "  Admin API key(deploy/.env의 CONTROLPLANE_ADMIN_API_KEY)로 운영 콘솔에 로그인하세요."
echo "  서버 시간대: ${TIMEZONE} (DB 저장 시각은 항상 UTC — 화면/로그 표시만 이 시간대를 따른다)"
echo ""
echo "  Grafana/Prometheus는 외부에 열려있지 않습니다(127.0.0.1 바인딩) — SSH 터널로 접근:"
echo "    ssh -L 3000:localhost:3000 -L 9090:localhost:9090 $(whoami)@<이 서버 주소>"
echo "    이후 로컬에서 http://localhost:3000 (Grafana, admin / deploy/.env의 GRAFANA_ADMIN_PASSWORD)"
echo ""
echo "  로컬 백업(DB+아티팩트)은 자동으로 설정되지 않았습니다. crontab -e에 추가를 권장합니다:"
echo "    0 3 * * * $REPO_DIR/deploy/backup-db.sh >> /var/log/hubone-cp-backup.log 2>&1"
echo ""
echo "  NAS/오프사이트 반출까지 원하면 deploy/.env에 BACKUP_NAS_SSH_TARGET 등을 설정한 뒤:"
echo "    30 3 * * * $REPO_DIR/deploy/backup-offsite.sh >> /var/log/hubone-cp-backup-offsite.log 2>&1"
echo "  (자세한 내용은 README '백업 및 재해복구' 절 참고)"
echo "-----------------------------------------------------------------"
