/* MChub shell chrome: titlebar, sidebar, hash router, page lifecycle. */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const el = MC.el;
  const esc = MC.esc;
  const icon = MC.icon;

  const LOGO =
    '<span class="brand-logo" role="img" aria-label="MChub"></span>';

  const NAV = [
    { type: "item", route: "start", icon: "play", labelKey: "nav.start" },
    {
      type: "group",
      key: "download",
      icon: "download",
      labelKey: "nav.downloads",
      children: [
        { route: "download/vanilla", icon: "cube", labelKey: "nav.vanilla" },
        { route: "download/versions", icon: "layers", labelKey: "nav.versions" },
        { route: "download/shaders", icon: "sparkles", labelKey: "nav.shaders" },
        { route: "download/modpacks", icon: "package", labelKey: "nav.modpacks" },
        { route: "download/mods", icon: "puzzle", labelKey: "nav.mods" },
      ],
    },
    { type: "item", route: "rooms", icon: "server", labelKey: "nav.rooms" },
    {
      type: "group",
      key: "channel",
      icon: "chat",
      labelKey: "nav.channel",
      children: [
        { route: "channel/mail", icon: "mail", labelKey: "nav.mail" },
        { route: "channel/forum", icon: "forum", labelKey: "nav.forum" },
        { route: "channel/friends", icon: "users", labelKey: "nav.friends" },
        { route: "channel/plaza", icon: "heart", labelKey: "nav.plaza" },
      ],
    },
  ];
  const NAV_FOOT = [{ route: "settings", icon: "settings", labelKey: "nav.settings" }];
  const EYEBROW = {
    start: "nav.startEyebrow",
    "download/vanilla": "nav.downloadEyebrow",
    "download/versions": "nav.downloadEyebrow",
    "download/shaders": "nav.downloadEyebrow",
    "download/modpacks": "nav.downloadEyebrow",
    "download/mods": "nav.downloadEyebrow",
    rooms: "nav.roomsEyebrow",
    "channel/mail": "nav.channelEyebrow",
    "channel/forum": "nav.channelEyebrow",
    "channel/friends": "nav.channelEyebrow",
    "channel/plaza": "nav.channelEyebrow",
    settings: "nav.settingsEyebrow",
    about: "nav.aboutEyebrow",
  };

  let pageInstance = null;
  let lastRoute = "";
  let collapsed = MC.ls.get("mchub.nav.v1", {});
  if (!collapsed || typeof collapsed !== "object") collapsed = {};
  let sidebarEl = null;

  /* ------------------------------------------------------------------ */
  /* Routing                                                            */
  /* ------------------------------------------------------------------ */
  function parseHash() {
    let raw = String(location.hash || "").replace(/^#\/?/, "");
    if (!raw) return { route: "start", params: {} };
    const qIndex = raw.indexOf("?");
    const path = qIndex >= 0 ? raw.slice(0, qIndex) : raw;
    const query = qIndex >= 0 ? raw.slice(qIndex + 1) : "";
    const params = {};
    try {
      new URLSearchParams(query).forEach((v, k) => {
        params[k] = v;
      });
    } catch (e) {
      /* ignore */
    }
    let route = decodeURIComponent(path || "start").replace(/^\/+|\/+$/g, "");
    if (route.startsWith("settings/")) {
      params.cat = route.slice("settings/".length);
      route = "settings";
    }
    if (route === "downloads" || route === "download") route = "download/vanilla";
    if (!MC.pages || !MC.pages[route]) route = "start";
    return { route, params };
  }
  function go(route, params) {
    const p = params || {};
    let hash = "#/" + route;
    const pairs = Object.keys(p)
      .filter((k) => p[k] != null && p[k] !== "")
      .map((k) => encodeURIComponent(k) + "=" + encodeURIComponent(String(p[k])));
    if (pairs.length) hash += "?" + pairs.join("&");
    if (location.hash === hash) {
      render();
      return;
    }
    location.hash = hash;
  }
  function currentTitle(def, route) {
    if (def && def.titleKey) return t(def.titleKey);
    return t("nav.start");
  }
  function render() {
    const pageEl = document.getElementById("page");
    if (!pageEl) return;
    if (pageInstance && typeof pageInstance.cleanup === "function") {
      try {
        pageInstance.cleanup();
      } catch (e) {
        console.error("[page cleanup]", e);
      }
    }
    pageInstance = null;
    const parsed = parseHash();
    const route = parsed.route;
    const def = (MC.pages && MC.pages[route]) || null;
    MC.state.route = { page: route, route: route, params: parsed.params };
    document.body.dataset.route = route;
    pageEl.innerHTML = "";
    pageEl.classList.remove("page-enter");
    // restart the entry animation
    void pageEl.offsetWidth;
    pageEl.classList.add("page-enter");
    if (def && typeof def.mount === "function") {
      try {
        const inst = def.mount(pageEl);
        if (inst && typeof inst.cleanup === "function") pageInstance = inst;
      } catch (e) {
        console.error("[page mount]", e);
        pageEl.innerHTML =
          '<section class="card gate-card"><h2 class="gate-title">' + esc(t("chrome.pageError")) + "</h2><p class=\"gate-sub\">" + esc(e && e.message ? e.message : String(e)) + "</p></section>";
      }
    } else {
      pageEl.innerHTML =
        '<section class="card gate-card"><h2 class="gate-title">' + esc(t("chrome.pageMissing")) + "</h2>" +
        '<button class="btn btn-primary" type="button" data-go-start>' + esc(t("placeholder.backHome")) + "</button></section>";
    }
    const title = currentTitle(def, route);
    document.title = "MChub · " + title;
    if (route !== lastRoute) {
      const main = document.getElementById("main");
      if (main) main.scrollTop = 0;
      lastRoute = route;
    }
    // Expand the group that contains the active route.
    if (route.indexOf("download/") === 0 && collapsed.download) {
      collapsed.download = false;
      MC.ls.set("mchub.nav.v1", collapsed);
    }
    if (route.indexOf("channel/") === 0 && collapsed.channel) {
      collapsed.channel = false;
      MC.ls.set("mchub.nav.v1", collapsed);
    }
    renderSidebar();
    updateTitlebar();
  }
  function rerenderPage() {
    render();
  }

  /* ------------------------------------------------------------------ */
  /* Titlebar                                                           */
  /* ------------------------------------------------------------------ */
  function renderTitlebar() {
    const bar = document.getElementById("titlebar");
    if (!bar) return;
    const shell = MC.bridge.available();
    bar.innerHTML =
      '<div class="tb-brand" title="MChub">' + LOGO +
      '<span class="tb-name">MChub</span>' +
      '<span class="tb-ver">' + esc(MC.misc.APP_VERSION) + "</span>" +
      "</div>" +
      '<div class="tb-spacer"></div>' +
      (shell
        ? '<div class="tb-win" role="group">' +
          '<button class="tb-btn" type="button" data-win="minimize" title="' + esc(t("chrome.minimize")) + '" aria-label="' + esc(t("chrome.minimize")) + '">' + icon("minimize", 16) + "</button>" +
          '<button class="tb-btn" type="button" data-win="maximize" title="' + esc(t("chrome.maximize")) + '" aria-label="' + esc(t("chrome.maximize")) + '">' + icon("maximize", 15) + "</button>" +
          '<button class="tb-btn tb-btn-close" type="button" data-win="close" title="' + esc(t("chrome.close")) + '" aria-label="' + esc(t("chrome.close")) + '">' + icon("x", 16) + "</button>" +
          "</div>"
        : '<span class="tb-mode chip" title="' + esc(t("chrome.browserHint")) + '">' + icon("info", 12) + "<span>" + esc(t("chrome.browserBadge")) + "</span></span>") +
      "";
    updateTitlebar();
  }
  function updateTitlebar() {
    const page = document.getElementById("tb-page");
    if (page) {
      const def = MC.pages && MC.pages[MC.state.route.route];
      page.textContent = currentTitle(def, MC.state.route.route);
    }
  }
  function bindTitlebar() {
    const bar = document.getElementById("titlebar");
    if (!bar || bar.dataset.bound) return;
    bar.dataset.bound = "1";
    bar.addEventListener("click", (e) => {
      const btn = e.target.closest("[data-win]");
      if (!btn) return;
      const action = btn.getAttribute("data-win");
      if (action === "close" || action === "minimize" || action === "maximize") {
        MC.bridge.send("window", { action: action });
      }
    });
    bar.addEventListener("pointerdown", (e) => {
      if (e.button !== 0) return;
      if (e.target.closest("button, a, input, select, .tb-win, .tb-mode")) return;
      MC.bridge.send("window", { action: "drag" });
    });
    bar.addEventListener("dblclick", (e) => {
      if (e.target.closest("button, a, input, select, .tb-mode")) return;
      if (MC.bridge.available()) MC.bridge.send("window", { action: "maximize" });
    });
  }

  /* ------------------------------------------------------------------ */
  /* Sidebar                                                            */
  /* ------------------------------------------------------------------ */
  function navLink(item, active, extraClass) {
    const on = active === item.route;
    return (
      '<a class="sb-item' + (on ? " is-active" : "") + (extraClass ? " " + extraClass : "") + '" href="#/' + esc(item.route) + '"' +
      (on ? ' aria-current="page"' : "") + ' data-route="' + esc(item.route) + '">' +
      '<span class="sb-ic">' + icon(item.icon || "info", 17) + "</span>" +
      '<span class="sb-label">' + esc(t(item.labelKey)) + "</span>" +
      (on ? '<span class="sb-active-dot"></span>' : "") +
      "</a>"
    );
  }
  function accountFootLink() {
    const u = MC.state.user;
    const label = u ? u.username || u.email || t("nav.account") : t("nav.login");
    return (
      '<button class="sb-item sb-foot-btn' + (u ? " is-account" : "") + '" type="button" data-sb-account="1" title="' + esc(label) + '">' +
      '<span class="sb-ic">' + icon(u ? "user" : "login", 17) + "</span>" +
      '<span class="sb-label">' + esc(label) + "</span>" +
      "</button>"
    );
  }
  function renderSidebar() {
    const side = document.getElementById("sidebar");
    if (!side) return;
    const active = MC.state.route.route;
    let prevScroll = 0;
    const oldScroll = side.querySelector(".sb-scroll");
    if (oldScroll) prevScroll = oldScroll.scrollTop;

    let html = '<nav class="sb-nav" aria-label="' + esc(t("nav.mainNav")) + '"><div class="sb-scroll">';
    for (const node of NAV) {
      if (node.type === "item") {
        html += navLink(node, active);
      } else {
        const isCollapsed = !!collapsed[node.key];
        const hasActive = node.children.some((c) => c.route === active);
        html +=
          '<div class="sb-group' + (isCollapsed ? " is-collapsed" : "") + (hasActive ? " has-active" : "") + '">' +
          '<button class="sb-group-btn" type="button" data-group="' + esc(node.key) + '" aria-expanded="' + (isCollapsed ? "false" : "true") + '" title="' +
          esc(t(isCollapsed ? "nav.expandGroup" : "nav.collapseGroup", { name: t(node.labelKey) })) + '">' +
          '<span class="sb-ic">' + icon(node.icon || "folder", 17) + "</span>" +
          '<span class="sb-label">' + esc(t(node.labelKey)) + "</span>" +
          '<span class="sb-caret">' + icon("chevronDown", 13) + "</span>" +
          "</button>" +
          '<div class="sb-children">' +
          node.children.map((c) => navLink(c, active, "sb-child")).join("") +
          "</div>" +
          "</div>";
      }
    }
    html += '</div><div class="sb-foot">';
    html += accountFootLink();
    for (const item of NAV_FOOT) html += navLink(item, active);
    html += "</div></nav>";
    side.innerHTML = html;
    const scroll = side.querySelector(".sb-scroll");
    if (scroll && prevScroll) scroll.scrollTop = prevScroll;
    sidebarEl = side;
  }
  function bindSidebar() {
    const side = document.getElementById("sidebar");
    if (!side || side.dataset.bound) return;
    side.dataset.bound = "1";
    side.addEventListener("click", (e) => {
      const groupBtn = e.target.closest("[data-group]");
      if (groupBtn) {
        const key = groupBtn.getAttribute("data-group");
        collapsed[key] = !collapsed[key];
        MC.ls.set("mchub.nav.v1", collapsed);
        renderSidebar();
        return;
      }
      const accountBtn = e.target.closest("[data-sb-account]");
      if (accountBtn) {
        if (MC.state.user) MC.go("settings", { cat: "account" });
        else if (MC.openLogin) MC.openLogin();
      }
    });
  }

  /* ------------------------------------------------------------------ */
  /* Boot                                                               */
  /* ------------------------------------------------------------------ */
  function refreshChrome() {
    renderTitlebar();
    renderSidebar();
    const page = document.getElementById("tb-page");
    const def = MC.pages && MC.pages[MC.state.route.route];
    const title = currentTitle(def, MC.state.route.route);
    if (page) page.textContent = title;
    document.title = "MChub · " + title;
  }

  function init() {
    renderTitlebar();
    bindTitlebar();
    bindSidebar();
    MC.bus.on("auth", () => renderSidebar());
    MC.bus.on("avatar", () => renderSidebar());
    window.addEventListener("hashchange", render);
    // Delegated handler for the "back to start" button on missing pages.
    document.addEventListener("click", (e) => {
      if (e.target.closest("[data-go-start]")) go("start");
    });
    render();
  }

  MC.go = go;
  MC.rerenderPage = rerenderPage;
  MC.refreshChrome = refreshChrome;
  MC.chrome = { init: init, render: render, refresh: refreshChrome, nav: NAV };
})();
