// router.js — 최소한의 hash 기반 라우터. 프레임워크 없이 각 view 모듈의 render(container, params)를 호출한다.

const routes = [];

function route(pattern, render) {
  // pattern 예: "/tenants/:id/devices/:deviceId"
  const paramNames = [];
  const regex = new RegExp("^" + pattern.replace(/:[^/]+/g, (m) => {
    paramNames.push(m.slice(1));
    return "([^/]+)";
  }) + "$");
  routes.push({ regex, paramNames, render });
}

async function dispatch() {
  const hash = location.hash.slice(1) || "/dashboard";
  const path = hash.split("?")[0];
  const query = new URLSearchParams(hash.split("?")[1] || "");

  if (!isLoggedIn() && path !== "/login") {
    location.hash = "#/login";
    return;
  }
  if (isLoggedIn() && path === "/login") {
    location.hash = "#/dashboard";
    return;
  }

  updateNavActiveState(path);

  for (const r of routes) {
    const m = r.regex.exec(path);
    if (m) {
      const params = {};
      r.paramNames.forEach((name, i) => { params[name] = decodeURIComponent(m[i + 1]); });
      params.query = query;

      const container = document.getElementById("content");
      container.innerHTML = '<div class="p-loading">불러오는 중…</div>';
      try {
        await r.render(container, params);
      } catch (err) {
        console.error(err);
        container.innerHTML = `<div class="p-error">${esc(err.message || String(err))}</div>`;
      }
      return;
    }
  }

  document.getElementById("content").innerHTML = '<div class="p-empty">페이지를 찾을 수 없습니다.</div>';
}

function updateNavActiveState(path) {
  const nav = document.getElementById("nav");
  if (!nav) return;
  nav.querySelectorAll("a[data-section]").forEach((a) => {
    a.classList.toggle("active", path === a.dataset.section || path.startsWith(a.dataset.section + "/"));
  });
}

window.addEventListener("hashchange", dispatch);
window.addEventListener("DOMContentLoaded", () => {
  renderShell();
  dispatch();
});
