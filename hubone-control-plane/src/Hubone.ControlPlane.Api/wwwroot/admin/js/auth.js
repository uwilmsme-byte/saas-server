// auth.js — Admin API key 저장/첨부. 세션 로그인이 아직 없어 localStorage에 평문으로 둔다
// (README "다음 단계"의 OAuth 전환 전까지의 임시 조치 — 이 파일 하나만 바꾸면 교체 가능하게 격리했다).

const AUTH_HEADER = "X-Hubone-Admin-Api-Key";
const STORAGE_KEY = "hubone_admin_api_key";

function getApiKey() {
  return localStorage.getItem(STORAGE_KEY) || "";
}

function setApiKey(key) {
  localStorage.setItem(STORAGE_KEY, key.trim());
}

function clearApiKey() {
  localStorage.removeItem(STORAGE_KEY);
}

function isLoggedIn() {
  return !!getApiKey();
}

/**
 * fetch 래퍼. Admin API key 헤더를 자동으로 붙이고, 401을 받으면 저장된 key를 지우고
 * 로그인 화면으로 돌려보낸다. 성공 시 JSON을 파싱해 반환한다(204는 null).
 */
async function apiFetch(path, options = {}) {
  const headers = Object.assign({}, options.headers || {}, {
    [AUTH_HEADER]: getApiKey(),
  });
  if (options.body && !(options.body instanceof FormData) && !headers["Content-Type"]) {
    headers["Content-Type"] = "application/json";
  }

  const response = await fetch(path, Object.assign({}, options, { headers }));

  if (response.status === 401) {
    clearApiKey();
    location.hash = "#/login";
    throw new Error("인증이 만료되었습니다. 다시 로그인해주세요.");
  }

  if (!response.ok) {
    let detail = "";
    try {
      detail = await response.text();
    } catch (_) { /* ignore */ }
    throw new Error(`요청 실패 (${response.status}) ${detail ? "— " + truncate(detail, 300) : ""}`);
  }

  if (response.status === 204) {
    return null;
  }
  const contentType = response.headers.get("content-type") || "";
  return contentType.includes("application/json") ? response.json() : response.text();
}

function truncate(s, n) {
  return s.length > n ? s.slice(0, n) + "…" : s;
}
