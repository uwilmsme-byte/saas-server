#!/usr/bin/env bash
# deploy/backup-offsite.sh — 로컬 백업(deploy/backup-db.sh)을 만든 뒤 rsync(over SSH)로 NAS에 반출한다.
# "서버가 통째로 죽어도 데이터가 남아있는지"를 보장하는 게 이 스크립트의 존재 이유다 —
# backup-db.sh 혼자서는 같은 디스크에만 쓰기 때문에 서버 장애/도난/화재에 무력하다.
#
# 필요한 deploy/.env 설정 (예시는 deploy/.env.example 참고):
#   BACKUP_NAS_SSH_TARGET=hubone-backup@nas.local:/volume1/backups/hubone-control-plane
#   BACKUP_NAS_SSH_KEY=/home/uwilmsme/.ssh/hubone-backup-nas   (NAS 전용 키 — 다른 용도로 재사용 금지)
#   BACKUP_NAS_SSH_PORT=22                                     (선택, 기본 22)
#
# 사용법:
#   deploy/backup-offsite.sh                 # 새 로컬 백업을 만들고 그 결과까지 통째로 반출
#   deploy/backup-offsite.sh --skip-backup    # 이미 있는 로컬 백업 디렉터리를 반출만 (테스트/재시도용)
#
# 기본은 --delete 없이 반출한다(로컬에서 보존기간 지나 지운 백업이 NAS에서도 같이 지워지진 않음) —
# NAS 쪽 용량 관리는 NAS 자체 스냅샷/보존 정책 또는 별도 정리로 한다. 미러링(로컬과 NAS를 완전히
# 동일하게 유지)이 필요하면 --mirror를 명시적으로 줘야 한다(로컬 삭제가 NAS에도 그대로 반영되므로
# 로컬 실수가 NAS 백업까지 지울 수 있다는 걸 이해한 뒤 사용할 것).
#
# crontab 예시 (로컬 백업 30분 뒤, KST):
#   30 3 * * * /path/to/hubone-control-plane/deploy/backup-offsite.sh >> /var/log/hubone-cp-backup-offsite.log 2>&1

set -euo pipefail

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ENV_FILE="$REPO_DIR/deploy/.env"
BACKUP_ROOT="${BACKUP_LOCAL_ROOT:-/var/backups/hubone-control-plane}"

SKIP_BACKUP=0
MIRROR=0
for arg in "$@"; do
  case "$arg" in
    --skip-backup) SKIP_BACKUP=1 ;;
    --mirror) MIRROR=1 ;;
    *) echo "[ERROR] Unknown option: $arg" >&2; exit 1 ;;
  esac
done

if [[ ! -f "$ENV_FILE" ]]; then
  echo "[ERROR] $ENV_FILE not found. Run deploy/install.sh first." >&2
  exit 1
fi

# shellcheck disable=SC1090
set -a; source "$ENV_FILE"; set +a

if [[ -z "${BACKUP_NAS_SSH_TARGET:-}" ]]; then
  echo "[ERROR] BACKUP_NAS_SSH_TARGET이 deploy/.env에 설정되지 않았습니다." >&2
  echo "        예: BACKUP_NAS_SSH_TARGET=hubone-backup@nas.local:/volume1/backups/hubone-control-plane" >&2
  echo "        (README '백업 및 재해복구' 절 참고)" >&2
  exit 1
fi

BACKUP_NAS_SSH_PORT="${BACKUP_NAS_SSH_PORT:-22}"
SSH_OPTS=(-p "$BACKUP_NAS_SSH_PORT" -o StrictHostKeyChecking=accept-new -o ConnectTimeout=10)
if [[ -n "${BACKUP_NAS_SSH_KEY:-}" ]]; then
  if [[ ! -f "$BACKUP_NAS_SSH_KEY" ]]; then
    echo "[ERROR] BACKUP_NAS_SSH_KEY=$BACKUP_NAS_SSH_KEY 파일이 없습니다." >&2
    exit 1
  fi
  SSH_OPTS+=(-i "$BACKUP_NAS_SSH_KEY")
fi

if [[ $SKIP_BACKUP -eq 0 ]]; then
  echo "[INFO] Running local backup first (deploy/backup-db.sh) ..."
  "$REPO_DIR/deploy/backup-db.sh" "$BACKUP_ROOT"
else
  echo "[INFO] --skip-backup: 로컬 백업을 새로 만들지 않고 기존 $BACKUP_ROOT 를 그대로 반출합니다."
fi

if [[ ! -d "$BACKUP_ROOT" ]]; then
  echo "[ERROR] $BACKUP_ROOT 가 없습니다 — 로컬 백업이 먼저 있어야 합니다." >&2
  exit 1
fi

RSYNC_ARGS=(-avz --partial -e "ssh ${SSH_OPTS[*]}")
if [[ $MIRROR -eq 1 ]]; then
  RSYNC_ARGS+=(--delete-after)
  echo "[WARN] --mirror: 로컬에 없는 백업 런은 NAS에서도 삭제됩니다."
fi

echo "[INFO] rsync $BACKUP_ROOT/ -> $BACKUP_NAS_SSH_TARGET/"
# shellcheck disable=SC2029
rsync "${RSYNC_ARGS[@]}" "$BACKUP_ROOT/" "$BACKUP_NAS_SSH_TARGET/"

echo "[INFO] Offsite sync complete."
