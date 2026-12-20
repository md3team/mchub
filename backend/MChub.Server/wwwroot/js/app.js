/* MChub app: boot, status bar, login overlay, session + multi-account. */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const el = MC.el;
  const esc = MC.esc;
  const icon = MC.icon;
  const state = MC.state;
  const ls = MC.ls;
  const api = MC.api;
  const bridge = MC.bridge;

  let overlay = null;
  let overlayBuilt = false;
  let mode = "login";
  let busy = false;
  let statusUnsubs = [];
  let lastStatusHtml = "";

  /* ------------------------------------------------------------------ */
  /* Account helpers                                                    */
  /* ------------------------------------------------------------------ */
  function token() {
    return ls.getRaw("mchub.token", "");
  }
  function currentEmail() {
    return (state.user && state.user.email) || ls.getRaw("mchub.loginEmail", "");
  }
  function saveToken(accessToken, refreshToken) {
    ls.setRaw("mchub.token", accessToken || "");
    ls.setRaw("mchub.refresh", refreshToken || "");
  }
  function clearToken() {
    ls.setRaw("mchub.token", "");
    ls.setRaw("mchub.refresh", "");
  }
  function displayName() {
    const u = state.user;
    return (u && (u.username || u.nickname || u.email)) || "";
  }

  async function tryRefresh() {
    const refresh = ls.getRaw("mchub.refresh", "");
    if (!refresh) return false;
    try {
      const res = await api("/api/auth/refresh", { method: "POST", body: { refreshToken: refresh }, noAuth: true, timeout: 12000 });
      if (res && res.accessToken) {
        saveToken(res.accessToken, res.refreshToken || refresh);
        const email = currentEmail();
        if (email) MC.accounts.upsert({ email: email, token: res.accessToken, refreshToken: res.refreshToken || refresh, nickname: displayName(), remember: true });
        return true;
      }
    } catch (e) {
      /* refresh failed: fall through to logout */
    }
    return false;
  }

  async function refreshUser() {
    const tk = token();
    if (!tk) {
      state.user = null;
      state.meLoading = false;
      MC.bus.emit("auth");
      return false;
    }
    state.meLoading = true;
    try {
      let me = await api("/api/me", { timeout: 12000 });
      if (me && typeof me === "object") {
        state.user = me;
        state.serverOnline = true;
        ls.setRaw("mchub.loginEmail", me.email || "");
        return true;
      }
      state.user = null;
      return false;
    } catch (e) {
      if (e && e.status === 401) {
        const ok = await tryRefresh();
        if (ok) {
          try {
            const me = await api("/api/me", { timeout: 12000 });
            if (me && typeof me === "object") {
              state.user = me;
              state.serverOnline = true;
              ls.setRaw("mchub.loginEmail", me.email || "");
              return true;
            }
          } catch (e2) {
            /* fall through */
          }
        }
        clearToken();
        state.user = null;
        return false;
      }
      if (e && e.status === 0) state.serverOnline = false;
      if (state.user) {
        // Keep the last known profile when the server is temporarily unreachable.
        return false;
      }
      state.user = null;
      return false;
    } finally {
      state.meLoading = false;
      MC.bus.emit("auth");
    }
  }

  async function logout(showToast) {
    const email = currentEmail();
    const known = MC.accounts.find(email);
    clearToken();
    state.user = null;
    if (email) {
      if (known) {
        MC.accounts.upsert({ email: email, token: "", refreshToken: "", autoLogin: false, nickname: known.nickname || "" });
      }
    } else if (state.user && state.user.email) {
      MC.accounts.upsert({ email: state.user.email, token: "", refreshToken: "", autoLogin: false });
    }
    MC.bus.emit("auth");
    if (showToast !== false) MC.toast(t("login.loggedOut"), "info");
  }

  function persistLogin(email, remember, autoLogin) {
    if (autoLogin) remember = true;
    const tk = token();
    const refresh = ls.getRaw("mchub.refresh", "");
    const nick = displayName() || email;
    MC.accounts.upsert({
      email: email,
      token: remember ? tk : "",
      refreshToken: remember ? refresh : "",
      nickname: nick,
      remember: !!remember,
      autoLogin: !!autoLogin,
    });
    MC.accounts.setAutoLogin(autoLogin ? email : null);
    if (autoLogin) {
      // setAutoLogin keeps only the selected account flagged; make sure this one is set.
      const acc = MC.accounts.find(email);
      if (acc && !acc.autoLogin) MC.accounts.upsert({ email: email, autoLogin: true });
    }
  }

  /* ------------------------------------------------------------------ */
  /* Login overlay                                                      */
  /* ------------------------------------------------------------------ */
  function buildOverlay() {
    if (overlayBuilt) return;
    overlayBuilt = true;
    overlay = el("div", { id: "auth-overlay", class: "auth-overlay", hidden: true, "aria-hidden": "true" });
    overlay.innerHTML =
      '<div class="auth-scrim" data-auth-close></div>' +
      '<div class="auth-panel" role="dialog" aria-modal="true" aria-labelledby="auth-title">' +
      '<aside class="auth-side">' +
      '<div class="auth-brand"><span class="auth-mark">M</span><span class="auth-brand-name">MChub</span><span class="auth-brand-ver">' + esc(MC.misc.APP_VERSION) + "</span></div>" +
      '<h2 class="auth-side-title" id="auth-title">' + esc(t("login.title")) + "</h2>" +
      '<p class="auth-side-sub">' + esc(t("login.tagline")) + "</p>" +
      '<ul class="auth-features">' +
      '<li><span class="auth-feat-ic">' + icon("users", 16) + "</span><span><strong>" + esc(t("login.feat1Title")) + "</strong><em>" + esc(t("login.feat1Sub")) + "</em></span></li>" +
      '<li><span class="auth-feat-ic">' + icon("server", 16) + "</span><span><strong>" + esc(t("login.feat2Title")) + "</strong><em>" + esc(t("login.feat2Sub")) + "</em></span></li>" +
      '<li><span class="auth-feat-ic">' + icon("sparkles", 16) + "</span><span><strong>" + esc(t("login.feat3Title")) + "</strong><em>" + esc(t("login.feat3Sub")) + "</em></span></li>" +
      "</ul>" +
      "</aside>" +
      '<div class="auth-main">' +
      '<button class="icon-btn auth-close" type="button" data-auth-close aria-label="' + esc(t("common.close")) + '">' + icon("x", 16) + "</button>" +
      '<div class="auth-tabs" role="tablist">' +
      '<button class="auth-tab is-active" type="button" role="tab" data-auth-tab="login" aria-selected="true">' + esc(t("login.tabLogin")) + "</button>" +
      '<button class="auth-tab" type="button" role="tab" data-auth-tab="register" aria-selected="false">' + esc(t("login.tabRegister")) + "</button>" +
      "</div>" +
      '<div class="auth-saved" id="auth-saved" hidden></div>' +
      '<form id="auth-form" novalidate autocomplete="on">' +
      '<div class="form-field auth-only-register" hidden><label class="label" for="auth-username">' + esc(t("login.username")) + "</label>" +
      '<input class="input" id="auth-username" name="username" maxlength="24" autocomplete="username" placeholder="' + esc(t("login.usernamePlaceholder")) + '"></div>' +
      '<div class="form-field"><label class="label" for="auth-email">' + esc(t("login.email")) + "</label>" +
      '<input class="input" id="auth-email" name="email" type="email" autocomplete="email" spellcheck="false" placeholder="' + esc(t("login.emailPlaceholder")) + '"></div>' +
      '<div class="form-field"><label class="label" for="auth-password">' + esc(t("login.password")) + "</label>" +
      '<input class="input" id="auth-password" name="password" type="password" autocomplete="current-password" placeholder="' + esc(t("login.passwordPlaceholder")) + '"></div>' +
      '<div class="form-field"><label class="label" for="auth-base">' + esc(t("login.base")) + "</label>" +
      '<input class="input" id="auth-base" name="base" spellcheck="false" autocomplete="off" placeholder="' + esc(t("login.basePlaceholder")) + '">' +
      '<p class="hint">' + esc(t("login.baseHint")) + "</p></div>" +
      '<div class="auth-opts">' +
      '<label class="check"><input type="checkbox" id="auth-remember"><span>' + esc(t("login.remember")) + "</span></label>" +
      '<label class="check"><input type="checkbox" id="auth-auto"><span>' + esc(t("login.auto")) + "</span></label>" +
      "</div>" +
      '<div class="auth-msg" id="auth-msg" role="alert" hidden></div>' +
      '<button class="btn btn-primary btn-lg auth-submit" id="auth-submit" type="submit">' + esc(t("login.submitLogin")) + "</button>" +
      "</form>" +
      '<p class="auth-foot">' + esc(t("login.foot")) + "</p>" +
      "</div>" +
      "</div>";
    document.body.appendChild(overlay);
    overlay.addEventListener("click", onOverlayClick);
    const form = overlay.querySelector("#auth-form");
    form.addEventListener("submit", (e) => {
      e.preventDefault();
      submit();
    });
    overlay.querySelector("#auth-auto").addEventListener("change", (e) => {
      if (e.target.checked) overlay.querySelector("#auth-remember").checked = true;
    });
  }

  function msg(text, kind) {
    const box = overlay && overlay.querySelector("#auth-msg");
    if (!box) return;
    if (!text) {
      box.hidden = true;
      box.textContent = "";
      return;
    }
    box.hidden = false;
    box.className = "auth-msg auth-msg-" + (kind || "error");
    box.textContent = text;
  }
  function setBusy(flag) {
    busy = flag;
    if (!overlay) return;
    const btn = overlay.querySelector("#auth-submit");
    if (btn) {
      btn.disabled = flag;
      btn.innerHTML = flag ? '<span class="spin">' + icon("refresh", 16) + "</span><span>" + esc(t("login.busy")) + "</span>" : esc(mode === "login" ? t("login.submitLogin") : t("login.submitRegister"));
    }
    overlay.querySelectorAll(".auth-tab, .auth-saved button").forEach((b) => {
      if (b.classList.contains("auth-tab")) b.disabled = flag;
    });
  }
  function setMode(next) {
    mode = next === "register" ? "register" : "login";
    if (!overlay) return;
    msg("");
    overlay.querySelectorAll("[data-auth-tab]").forEach((b) => {
      const on = b.getAttribute("data-auth-tab") === mode;
      b.classList.toggle("is-active", on);
      b.setAttribute("aria-selected", on ? "true" : "false");
    });
    overlay.querySelectorAll(".auth-only-register").forEach((n) => {
      n.hidden = mode !== "register";
    });
    const btn = overlay.querySelector("#auth-submit");
    if (btn) btn.textContent = mode === "login" ? t("login.submitLogin") : t("login.submitRegister");
    const pass = overlay.querySelector("#auth-password");
    if (pass) pass.setAttribute("autocomplete", mode === "register" ? "new-password" : "current-password");
    const table = overlay.querySelector(".auth-tabs");
    if (table) table.style.display = mode === "login" && MC.accounts.list().length ? "" : "";
  }

  function renderSaved() {
    if (!overlay) return;
    const box = overlay.querySelector("#auth-saved");
    const accounts = MC.accounts.list();
    if (!accounts.length) {
      box.hidden = true;
      box.innerHTML = "";
      return;
    }
    const sorted = accounts.slice().sort((a, b) => (b.autoLogin ? 1 : 0) - (a.autoLogin ? 1 : 0) || (b.updatedAt || 0) - (a.updatedAt || 0));
    box.hidden = mode !== "login";
    box.innerHTML =
      '<div class="auth-saved-title">' + esc(t("login.savedTitle")) + "</div>" +
      sorted
        .map((a) => {
          const initial = String(a.nickname || a.email || "?").slice(0, 1).toUpperCase();
          const hue = MC.misc.hashHue(a.email || "");
          return (
            '<div class="auth-saved-row">' +
            '<button class="auth-saved-main" type="button" data-saved-use="' + esc(a.email) + '"' + (a.token ? "" : ' data-need-password="1"') + ' title="' + esc(a.token ? t("login.oneClick") : t("login.needPassword")) + '">' +
            '<span class="auth-saved-avatar" style="--hue:' + hue + '">' + esc(initial) + "</span>" +
            '<span class="auth-saved-meta"><span class="auth-saved-name">' + esc(a.nickname || a.email) + (a.autoLogin ? ' <span class="chip chip-mini">' + esc(t("login.autoTag")) + "</span>" : "") + "</span>" +
            '<span class="auth-saved-mail">' + esc(a.email) + "</span></span>" +
            '<span class="auth-saved-go">' + (a.token ? icon("login", 15) : icon("edit", 14)) + "</span>" +
            "</button>" +
            '<button class="icon-btn auth-saved-del" type="button" data-saved-remove="' + esc(a.email) + '" title="' + esc(t("login.savedRemove")) + '" aria-label="' + esc(t("login.savedRemove")) + '">' + icon("trash", 14) + "</button>" +
            "</div>"
          );
        })
        .join("");
  }

  function openLogin(opts) {
    buildOverlay();
    opts = opts || {};
    mode = opts.mode === "register" ? "register" : "login";
    overlay.hidden = false;
    overlay.setAttribute("aria-hidden", "false");
    requestAnimationFrame(() => overlay.classList.add("show"));
    const baseInput = overlay.querySelector("#auth-base");
    if (baseInput) baseInput.value = MC.getBase();
    const emailInput = overlay.querySelector("#auth-email");
    const passInput = overlay.querySelector("#auth-password");
    const savedEmail = opts.email || currentEmail() || ls.getRaw("mchub.loginEmail", "");
    if (emailInput && !emailInput.value && savedEmail) emailInput.value = savedEmail;
    const acc = savedEmail ? MC.accounts.find(savedEmail) : null;
    const remember = overlay.querySelector("#auth-remember");
    const auto = overlay.querySelector("#auth-auto");
    if (remember) remember.checked = acc ? !!acc.remember : true;
    if (auto) auto.checked = acc ? !!acc.autoLogin : false;
    setMode(mode);
    renderSaved();
    msg("");
    setTimeout(() => {
      if (!overlay || overlay.hidden) return;
      const target = mode === "register" ? overlay.querySelector("#auth-username") : overlay.querySelector("#auth-email");
      if (target) {
        target.focus();
        if (emailInput && emailInput.value && mode === "login") passInput && passInput.focus();
      }
    }, 80);
    document.addEventListener("keydown", onOverlayKey);
  }
  function closeLogin() {
    if (!overlay || overlay.hidden) return;
    overlay.classList.remove("show");
    setTimeout(() => {
      if (overlay && !overlay.classList.contains("show")) {
        overlay.hidden = true;
        overlay.setAttribute("aria-hidden", "true");
      }
    }, 180);
    document.removeEventListener("keydown", onOverlayKey);
    msg("");
  }
  function onOverlayKey(e) {
    if (e.key === "Escape") {
      e.preventDefault();
      closeLogin();
    }
  }
  function onOverlayClick(e) {
    if (e.target.closest("[data-auth-close]")) {
      closeLogin();
      return;
    }
    const tab = e.target.closest("[data-auth-tab]");
    if (tab) {
      setMode(tab.getAttribute("data-auth-tab"));
      renderSaved();
      return;
    }
    const rm = e.target.closest("[data-saved-remove]");
    if (rm) {
      const email = rm.getAttribute("data-saved-remove");
      MC.accounts.remove(email);
      if (e.target.closest(".auth-saved-row")) e.target.closest(".auth-saved-row").remove();
      renderSaved();
      if (!MC.accounts.list().length) {
        const box = overlay.querySelector("#auth-saved");
        if (box) box.hidden = true;
      }
      return;
    }
    const use = e.target.closest("[data-saved-use]");
    if (use) {
      const email = use.getAttribute("data-saved-use");
      const acc = MC.accounts.find(email);
      if (!acc) return;
      if (!acc.token) {
        const emailInput = overlay.querySelector("#auth-email");
        if (emailInput) emailInput.value = email;
        setMode("login");
        const pass = overlay.querySelector("#auth-password");
        msg(t("login.needPassword"), "info");
        if (pass) {
          pass.value = "";
          pass.focus();
        }
        return;
      }
      oneClickLogin(acc);
    }
  }

  async function oneClickLogin(acc) {
    if (busy) return;
    msg("");
    setBusy(true);
    saveToken(acc.token, acc.refreshToken || "");
    const ok = await refreshUser();
    setBusy(false);
    if (ok && state.user) {
      onLoggedIn(acc.email || state.user.email, !!acc.remember, !!acc.autoLogin, true);
    } else {
      // Token expired — clear it and ask for the password.
      clearToken();
      state.user = null;
      MC.accounts.upsert({ email: acc.email, token: "", refreshToken: "", autoLogin: false });
      const emailInput = overlay.querySelector("#auth-email");
      if (emailInput) emailInput.value = acc.email;
      renderSaved();
      msg(t("login.savedExpired"), "warn");
      const pass = overlay.querySelector("#auth-password");
      if (pass) pass.focus();
      MC.bus.emit("auth");
    }
  }

  async function submit() {
    if (busy) return;
    const email = (overlay.querySelector("#auth-email").value || "").trim();
    const password = overlay.querySelector("#auth-password").value || "";
    const username = (overlay.querySelector("#auth-username").value || "").trim();
    const baseVal = (overlay.querySelector("#auth-base").value || "").trim();
    const remember = overlay.querySelector("#auth-remember").checked;
    const auto = overlay.querySelector("#auth-auto").checked;
    msg("");
    if (mode === "register") {
      if (!/^[A-Za-z0-9_\u4e00-\u9fa5]{2,24}$/.test(username)) {
        msg(t("login.invalidUsername"), "error");
        overlay.querySelector("#auth-username").focus();
        return;
      }
      if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
        msg(t("login.invalidEmail"), "error");
        overlay.querySelector("#auth-email").focus();
        return;
      }
      if (password.length < 8) {
        msg(t("login.shortPassword"), "error");
        overlay.querySelector("#auth-password").focus();
        return;
      }
    } else {
      if (!email || !password) {
        msg(t("login.needCredentials"), "error");
        (email ? overlay.querySelector("#auth-password") : overlay.querySelector("#auth-email")).focus();
        return;
      }
    }
    setBusy(true);
    try {
      MC.setBase(baseVal);
      let res;
      if (mode === "register") {
        res = await api("/api/auth/register", { method: "POST", body: { username: username, email: email, password: password }, noAuth: true, timeout: 15000 });
      } else {
        res = await api("/api/auth/login", { method: "POST", body: { email: email, password: password }, noAuth: true, timeout: 15000 });
      }
      if (!res || !res.accessToken) throw MC.apiError(t("login.failed"));
      saveToken(res.accessToken, res.refreshToken || "");
      ls.setRaw("mchub.loginEmail", email);
      if (res.user && typeof res.user === "object") state.user = res.user;
      await refreshUser();
      if (!state.user) throw MC.apiError(t("login.failed"));
      persistLogin(email, remember, auto || (remember && auto));
      onLoggedIn(email, remember, auto || (remember && auto), false);
    } catch (e) {
      let text = "";
      if (e && e.status === 0) text = t("err.network");
      else if (e && e.status === 401) text = t("login.badCredentials");
      else if (e && e.status === 409) text = t("login.emailTaken");
      else text = MC.serverMsg(e, "") || (e && e.message) || t("login.failed");
      msg(text, "error");
    } finally {
      setBusy(false);
    }
  }

  function onLoggedIn(email, remember, auto, fromSaved) {
    // Multi-account persistence (one-click login keeps existing flags).
    if (!fromSaved) persistLogin(email, remember, auto);
    if (auto) {
      MC.accounts.setAutoLogin(email);
      const acc = MC.accounts.find(email);
      if (acc && !acc.autoLogin) MC.accounts.upsert({ email: email, autoLogin: true });
    }
    MC.bus.emit("auth");
    closeLogin();
    const name = displayName();
    MC.toast(t("login.welcome", { name: name }), "success");
    MC.loadServerSettings().then(() => {
      MC.syncConfig();
    });
  }

  /* ------------------------------------------------------------------ */
  /* Status bar                                                         */
  /* ------------------------------------------------------------------ */
  function statusHtml() {
    const u = state.user;
    const s = state.settings;
    const g = state.game;
    const ins = state.install;
    const shell = bridge.available();
    const mcName = state.mcAccount.username || "";
    const ver = state.selectedVersionId || "";
    const accountLabel = u ? t("status.mchubAccount", { name: u.username || u.email, level: u.level == null ? 1 : u.level }) : t("status.guest");
    const accountInitial = (u ? u.username || u.email || "?" : "?").slice(0, 1).toUpperCase();
    const avatarInner = u && u.avatarUrl ? '<img src="' + esc(u.avatarUrl) + '" alt="">' : esc(accountInitial);
    let right = "";
    if (ins && ins.busy) {
      const pct = Math.round((Number(ins.fraction) || 0) * 100);
      right +=
        '<span class="status-chip status-chip-install" title="' + esc(t("status.installing", { version: ins.versionId || "", pct: pct })) + '">' +
        '<span class="mini-progress"><span class="mini-progress-bar" style="width:' + Math.max(4, pct) + '%"></span></span>' +
        "<span>" + esc(t("status.installing", { version: ins.versionId || "", pct: pct })) + "</span></span>";
    }
    right +=
      '<span class="status-chip ' + (g.running || g.starting ? "is-live" : "") + '" title="' + esc(t("status.gameTitle")) + '">' +
      '<span class="' + (g.running || g.starting ? "pulse-dot" : "status-dot") + '"></span>' +
      "<span>" + esc(g.running ? t("status.gameRunning") : g.starting ? t("status.gameStarting") : t("status.gameIdle")) + "</span></span>";
    right +=
      '<span class="status-chip" title="' + esc(t("status.versionTitle")) + '">' +
      icon("layers", 13) + "<span>" + esc(ver ? t("status.version", { version: ver }) : t("status.noVersion")) + "</span></span>";
    return (
      '<div class="status-left">' +
      '<button class="status-account" type="button" data-status="account" title="' + esc(u ? t("status.accountTitle") : t("status.login")) + '">' +
      '<span class="status-avatar">' + avatarInner + "</span>" +
      '<span class="status-account-name">' + esc(accountLabel) + "</span>" +
      (u && u.isSupport ? '<span class="chip chip-support">' + icon("star", 11) + "<span>Support</span></span>" : "") +
      (u ? "" : '<span class="status-login-hint">' + esc(t("status.login")) + "</span>") +
      "</button>" +
      '<button class="status-chip" type="button" data-status="mc" title="' + esc(t("status.mcAccountTitle")) + '">' +
      icon("user", 13) + "<span>" + esc(mcName ? t("status.mcAccount", { type: t("start.offlineTag"), name: mcName }) : t("status.mcUnset")) + "</span></button>" +
      '<button class="status-chip ' + (shell ? "is-ok" : "is-warn") + '" type="button" data-status="shell" title="' + esc(shell ? t("status.shellOn") : t("chrome.browserHint")) + '">' +
      icon(shell ? "shield" : "info", 13) + "<span>" + esc(shell ? t("status.shellOn") : t("status.shellOff")) + "</span></button>" +
      "</div>" +
      '<div class="status-right">' +
      right +
      '<span class="status-ai" title="' + esc(t("status.aiNotice")) + '">' + icon("sparkles", 12) + "<span>" + esc(t("status.aiNotice")) + "</span></span>" +
      "</div>"
    );
  }
  function renderStatusbar() {
    const bar = document.getElementById("statusbar");
    if (!bar) return;
    const html = statusHtml();
    if (html === lastStatusHtml) return;
    lastStatusHtml = html;
    bar.innerHTML = html;
  }
  function bindStatusbar() {
    const bar = document.getElementById("statusbar");
    if (!bar || bar.dataset.bound) return;
    bar.dataset.bound = "1";
    bar.addEventListener("click", (e) => {
      const btn = e.target.closest("[data-status]");
      if (!btn) return;
      const kind = btn.getAttribute("data-status");
      if (kind === "account") {
        if (state.user) MC.go("settings", { cat: "account" });
        else openLogin();
      } else if (kind === "mc") {
        MC.go("start");
      } else if (kind === "shell") {
        if (!bridge.available()) MC.toast(t("chrome.browserHint"), "info");
      }
    });
  }

  /* ------------------------------------------------------------------ */
  /* Boot                                                               */
  /* ------------------------------------------------------------------ */
  async function restoreSession() {
    const tk = token();
    if (tk) {
      await refreshUser();
      if (state.user) {
        MC.loadServerSettings().then(() => MC.syncConfig());
      }
      return;
    }
    const accounts = MC.accounts.list();
    const auto = accounts.find((a) => a.autoLogin && a.token);
    if (auto) {
      saveToken(auto.token, auto.refreshToken || "");
      const ok = await refreshUser();
      if (ok && state.user) {
        MC.loadServerSettings().then(() => MC.syncConfig());
        return;
      }
      clearToken();
      state.user = null;
      MC.accounts.upsert({ email: auto.email, token: "", refreshToken: "", autoLogin: false });
      MC.bus.emit("auth");
      openLogin({ email: auto.email });
      return;
    }
    const wanted = accounts.find((a) => a.autoLogin);
    if (wanted) openLogin({ email: wanted.email });
  }

  /* ------------------------------------------------------------------ */
  /* Boot splash (slogan while loading)                                 */
  /* ------------------------------------------------------------------ */
  function initBootSplash() {
    const splash = document.getElementById("boot-splash");
    if (!splash) return null;
    const started = Date.now();
    const sloganEl = document.getElementById("boot-splash-slogan");
    const showSlogan = (text) => {
      if (sloganEl && text) sloganEl.textContent = text;
    };
    showSlogan(t("start.defaultSlogan"));
    if (!(state.settings && state.settings.showTerms === false)) {
      api("/api/terms/random?category=auto", { timeout: 6000, noAuth: true })
        .then((res) => {
          if (res && res.text) showSlogan(res.text);
        })
        .catch(() => {
          /* keep the default slogan */
        });
    }
    return () => {
      const wait = Math.max(0, 900 - (Date.now() - started));
      setTimeout(() => {
        splash.classList.add("is-done");
        setTimeout(() => {
          if (splash && splash.parentNode) splash.parentNode.removeChild(splash);
        }, 600);
      }, wait);
    };
  }

  function boot() {
    if (state.booted) return;
    state.booted = true;
    const finishSplash = initBootSplash();
    if (MC.chrome && MC.chrome.init) MC.chrome.init();
    renderStatusbar();
    bindStatusbar();
    buildOverlay();
    const rerender = () => renderStatusbar();
    ["auth", "mcaccount", "versions", "game", "status", "install", "language", "settings", "theme", "avatar"].forEach((evt) => {
      statusUnsubs.push(MC.bus.on(evt, rerender));
    });
    if (bridge.available()) {
      MC.requestStatus();
      MC.versions.refresh();
    }
    restoreSession();
    if (finishSplash) finishSplash();
  }

  MC.openLogin = openLogin;
  MC.closeLogin = closeLogin;
  MC.refreshUser = refreshUser;
  MC.logout = logout;
  MC.app = { boot: boot, renderStatusbar: renderStatusbar };

  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", boot);
  else boot();
})();
