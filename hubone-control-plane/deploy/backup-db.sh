#!/usr/bin/env bash
# deploy/backup-db.sh — Control Plane PostgreSQL(도커 컨테이너) 백업.
# 크론으로 주기 실행하는 걸 전제로 한다. 이 스크립트 자체는 crontab을 건드리지 않는다 —
# 설치자가 직접 `crontab -e`로 등록해야 한다(설치 스크립트가 임의로 crontab을 바꾸지 않기 위함).
#
# 사용법: deploy/backup-db.sh [백업 디렉터리(기본 /var/backups/hubone-control-plane)]
# crontab 예시 (매일 새벽 3시):
#   0 3 * * * /path/to/hubone-control-plane/deploy/backup-db.sh >> /var/log/hubone-cp-backup.log 2>&1

set -euo pipefail

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ENV_FILE="$REPO_DIR/deploy/.env"
BACKUP_DIR="${1:-/var/backups/hubone-control-plane}"
RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-14}"

if [[ ! -f "$ENV_FILE" ]]; then
  echo "[ERROR] $ENV_FILE not found. Run deploy/install.sh first." >&2
  exit 1
fi

# shellcheck disable=SC1090
set -a; source "$ENV_FILE"; set +a

POSTGRES_USER="${POSTGRES_USER:-hubone}"
POSTGRES_DB="${POSTGRES_DB:-hubone_control_plane}"
CONTAINER_NAME="$(cd "$REPO_DIR" && docker compose -f deploy/docker-compose.yml ps -q postgres)"

if [[ -z "$CONTAINER_NAME" ]]; then
  echo "[ERROR] postgres container is not running (docker compose ps found nothing)." >&2
  exit 1
fi

mkdir -p "$BACKUP_DIR"
STAMP="$(date +%Y%m%d-%H%M%S)"
OUT_FILE="$BACKUP_DIR/hubone-control-plane-$STAMP.sql.gz"

echo "[INFO] Backing up $POSTGRES_DB to $OUT_FILE ..."
docker exec "$CONTAINER_NAME" pg_dump -U "$POSTGRES_USER" "$POSTGRES_DB" | gzip > "$OUT_FILE"
echo "[INFO] Done: $(du -h "$OUT_FILE" | cut -f1)"

# 보존기간이 지난 백업 정리.
find "$BACKUP_DIR" -name 'hubone-control-plane-*.sql.gz' -mtime "+$RETENTION_DAYS" -delete
echo "[INFO] Pruned backups older than ${RETENTION_DAYS} days in $BACKUP_DIR."
