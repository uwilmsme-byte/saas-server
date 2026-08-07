#!/usr/bin/env bash
# deploy/backup-db.sh — Control Plane 로컬 백업. DB뿐 아니라 이 서버가 들고 있는 데이터 전체를
# 하나의 타임스탬프 디렉터리로 묶는다(deploy/backup-offsite.sh가 이 디렉터리 통째로 NAS에 반출한다):
#   - PostgreSQL 전체 덤프 (tenant/device/usage/audit/entitlement/진단요청 메타데이터 등)
#   - artifacts 볼륨 (release 아티팩트 + 4단계 진단 번들 — pg_dump로는 안 잡히는 파일 데이터)
#   - deploy/.env의 암호화 사본 (서명 키/admin key/DB 비밀번호 — BACKUP_ENV_PASSPHRASE_FILE이
#     설정된 경우에만. 평문으로는 절대 백업하지 않는다)
#
# 이 스크립트 자체는 crontab을 건드리지 않는다 — 설치자가 직접 등록해야 한다.
#
# 사용법: deploy/backup-db.sh [백업 루트 디렉터리(기본 /var/backups/hubone-control-plane)]
# crontab 예시 (매일 새벽 3시, KST):
#   0 3 * * * /path/to/hubone-control-plane/deploy/backup-db.sh >> /var/log/hubone-cp-backup.log 2>&1

set -euo pipefail

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ENV_FILE="$REPO_DIR/deploy/.env"
BACKUP_ROOT="${1:-/var/backups/hubone-control-plane}"
RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-14}"

if [[ ! -f "$ENV_FILE" ]]; then
  echo "[ERROR] $ENV_FILE not found. Run deploy/install.sh first." >&2
  exit 1
fi

# shellcheck disable=SC1090
set -a; source "$ENV_FILE"; set +a

POSTGRES_USER="${POSTGRES_USER:-hubone}"
POSTGRES_DB="${POSTGRES_DB:-hubone_control_plane}"

cd "$REPO_DIR"
PG_CONTAINER="$(docker compose -f deploy/docker-compose.yml ps -q postgres)"
if [[ -z "$PG_CONTAINER" ]]; then
  echo "[ERROR] postgres container is not running (docker compose ps found nothing)." >&2
  exit 1
fi

STAMP="$(date +%Y%m%d-%H%M%S)"
RUN_DIR="$BACKUP_ROOT/$STAMP"
mkdir -p "$RUN_DIR"
echo "[INFO] Backup run directory: $RUN_DIR"

# 1) PostgreSQL 전체 덤프.
echo "[INFO] Dumping PostgreSQL ($POSTGRES_DB) ..."
docker exec "$PG_CONTAINER" pg_dump -U "$POSTGRES_USER" "$POSTGRES_DB" | gzip > "$RUN_DIR/db.sql.gz"
echo "[INFO]   db.sql.gz: $(du -h "$RUN_DIR/db.sql.gz" | cut -f1)"

# 2) artifacts 볼륨 (release 아티팩트 + 진단 번들). 컨테이너를 새로 띄우지 않고 named volume을
#    임시 alpine 컨테이너에 마운트해 tar로 묶는다 — 호스트의 실제 마운트 경로를 몰라도 된다.
# compose project name은 docker-compose.yml의 top-level `name:`(hubone-control-plane)을 따른다 —
# 리포지토리 디렉터리명과 무관하게 고정되어 있으므로 그 값을 직접 쓴다.
ARTIFACT_VOLUME="hubone-control-plane_hubone_control_plane_artifacts"
if docker volume inspect "$ARTIFACT_VOLUME" &>/dev/null; then
  echo "[INFO] Archiving artifacts volume ($ARTIFACT_VOLUME) ..."
  docker run --rm \
    -v "$ARTIFACT_VOLUME:/data:ro" \
    -v "$RUN_DIR:/backup" \
    alpine:3 \
    tar czf /backup/artifacts.tar.gz -C /data .
  echo "[INFO]   artifacts.tar.gz: $(du -h "$RUN_DIR/artifacts.tar.gz" | cut -f1)"
else
  echo "[WARN] Artifact volume '$ARTIFACT_VOLUME' not found — skipping (release/진단번들 데이터 없음이거나 볼륨명이 다름)." >&2
fi

# 3) deploy/.env — 서명 키 유실 시 배포된 모든 병원 서버 entitlement 검증이 깨지므로 반드시
#    백업 대상이어야 하지만, 평문으로 디스크/NAS에 남기지 않는다. 패스프레이즈 파일이 설정된
#    경우에만 대칭키 암호화해서 넣는다(파일 자체는 절대 git에 커밋하지 않는다).
if [[ -n "${BACKUP_ENV_PASSPHRASE_FILE:-}" && -f "$BACKUP_ENV_PASSPHRASE_FILE" ]]; then
  echo "[INFO] Encrypting deploy/.env ..."
  openssl enc -aes-256-cbc -pbkdf2 -salt \
    -in "$ENV_FILE" -out "$RUN_DIR/env.enc" \
    -pass "file:$BACKUP_ENV_PASSPHRASE_FILE"
  echo "[INFO]   env.enc (복호화: openssl enc -d -aes-256-cbc -pbkdf2 -in env.enc -pass file:<passphrase file>)"
else
  echo "[WARN] BACKUP_ENV_PASSPHRASE_FILE이 설정되지 않아 deploy/.env는 이번 백업에서 제외됩니다." >&2
  echo "[WARN] 서명 키가 여기 없으면 이 백업만으로는 재해복구가 불완전합니다 — README '백업 및 재해복구' 절 참고." >&2
fi

# 보존기간이 지난 백업 런 디렉터리 정리.
find "$BACKUP_ROOT" -mindepth 1 -maxdepth 1 -type d -mtime "+$RETENTION_DAYS" -print -exec rm -rf {} \;
echo "[INFO] Pruned backup runs older than ${RETENTION_DAYS} days in $BACKUP_ROOT."
echo "[INFO] Backup complete: $RUN_DIR"
