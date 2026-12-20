/* MChub settings page (Win10-style left categories + right content, 13 categories). */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const esc = MC.esc;
  const icon = MC.icon;
  const state = MC.state;
  const api = MC.api;
  const bridge = MC.bridge;
  const ls = MC.ls;
  const consts = MC.consts;

  const CATS = [
    { id: "account", icon: "user", key: "settings.cat.account" },
    { id: "java", icon: "chip", key: "settings.cat.java" },
    { id: "widgets", icon: "layers", key: "settings.cat.widgets" },
    { id: "friends", icon: "users", key: "settings.cat.friends" },
    { id: "news", icon: "news", key: "settings.cat.news" },
    { id: "score", icon: "shield", key: "settings.cat.score" },
    { id: "theme", icon: "palette", key: "settings.cat.theme" },
    { id: "language", icon: "language", key: "settings.cat.language" },
    { id: "isolation", icon: "layers", key: "settings.cat.isolation" },
    { id: "download", icon: "download", key: "settings.cat.download" },
    { id: "memory", icon: "cpu", key: "settings.cat.memory" },
    { id: "terms", icon: "chat", key: "settings.cat.terms" },
    { id: "about", icon: "info", key: "settings.cat.about" },
  ];

  const S = {
    cat: "account",
    mounted: false,
    root: null,
    unsubs: [],
    memTimer: null,
    avatarBusy: false,
    friends: { loaded: false, loading: false, error: "", list: [], requests: [], selMode: false, sel: {} },
    score: { loaded: false, loading: false, error: "", data: null },
    sub: { text: "" },
  };

  /* ------------------------------------------------------------------ */
  /* Shared helpers                                                     */
  /* ------------------------------------------------------------------ */
  function field(label, control, hint) {
    return (
      '<div class="form-field' + (hint ? " has-hint" : "") + '">' +
      (label ? '<label class="label">' + esc(label) + "</label>" : "") +
      control +
      (hint ? '<p class="hint">' + esc(hint) + "</p>" : "") +
      "</div>"
    );
  }
  function toggleRow(key, title, sub, checked, attrs) {
    return (
      '<label class="toggle-row"' + (attrs || "") + ">" +
      '<span class="toggle-main"><span class="toggle-title">' + esc(title) + "</span>" +
      (sub ? '<span class="toggle-sub">' + esc(sub) + "</span>" : "") +
      "</span>" +
      '<input type="checkbox" class="switch" data-check="' + esc(key) + '"' + (checked ? " checked" : "") + ">" +
      "</label>"
    );
  }
  function sectionCard(title, iconName, body, extra) {
    return (
      '<section class="card set-card">' +
      '<div class="card-head"><div class="card-title">' + icon(iconName || "info", 17) + "<span>" + esc(title) + "</span></div>" + (extra || "") + "</div>" +
      '<div class="card-body">' + body + "</div>" +
      "</section>"
    );
  }
  function pageHead() {
    return (
      '<div class="page-head">' +
      '<div class="page-head-main">' +
      '<div class="eyebrow">' + esc(t("nav.settingsEyebrow")) + "</div>" +
      '<h1 class="page-title">' + esc(t("nav.settings")) + "</h1>" +
      '<p class="page-sub">' + esc(t("settings.sub")) + "</p>" +
      "</div>" +
      '<div class="page-actions">' +
      '<button class="btn btn-ghost" type="button" data-act="goto-language">' + icon("language", 15) + "<span>" + esc(t("settings.languageQuick")) + "</span></button>" +
      "</div>" +
      "</div>"
    );
  }
  function paneHtml() {
    const body = paneFor(S.cat);
    return (
      '<div class="set-head">' +
      '<h2 class="set-head-title">' + icon((CATS.find((c) => c.id === S.cat) || CATS[0]).icon, 18) + "<span>" + esc(t("settings.cat." + S.cat)) + "</span></h2>" +
      "</div>" +
      '<div class="set-pane" id="set-pane-inner">' + body + "</div>"
    );
  }
  function renderAll() {
    if (!S.root) return;
    S.root.innerHTML = pageHead() + '<div class="settings-layout"><nav class="card set-nav" aria-label="' + esc(t("nav.settings")) + '">' + navHtml() + '</nav><div class="set-content" id="set-content">' + paneHtml() + "</div></div>";
  }
  function navHtml() {
    return CATS.map((c) => {
      const on = c.id === S.cat;
      return (
        '<button class="set-cat' + (on ? " is-active" : "") + '" type="button" data-cat="' + c.id + '"' + (on ? ' aria-current="true"' : "") + ">" +
        '<span class="set-cat-ic">' + icon(c.icon, 17) + "</span>" +
        '<span class="set-cat-label">' + esc(t(c.key)) + "</span>" +
        '<span class="set-cat-chev">' + icon("chevronRight", 14) + "</span>" +
        "</button>"
      );
    }).join("");
  }
  function renderPane() {
    if (!S.root) return;
    const host = S.root.querySelector("#set-content");
    const pane = S.root.querySelector("#set-pane-inner");
    if (host && pane) {
      host.innerHTML = paneHtml();
    } else {
      renderAll();
    }
  }
  function refreshNav() {
    if (!S.root) return;
    const nav = S.root.querySelector(".set-nav");
    if (nav) nav.innerHTML = navHtml();
  }
  function setCat(id) {
    if (!CATS.some((c) => c.id === id)) id = "account";
    if (S.cat === id) return;
    S.cat = id;
    refreshNav();
    renderPane();
    onEnterCat();
  }
  function onEnterCat() {
    stopMemTimer();
    if (S.cat === "java" && bridge.available() && !state.java.loading) MC.java.refresh();
    if (S.cat === "friends" && state.user) loadFriends();
    if (S.cat === "score" && state.user) loadScore();
    if (S.cat === "memory") {
      if (bridge.available()) MC.requestStatus();
      startMemTimer();
    }
  }

  /* ------------------------------------------------------------------ */
  /* Settings writes                                                    */
  /* ------------------------------------------------------------------ */
  async function putRestricted(patch, revert) {
    if (!state.user || state.user.isSupport) {
      MC.updateSettings(patch);
      return true;
    }
    try {
      await api("/api/me/settings", { method: "PUT", body: patch, timeout: 12000 });
      MC.updateSettings(patch, { pushServer: false });
      return true;
    } catch (e) {
      if (e && e.status === 403) {
        MC.toast(t("settings.supportOnly"), "warn");
        if (typeof revert === "function") revert();
        return false;
      }
      if (e && e.status === 400) {
        MC.toast(MC.errText(e), "error");
        if (typeof revert === "function") revert();
        return false;
      }
      // Offline / endpoint missing: keep local preference.
      MC.updateSettings(patch, { pushServer: false });
      return true;
    }
  }
  function savePlain(patch) {
    MC.updateSettings(patch);
  }

  /* ------------------------------------------------------------------ */
  /* Account pane                                                       */
  /* ------------------------------------------------------------------ */
  function backgroundCards() {
    return (
      '<div class="bg-grid">' +
      consts.BACKGROUNDS.map((b) => {
        const on = state.settings.backgroundId === b.id;
        return (
          '<button class="bg-card' + (on ? " is-active" : "") + '" type="button" data-act="bg-apply" data-bg="' + esc(b.id) + '">' +
          '<span class="bg-swatch bg-swatch-' + esc(b.id) + '">' + (on ? '<span class="bg-check">' + icon("check", 14) + "</span>" : "") + "</span>" +
          '<span class="bg-name">' + esc(t(b.nameKey)) + "</span>" +
          "</button>"
        );
      }).join("") +
      "</div>"
    );
  }

  function paneAccount() {
    const u = state.user;
    const s = state.settings;
    let html = "";

    if (!u) {
      html += sectionCard(
        t("settings.accountTitle"),
        "user",
        '<div class="gate-inline">' +
          '<span class="gate-inline-ic">' + icon("login", 28) + "</span>" +
          '<div class="gate-inline-main"><div class="gate-inline-title">' + esc(t("settings.loginRequired")) + "</div>" +
          '<div class="gate-inline-sub">' + esc(t("settings.accountLoginSub")) + "</div></div>" +
          '<button class="btn btn-primary" type="button" data-act="open-login">' + icon("login", 15) + "<span>" + esc(t("settings.loginNow")) + "</span></button>" +
        "</div>"
      );
    } else {
      const profile =
        '<div class="set-profile">' +
        '<div class="set-avatar-wrap">' +
        MC.avatarHtml(u.username || u.email, { url: u.avatarUrl, size: 76, cls: "set-avatar" }) +
        '<button class="set-avatar-btn" type="button" data-act="avatar-pick" title="' + esc(t("settings.avatarUpload")) + '"' + (S.avatarBusy ? " disabled" : "") + ">" + (S.avatarBusy ? '<span class="spinner"></span>' : icon("image", 14)) + "</button>" +
        '<input type="file" id="set-avatar-file" accept="image/png,image/jpeg,image/webp,image/gif" hidden data-check="avatar-file">' +
        "</div>" +
        '<div class="set-profile-main">' +
        '<div class="set-profile-name">' + esc(u.username || u.email) +
        ' <span class="chip chip-accent">' + esc(t("settings.level")) + " " + esc(u.level == null ? 0 : u.level) + "</span>" +
        (u.isSupport ? ' <span class="chip chip-support">' + icon("star", 11) + "<span>Support</span></span>" : "") +
        "</div>" +
        '<div class="set-profile-mail">' + icon("mail", 13) + "<span>" + esc(u.email || "") + "</span></div>" +
        '<div class="set-profile-actions">' +
        '<button class="btn btn-ghost btn-sm" type="button" data-act="refresh-me">' + icon("refresh", 14) + "<span>" + esc(t("settings.accountRefresh")) + "</span></button>" +
        '<button class="btn btn-ghost btn-sm" type="button" data-act="logout">' + icon("logout", 14) + "<span>" + esc(t("settings.logout")) + "</span></button>" +
        "</div>" +
        "</div>" +
        '<div class="set-profile-side">' +
        '<div class="set-avatar-note">' + esc(t("settings.avatarHint")) + "</div>" +
        "</div>" +
        "</div>" +
        "<form class=\"set-sig-form\" data-form=\"sig\">" +
        field(
          t("settings.signature"),
          '<div class="input-row"><input class="input" name="signature" maxlength="100" value="' + esc(u.signature || s.signature || "") + '" placeholder="' + esc(t("settings.signaturePh")) + '">' +
            '<button class="btn btn-ghost" type="submit">' + esc(t("common.save")) + "</button></div>",
          u.isSupport ? t("settings.signatureHint") : t("settings.signatureSupportHint")
        ) +
        "</form>";

      html += sectionCard(t("settings.profileTitle"), "user", profile);

      html += sectionCard(
        t("settings.changeEmail"),
        "mail",
        '<form data-form="email">' +
          '<div class="form-grid">' +
          field(t("settings.newEmail"), '<input class="input" name="newEmail" type="email" autocomplete="email" placeholder="' + esc(t("login.emailPlaceholder")) + '">') +
          field(t("settings.currentPassword"), '<input class="input" name="password" type="password" autocomplete="current-password" placeholder="' + esc(t("settings.currentPasswordPh")) + '">') +
          "</div>" +
          '<div class="form-actions"><button class="btn btn-primary" type="submit">' + icon("check", 15) + "<span>" + esc(t("settings.emailSave")) + "</span></button></div>" +
        "</form>",
        '<span class="card-sub">' + esc(t("settings.changeEmailSub")) + "</span>"
      );

      html += sectionCard(
        t("settings.changePassword"),
        "shield",
        '<form data-form="pwd">' +
          '<div class="form-grid">' +
          field(t("settings.currentPassword"), '<input class="input" name="current" type="password" autocomplete="current-password" placeholder="' + esc(t("settings.currentPasswordPh")) + '">') +
          field(t("settings.newPassword"), '<input class="input" name="next" type="password" autocomplete="new-password" placeholder="' + esc(t("settings.newPasswordPh")) + '">') +
          field(t("settings.confirmPassword"), '<input class="input" name="confirm" type="password" autocomplete="new-password" placeholder="' + esc(t("settings.newPasswordPh")) + '">') +
          "</div>" +
          '<div class="form-actions"><button class="btn btn-primary" type="submit">' + icon("check", 15) + "<span>" + esc(t("settings.passwordSave")) + "</span></button></div>" +
        "</form>",
        '<span class="card-sub">' + esc(t("settings.changePasswordSub")) + "</span>"
      );
    }

    // Saved accounts / multi-account switch
    const accounts = MC.accounts.list().slice().sort((a, b) => (b.autoLogin ? 1 : 0) - (a.autoLogin ? 1 : 0) || (b.updatedAt || 0) - (a.updatedAt || 0));
    let savedHtml = "";
    if (accounts.length) {
      savedHtml =
        '<div class="acct-list">' +
        accounts.map((a) => {
          const isCur = u && a.email && u.email && a.email.toLowerCase() === u.email.toLowerCase();
          return (
            '<div class="acct-row' + (isCur ? " is-current" : "") + '">' +
            '<span class="acct-avatar" style="--hue:' + MC.misc.hashHue(a.email) + '">' + esc(String(a.nickname || a.email || "?").slice(0, 1).toUpperCase()) + "</span>" +
            '<span class="acct-main"><span class="acct-name">' + esc(a.nickname || a.email) + (a.autoLogin ? ' <span class="chip chip-mini chip-accent">' + esc(t("login.autoTag")) + "</span>" : "") + (isCur ? ' <span class="chip chip-mini">' + esc(t("settings.currentTag")) + "</span>" : "") + "</span>" +
            '<span class="acct-mail">' + esc(a.email) + "</span></span>" +
            '<label class="check acct-auto"><input type="checkbox" data-check="account-auto" data-email="' + esc(a.email) + '"' + (a.autoLogin ? " checked" : "") + "><span>" + esc(t("settings.autoLogin")) + "</span></label>" +
            '<span class="acct-actions">' +
            (isCur ? "" : '<button class="btn btn-ghost btn-sm" type="button" data-act="account-switch" data-email="' + esc(a.email) + '">' + icon("login", 13) + "<span>" + esc(t("settings.switch")) + "</span></button>") +
            '<button class="icon-btn" type="button" data-act="account-remove" data-email="' + esc(a.email) + '" title="' + esc(t("settings.removeAccount")) + '" aria-label="' + esc(t("settings.removeAccount")) + '">' + icon("trash", 14) + "</button>" +
            "</span>" +
            "</div>"
          );
        }).join("") +
        "</div>";
    } else {
      savedHtml = '<div class="empty-note">' + esc(t("settings.savedEmpty")) + "</div>";
    }
    html += sectionCard(
      t("settings.savedTitle"),
      "users",
      savedHtml + '<p class="hint">' + esc(t("settings.savedSub")) + "</p>",
      ""
    );

    html += sectionCard(
      t("settings.backgroundTitle"),
      "image",
      backgroundCards() + '<p class="hint">' + esc(t("settings.backgroundSub")) + "</p>",
      ""
    );
    return html;
  }

  function fileToDataUrl(file) {
    return new Promise((resolve, reject) => {
      const reader = new FileReader();
      reader.onload = () => resolve(String(reader.result || ""));
      reader.onerror = () => reject(new Error("read"));
      reader.readAsDataURL(file);
    });
  }
  function resizeImage(file, size) {
    return fileToDataUrl(file).then(
      (dataUrl) =>
        new Promise((resolve, reject) => {
          const img = new Image();
          img.onload = () => {
            try {
              const canvas = document.createElement("canvas");
              canvas.width = size;
              canvas.height = size;
              const ctx = canvas.getContext("2d");
              const scale = Math.max(size / img.width, size / img.height);
              const w = img.width * scale;
              const h = img.height * scale;
              ctx.drawImage(img, (size - w) / 2, (size - h) / 2, w, h);
              resolve(canvas.toDataURL("image/png"));
            } catch (e) {
              reject(e);
            }
          };
          img.onerror = () => reject(new Error("image"));
          img.src = dataUrl;
        })
    );
  }
  async function onAvatarFile(input) {
    const file = input.files && input.files[0];
    if (!file) return;
    if (!/^image\/(png|jpeg|webp|gif)$/i.test(file.type)) {
      MC.toast(t("settings.avatarType"), "error");
      return;
    }
    if (file.size > 2 * 1024 * 1024) {
      MC.toast(t("settings.avatarSize"), "error");
      return;
    }
    if (S.avatarBusy) return;
    S.avatarBusy = true;
    renderPane();
    try {
      const dataUrl = await resizeImage(file, 256);
      const res = await api("/api/me/avatar", { method: "POST", body: { dataUrl: dataUrl }, timeout: 20000 });
      if (state.user) state.user.avatarUrl = (res && res.avatarUrl) || dataUrl;
      MC.bus.emit("avatar");
      MC.toast(t("settings.avatarUpdated"), "success");
    } catch (e) {
      MC.toast(e && e.status ? MC.errText(e) : t("settings.avatarFailed"), "error");
    } finally {
      S.avatarBusy = false;
      renderPane();
    }
  }

  async function switchAccount(email) {
    const acc = MC.accounts.find(email);
    if (!acc || !acc.token) {
      MC.openLogin({ email: email });
      return;
    }
    ls.setRaw("mchub.token", acc.token);
    ls.setRaw("mchub.refresh", acc.refreshToken || "");
    const ok = await MC.refreshUser();
    if (ok && state.user) {
      ls.setRaw("mchub.loginEmail", state.user.email || email);
      MC.accounts.upsert({ email: email, nickname: state.user.username || acc.nickname || "" });
      await MC.loadServerSettings();
      MC.syncConfig();
      MC.bus.emit("auth");
      MC.toast(t("settings.switched", { name: state.user.username || email }), "success");
    } else {
      ls.setRaw("mchub.token", "");
      MC.toast(t("login.savedExpired"), "warn");
      MC.openLogin({ email: email });
    }
  }

  async function saveSignature(form) {
    const input = form.querySelector('input[name="signature"]');
    if (!input) return;
    const val = String(input.value || "").trim();
    if (val.length > 100) {
      MC.toast(t("settings.signatureTooLong"), "warn");
      return;
    }
    const prev = state.settings.signature || "";
    const ok = await putRestricted({ signature: val }, () => {
      input.value = prev;
    });
    if (ok) {
      MC.toast(t("settings.signatureSaved"), "success");
      if (state.user) state.user.signature = val;
      renderPane();
    }
  }
  async function saveEmail(form) {
    const newEmail = String((form.querySelector('input[name="newEmail"]') || {}).value || "").trim();
    const password = String((form.querySelector('input[name="password"]') || {}).value || "");
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(newEmail)) {
      MC.toast(t("login.invalidEmail"), "error");
      return;
    }
    if (!password) {
      MC.toast(t("settings.needPassword"), "error");
      return;
    }
    const btn = form.querySelector('button[type="submit"]');
    if (btn) btn.disabled = true;
    try {
      const res = await api("/api/me/email", { method: "POST", body: { password: password, newEmail: newEmail }, timeout: 15000 });
      if (state.user) state.user.email = (res && res.email) || newEmail;
      MC.accounts.upsert({ email: newEmail, nickname: (state.user && state.user.username) || "", token: ls.getRaw("mchub.token", ""), refreshToken: ls.getRaw("mchub.refresh", "") });
      MC.toast(t("settings.emailSaved"), "success");
      MC.bus.emit("auth");
      renderPane();
    } catch (e) {
      MC.toast(MC.errText(e), "error");
    } finally {
      if (btn) btn.disabled = false;
    }
  }
  async function savePassword(form) {
    const current = String((form.querySelector('input[name="current"]') || {}).value || "");
    const next = String((form.querySelector('input[name="next"]') || {}).value || "");
    const confirm = String((form.querySelector('input[name="confirm"]') || {}).value || "");
    if (next.length < 8) {
      MC.toast(t("login.shortPassword"), "error");
      return;
    }
    if (next !== confirm) {
      MC.toast(t("settings.passwordMismatch"), "error");
      return;
    }
    const btn = form.querySelector('button[type="submit"]');
    if (btn) btn.disabled = true;
    try {
      await api("/api/me/password", { method: "POST", body: { currentPassword: current, newPassword: next }, timeout: 15000 });
      MC.toast(t("settings.passwordSaved"), "success");
      form.reset();
    } catch (e) {
      MC.toast(MC.errText(e), "error");
    } finally {
      if (btn) btn.disabled = false;
    }
  }

  /* ------------------------------------------------------------------ */
  /* Java pane                                                          */
  /* ------------------------------------------------------------------ */
  function paneJava() {
    const jv = state.java;
    const dl = jv.downloading;
    let html = "";
    if (!bridge.available()) {
      html += sectionCard(t("settings.javaTitle"), "chip", '<div class="empty-note">' + esc(t("err.needDesktopLong")) + "</div>");
      return html;
    }
    let listHtml;
    if (jv.loading && !jv.list.length) {
      listHtml = '<div class="empty-note"><span class="spinner"></span> ' + esc(t("settings.javaLoading")) + "</div>";
    } else if (jv.error && !jv.list.length) {
      listHtml = '<div class="empty-note">' + esc(jv.error) + "</div>";
    } else if (!jv.list.length) {
      listHtml = '<div class="empty-note">' + esc(t("settings.javaEmpty")) + "<br>" + esc(t("settings.javaEmptySub")) + "</div>";
    } else {
      listHtml =
        '<div class="java-list">' +
        jv.list.map((j) => {
          const isDef = jv.override && String(jv.override).toLowerCase() === String(j.path).toLowerCase();
          return (
            '<div class="java-row' + (isDef ? " is-default" : "") + '">' +
            '<span class="java-ic">' + icon("chip", 20) + "</span>" +
            '<span class="java-main"><span class="java-title">' + esc(t("settings.javaVersion")) + " " + esc(j.major || "?") + (j.vendor ? ' <span class="java-vendor">' + esc(j.vendor) + "</span>" : "") + (isDef ? ' <span class="chip chip-accent">' + esc(t("settings.javaCurrent")) + "</span>" : "") + "</span>" +
            '<span class="java-path" title="' + esc(j.path) + '">' + esc(j.path) + "</span></span>" +
            '<span class="java-actions">' +
            (isDef
              ? '<button class="btn btn-ghost btn-sm" type="button" data-act="java-clear">' + esc(t("settings.javaClearDefault")) + "</button>"
              : '<button class="btn btn-ghost btn-sm" type="button" data-act="java-default" data-path="' + esc(j.path) + '">' + esc(t("settings.javaDefault")) + "</button>") +
            "</span>" +
            "</div>"
          );
        }).join("") +
        "</div>";
    }
    html += sectionCard(
      t("settings.javaTitle"),
      "chip",
      listHtml +
        (dl
          ? '<div class="java-dl"><span class="spinner"></span><span>' + esc(t("settings.javaDownloading", { major: dl.major, pct: Math.round((Number(dl.fraction) || 0) * 100) })) + "</span>" +
            '<span class="progress mini"><span class="progress-bar" style="width:' + Math.max(4, Math.round((Number(dl.fraction) || 0) * 100)) + '%"></span></span></div>'
          : "") +
        '<div class="form-actions set-java-actions">' +
        '<button class="btn btn-ghost btn-sm" type="button" data-act="java-refresh">' + icon("refresh", 14) + "<span>" + esc(t("common.refresh")) + "</span></button>" +
        '<button class="btn btn-ghost btn-sm" type="button" data-act="java-add">' + icon("plus", 14) + "<span>" + esc(t("settings.javaAdd")) + "</span></button>" +
        '<button class="btn btn-primary btn-sm" type="button" data-act="java-download" data-major="21"' + (dl ? " disabled" : "") + ">" + icon("download", 14) + "<span>" + esc(t("settings.javaDownload21")) + "</span></button>" +
        "</div>",
      '<span class="card-sub">' + esc(t("settings.javaSub")) + "</span>"
    );

    const auto = !!state.autoDownloadJava;
    html += sectionCard(
      t("settings.javaAuto"),
      "sparkles",
      '<label class="toggle-row"><span class="toggle-main"><span class="toggle-title">' + esc(t("settings.javaAuto")) + "</span>" +
        '<span class="toggle-sub">' + esc(t("settings.javaAutoSub")) + "</span></span>" +
        '<input type="checkbox" class="switch" data-check="javaAuto"' + (auto ? " checked" : "") + "></label>",
      ""
    );
    return html;
  }
  function setJavaAuto(checked) {
    state.autoDownloadJava = !!checked;
    ls.set("mchub.javaAuto", state.autoDownloadJava);
    if (bridge.available()) bridge.send("set-config", { autoDownloadJava: state.autoDownloadJava });
    MC.toast(t("settings.javaAutoSaved"), "success");
  }

  /* ------------------------------------------------------------------ */
  /* Widgets pane                                                       */
  /* ------------------------------------------------------------------ */
  function paneWidgets() {
    const w = MC.widgets;
    const rows = w.order
      .map((type) => {
        const def = w.defs[type];
        const has = w.has(type);
        return (
          '<div class="widget-row' + (has ? " is-on" : "") + '">' +
          '<span class="widget-row-ic">' + icon(def.icon, 22) + "</span>" +
          '<span class="widget-row-main"><span class="widget-row-name">' + esc(t(def.nameKey)) + "</span>" +
          '<span class="widget-row-desc">' + esc(t(def.descKey)) + "</span></span>" +
          '<span class="widget-row-actions">' +
          (has
            ? '<span class="chip chip-accent">' + icon("check", 11) + "<span>" + esc(t("settings.widgetsOn")) + "</span></span>" +
              '<button class="btn btn-ghost btn-sm" type="button" data-act="widget-remove" data-type="' + esc(type) + '">' + icon("trash", 13) + "<span>" + esc(t("settings.widgetsRemove")) + "</span></button>"
            : '<button class="btn btn-primary btn-sm" type="button" data-act="widget-add" data-type="' + esc(type) + '">' + icon("plus", 13) + "<span>" + esc(t("settings.widgetsAdd")) + "</span></button>") +
          "</span>" +
          "</div>"
        );
      })
      .join("");
    return sectionCard(
      t("settings.widgetsTitle"),
      "layers",
      '<div class="widget-mgr">' + rows + "</div>" +
        '<div class="form-actions"><button class="btn btn-ghost btn-sm" type="button" data-act="widgets-reset">' + icon("refresh", 14) + "<span>" + esc(t("settings.widgetsReset")) + "</span></button></div>" +
        '<p class="hint">' + esc(t("settings.widgetsHint")) + "</p>",
      '<span class="card-sub">' + esc(t("settings.widgetsSub")) + "</span>"
    );
  }

  /* ------------------------------------------------------------------ */
  /* Friends pane                                                       */
  /* ------------------------------------------------------------------ */
  async function loadFriends() {
    const F = S.friends;
    if (!state.user) return;
    if (F.loading) return;
    F.loading = true;
    F.error = "";
    renderPane();
    try {
      const [friends, requests] = await Promise.all([
        api("/api/friends", { timeout: 12000 }),
        api("/api/friends/requests", { timeout: 12000 }).catch(() => []),
      ]);
      F.list = Array.isArray(friends) ? friends : [];
      F.requests = Array.isArray(requests) ? requests : [];
      F.loaded = true;
      F.sel = {};
      F.selMode = false;
    } catch (e) {
      F.error = MC.errText(e);
      F.loaded = true;
    } finally {
      F.loading = false;
      if (S.cat === "friends") renderPane();
    }
  }
  function paneFriends() {
    if (!state.user) {
      return sectionCard(
        t("settings.friendsTitle"),
        "users",
        '<div class="gate-inline"><span class="gate-inline-ic">' + icon("login", 28) + "</span>" +
          '<div class="gate-inline-main"><div class="gate-inline-title">' + esc(t("settings.friendsLogin")) + "</div>" +
          '<div class="gate-inline-sub">' + esc(t("settings.friendsLoginSub")) + "</div></div>" +
          '<button class="btn btn-primary" type="button" data-act="open-login">' + icon("login", 15) + "<span>" + esc(t("settings.loginNow")) + "</span></button></div>"
      );
    }
    const F = S.friends;
    if (F.loading && !F.loaded) {
      return sectionCard(t("settings.friendsTitle"), "users", '<div class="empty-note"><span class="spinner"></span> ' + esc(t("common.loading")) + "</div>");
    }
    if (F.error && !F.loaded) {
      return sectionCard(t("settings.friendsTitle"), "users", '<div class="empty-note">' + esc(F.error) + '<div class="form-actions"><button class="btn btn-primary btn-sm" type="button" data-act="friends-refresh">' + esc(t("common.retry")) + "</button></div></div>");
    }
    let html = "";
    // Requests
    if (F.requests.length) {
      html += sectionCard(
        t("settings.friendsRequests"),
        "users",
        '<div class="friend-req-list">' +
          F.requests
            .map(
              (r) =>
                '<div class="friend-req">' +
                MC.avatarHtml(r.fromUsername || "?", { size: 34 }) +
                '<span class="friend-req-main"><span class="friend-req-name">' + esc(r.fromUsername || t("settings.unknownUser")) + "</span>" +
                '<span class="friend-req-sub">' + esc(t("settings.friendRequestSub")) + "</span></span>" +
                '<span class="friend-req-actions">' +
                '<button class="btn btn-primary btn-sm" type="button" data-act="req-accept" data-id="' + esc(r.id) + '">' + icon("check", 13) + "<span>" + esc(t("settings.friendAccept")) + "</span></button>" +
                '<button class="btn btn-ghost btn-sm" type="button" data-act="req-ignore" data-id="' + esc(r.id) + '">' + esc(t("settings.friendIgnore")) + "</button>" +
                "</span></div>"
            )
            .join("") +
          "</div>"
      );
    }
    const selCount = Object.keys(F.sel).filter((k) => F.sel[k]).length;
    const rows = F.list.length
      ? '<div class="friend-mgr-list">' +
        F.list
          .map((f) => {
            const tagKey = f.tag === "special" ? "settings.friendTagSpecial" : f.tag === "mute" ? "settings.friendTagMute" : "settings.friendTagNormal";
            const on = !!F.sel[f.id];
            return (
              '<div class="friend-mgr-row' + (on ? " is-selected" : "") + '">' +
              (F.selMode ? '<input type="checkbox" class="friend-mgr-check" data-check="friend-sel" data-id="' + esc(f.id) + '"' + (on ? " checked" : "") + ">" : "") +
              MC.avatarHtml(f.username, { size: 36 }) +
              '<span class="friend-mgr-main"><span class="friend-mgr-name">' + esc(f.remark || f.username) + (f.remark ? ' <span class="friend-mgr-user">@' + esc(f.username) + "</span>" : "") +
              ' <span class="chip chip-mini' + (f.tag === "special" ? " chip-accent" : f.tag === "mute" ? " chip-muted" : "") + '">' + esc(t(tagKey)) + "</span>" +
              (f.online ? '<span class="online-dot" title="' + esc(t("friends.online")) + '"></span>' : "") +
              "</span>" +
              '<span class="friend-mgr-actions">' +
              '<button class="btn btn-ghost btn-sm" type="button" data-act="friend-tag" data-id="' + esc(f.id) + '">' + icon("tag", 13) + "<span>" + esc(t("settings.friendEdit")) + "</span></button>" +
              '<button class="icon-btn" type="button" data-act="friend-del" data-id="' + esc(f.id) + '" title="' + esc(t("settings.friendDelete")) + '" aria-label="' + esc(t("settings.friendDelete")) + '">' + icon("trash", 14) + "</button>" +
              "</span>" +
              "</div>"
            );
          })
          .join("") +
        "</div>"
      : '<div class="empty-note">' + esc(t("settings.friendsEmpty")) + "</div>";
    html += sectionCard(
      t("settings.friendsTitle"),
      "users",
      '<div class="friend-mgr-bar">' +
        '<span class="friend-mgr-count">' + esc(t("settings.friendsCount", { count: F.list.length })) + "</span>" +
        '<span class="friend-mgr-tools">' +
        '<button class="btn btn-ghost btn-sm" type="button" data-act="friends-refresh">' + icon("refresh", 14) + "<span>" + esc(t("common.refresh")) + "</span></button>" +
        '<button class="btn ' + (F.selMode ? "btn-ghost" : "btn-ghost") + ' btn-sm" type="button" data-act="friends-bulk-toggle">' + icon("check", 14) + "<span>" + esc(F.selMode ? t("settings.friendBulkCancel") : t("settings.friendBulk")) + "</span></button>" +
        (F.selMode ? '<button class="btn btn-danger btn-sm" type="button" data-act="friends-bulk-del"' + (selCount ? "" : " disabled") + ">" + icon("trash", 14) + "<span>" + esc(t("settings.friendBulkDelete", { count: selCount })) + "</span></button>" : "") +
        "</span>" +
        "</div>" +
        rows,
      '<span class="card-sub">' + esc(t("settings.friendsSub")) + "</span>"
    );
    return html;
  }
  function openTagDialog(friend) {
    const body =
      '<p class="hint">' + esc(t("settings.friendTagSub", { name: friend.username })) + "</p>" +
      field(
        t("settings.friendRemark"),
        '<input class="input" id="ft-remark" maxlength="20" value="' + esc(friend.remark || "") + '" placeholder="' + esc(t("settings.friendRemarkPh")) + '">'
      ) +
      field(
        t("settings.friendTag"),
        '<select class="input select" id="ft-tag">' +
          '<option value="normal"' + (friend.tag === "normal" || !friend.tag ? " selected" : "") + ">" + esc(t("settings.friendTagNormal")) + "</option>" +
          '<option value="special"' + (friend.tag === "special" ? " selected" : "") + ">" + esc(t("settings.friendTagSpecial")) + "</option>" +
          '<option value="mute"' + (friend.tag === "mute" ? " selected" : "") + ">" + esc(t("settings.friendTagMute")) + "</option>" +
        "</select>"
      );
    MC.dialog({
      title: esc(t("settings.friendTagTitle", { name: friend.username })),
      body: body,
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t("common.save"),
          variant: "primary",
          onClick: async ({ close, setBusy }) => {
            const remark = String((document.getElementById("ft-remark") || {}).value || "").trim();
            const tag = String((document.getElementById("ft-tag") || {}).value || "normal");
            if (remark.length > 20) {
              MC.toast(t("settings.friendRemarkTooLong"), "warn");
              return false;
            }
            setBusy(true);
            try {
              const res = await api("/api/friends/" + encodeURIComponent(friend.id) + "/tag", { method: "PUT", body: { tag: tag, remark: remark }, timeout: 12000 });
              friend.remark = (res && res.remark != null ? res.remark : remark) || "";
              friend.tag = (res && res.tag) || tag;
              MC.toast(t("settings.friendTagSaved"), "success");
              close();
              if (S.cat === "friends") renderPane();
            } catch (e) {
              MC.toast(MC.errText(e), "error");
            } finally {
              setBusy(false);
            }
            return false;
          },
        },
      ],
    });
  }
  async function deleteFriend(friend) {
    MC.dialog({
      title: esc(t("settings.friendDeleteTitle", { name: friend.username })),
      body: "<p>" + esc(t("settings.friendDeleteBody", { name: friend.username })) + "</p>",
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t("settings.friendDelete"),
          variant: "danger",
          autofocus: true,
          onClick: async ({ close, setBusy }) => {
            setBusy(true);
            try {
              await api("/api/friends/" + encodeURIComponent(friend.id), { method: "DELETE", timeout: 12000 });
              S.friends.list = S.friends.list.filter((x) => x.id !== friend.id);
              delete S.friends.sel[friend.id];
              MC.toast(t("settings.friendDeleted"), "success");
              close();
              if (S.cat === "friends") renderPane();
            } catch (e) {
              MC.toast(MC.errText(e), "error");
            } finally {
              setBusy(false);
            }
            return false;
          },
        },
      ],
    });
  }
  function bulkDeleteFriends() {
    const ids = Object.keys(S.friends.sel).filter((k) => S.friends.sel[k]);
    if (!ids.length) {
      MC.toast(t("settings.friendBulkNone"), "info");
      return;
    }
    MC.dialog({
      title: esc(t("settings.friendBulkTitle")),
      body: "<p>" + esc(t("settings.friendBulkBody", { count: ids.length })) + "</p>",
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t("settings.friendBulkConfirm"),
          variant: "danger",
          autofocus: true,
          onClick: async ({ close, setBusy }) => {
            setBusy(true);
            try {
              const res = await api("/api/friends/bulk-delete", { method: "POST", body: { userIds: ids }, timeout: 15000 });
              const removed = (res && res.removed) || ids.length;
              S.friends.list = S.friends.list.filter((x) => !ids.includes(x.id));
              S.friends.sel = {};
              S.friends.selMode = false;
              MC.toast(t("settings.friendBulkDone", { count: removed }), "success");
              close();
              if (S.cat === "friends") renderPane();
            } catch (e) {
              MC.toast(MC.errText(e), "error");
            } finally {
              setBusy(false);
            }
            return false;
          },
        },
      ],
    });
  }
  async function acceptRequest(id) {
    try {
      await api("/api/friends/requests/" + encodeURIComponent(id) + "/accept", { method: "POST", body: {}, timeout: 12000 });
      MC.toast(t("settings.friendAccepted"), "success");
      await loadFriends();
    } catch (e) {
      MC.toast(MC.errText(e), "error");
    }
  }
  async function ignoreRequest(id) {
    try {
      await api("/api/friends/requests/" + encodeURIComponent(id), { method: "DELETE", timeout: 12000 });
      S.friends.requests = S.friends.requests.filter((r) => r.id !== id);
      MC.toast(t("settings.friendIgnored"), "success");
      renderPane();
    } catch (e) {
      if (e && (e.status === 404 || e.status === 405)) {
        S.friends.requests = S.friends.requests.filter((r) => r.id !== id);
        MC.toast(t("settings.friendIgnoreUnsupported"), "info");
        renderPane();
      } else {
        MC.toast(MC.errText(e), "error");
      }
    }
  }

  /* ------------------------------------------------------------------ */
  /* News pane                                                          */
  /* ------------------------------------------------------------------ */
  function paneNews() {
    return sectionCard(
      t("settings.newsTitle"),
      "news",
      toggleRow("newsEmail", t("settings.newsToggle"), t("settings.newsToggleSub"), !!state.settings.newsEmail) +
        '<div class="info-banner">' + icon("info", 16) + "<span>" + esc(t("settings.newsNote")) + "</span></div>",
      '<span class="card-sub">' + esc(t("settings.newsSub")) + "</span>"
    );
  }

  /* ------------------------------------------------------------------ */
  /* Hidden score pane                                                  */
  /* ------------------------------------------------------------------ */
  async function loadScore() {
    const sc = S.score;
    if (!state.user || sc.loading) return;
    sc.loading = true;
    sc.error = "";
    renderPane();
    try {
      sc.data = await api("/api/hidden-score", { timeout: 12000 });
      sc.loaded = true;
    } catch (e) {
      sc.error = MC.errText(e);
      sc.loaded = true;
    } finally {
      sc.loading = false;
      if (S.cat === "score") renderPane();
    }
  }
  function paneScore() {
    if (!state.user) {
      return sectionCard(
        t("settings.scoreTitle"),
        "shield",
        '<div class="gate-inline"><span class="gate-inline-ic">' + icon("login", 28) + "</span>" +
          '<div class="gate-inline-main"><div class="gate-inline-title">' + esc(t("settings.scoreLogin")) + "</div>" +
          '<div class="gate-inline-sub">' + esc(t("settings.scoreLoginSub")) + "</div></div>" +
          '<button class="btn btn-primary" type="button" data-act="open-login">' + icon("login", 15) + "<span>" + esc(t("settings.loginNow")) + "</span></button></div>"
      );
    }
    const sc = S.score;
    let body = "";
    if (sc.loading && !sc.loaded) {
      body = '<div class="empty-note"><span class="spinner"></span> ' + esc(t("common.loading")) + "</div>";
    } else if (sc.error && !sc.loaded) {
      body = '<div class="empty-note">' + esc(sc.error) + '<div class="form-actions"><button class="btn btn-primary btn-sm" type="button" data-act="score-refresh">' + esc(t("common.retry")) + "</button></div></div>";
    } else if (sc.data) {
      const d = sc.data;
      const np = d.nextPenalty || {};
      const rules = d.rules || {};
      const pct = d.cap ? Math.max(0, Math.min(100, Math.round((Number(d.score || 0) / Number(d.cap || 1)) * 100))) : 0;
      body =
        '<div class="score-hero">' +
        '<div class="score-ring" style="--pct:' + pct + '"><span class="score-num">' + esc(d.score == null ? "—" : d.score) + '</span><span class="score-unit">/ ' + esc(d.cap == null ? "—" : d.cap) + "</span></div>" +
        '<div class="score-hero-main">' +
        '<div class="score-hero-title">' + esc(t("settings.scoreValue")) + "</div>" +
        '<div class="score-progress"><span class="progress"><span class="progress-bar" style="width:' + pct + '%"></span></span></div>' +
        '<div class="score-meta">' +
        '<span class="chip">' + esc(t("settings.scoreBaseCap", { value: d.baseCap == null ? "—" : d.baseCap })) + "</span>" +
        '<span class="chip">' + esc(t("settings.scoreRecovery", { value: d.recoveryPerDay == null ? "—" : d.recoveryPerDay })) + "</span>" +
        '<span class="chip chip-accent">' + esc(t("settings.scoreNextPenalty", { level: np.level || "—", min: np.min == null ? "—" : np.min, max: np.max == null ? "—" : np.max })) + "</span>" +
        "</div>" +
        '<span class="chip chip-muted">' + icon("eye", 11) + "<span>" + esc(t("settings.scorePrivate")) + "</span></span>" +
        "</div>" +
        "</div>";
      const deductions = Array.isArray(d.deductions) ? d.deductions : [];
      body +=
        '<div class="set-sub-title">' + esc(t("settings.scoreDeductions")) + "</div>" +
        (deductions.length
          ? '<ul class="score-ded">' + deductions.map((x) => "<li><span>" + esc(x.reason || "") + '</span><strong>-' + esc(x.amount == null ? "?" : x.amount) + "</strong></li>").join("") + "</ul>"
          : '<div class="empty-note">' + esc(t("settings.scoreNone")) + "</div>");
      const levels = Array.isArray(rules.levels) ? rules.levels : [];
      const pen = Array.isArray(rules.penalties) ? rules.penalties : [];
      if (levels.length) {
        body +=
          '<div class="set-sub-title">' + esc(t("settings.scoreRulesLevels")) + "</div>" +
          '<div class="score-table"><table><thead><tr><th>' + esc(t("settings.scoreRange")) + "</th><th>" + esc(t("settings.scorePenaltyLevel")) + "</th></tr></thead><tbody>" +
          levels.map((l) => "<tr><td>" + esc(l.max) + " ~ " + esc(l.min) + "</td><td><span class=\"chip\">" + esc(l.penalty) + "</span></td></tr>").join("") +
          "</tbody></table></div>";
      }
      if (pen.length) {
        body +=
          '<div class="set-sub-title">' + esc(t("settings.scoreRulesPenalties")) + "</div>" +
          '<div class="score-table"><table><thead><tr><th>' + esc(t("settings.scorePenaltyLevel")) + "</th><th>" + esc(t("settings.scorePenaltyRange")) + "</th></tr></thead><tbody>" +
          pen.map((p) => "<tr><td><span class=\"chip\">" + esc(p.level) + "</span></td><td>" + esc(p.min) + " ~ " + esc(p.max) + "</td></tr>").join("") +
          "</tbody></table></div>";
      }
      const notes = Array.isArray(rules.notes) ? rules.notes : [];
      if (notes.length) {
        body += '<div class="set-sub-title">' + esc(t("settings.scoreRulesNotes")) + "</div><ul class=\"score-notes\">" + notes.map((n) => "<li>" + esc(n) + "</li>").join("") + "</ul>";
      }
      body += '<p class="hint">' + esc(t("settings.scoreNote")) + "</p>";
    } else {
      body = '<div class="empty-note">' + esc(t("settings.scoreLoadFailed")) + "</div>";
    }
    return sectionCard(
      t("settings.scoreTitle"),
      "shield",
      body,
      '<span class="card-sub">' + esc(t("settings.scoreSub")) + "</span>"
    );
  }

  /* ------------------------------------------------------------------ */
  /* Theme pane                                                         */
  /* ------------------------------------------------------------------ */
  function paneTheme() {
    const u = state.user;
    const isSupport = !!(u && u.isSupport);
    const cur = state.settings.themeColor || "bluewhite";
    let html = "";
    if (!isSupport) {
      html +=
        '<div class="info-banner info-banner-warn">' + icon("info", 16) +
        "<span>" + esc(u ? t("settings.themeSupportHint") : t("settings.themeSupportHintGuest")) + "</span></div>" +
        '<div class="redeem-box">' +
        '<div class="redeem-main"><div class="redeem-title">' + esc(t("settings.redeemTitle")) + "</div>" +
        '<div class="redeem-sub">' + esc(t("settings.redeemSub")) + "</div></div>" +
        '<form class="redeem-form" data-form="redeem">' +
        '<input class="input" name="code" placeholder="' + esc(t("settings.redeemPlaceholder")) + '" autocomplete="off" spellcheck="false">' +
        '<button class="btn btn-primary" type="submit">' + icon("gift", 15) + "<span>" + esc(t("settings.redeemSubmit")) + "</span></button>" +
        "</form>" +
        "</div>";
    }
    html +=
      '<div class="theme-grid">' +
      consts.THEMES.map((th) => {
        const on = cur === th.id;
        const locked = !isSupport && !MC.isThemeFree(th.id);
        return (
          '<button class="theme-card' + (on ? " is-active" : "") + (locked ? " is-locked" : "") + '" type="button" data-act="theme-apply" data-theme="' + esc(th.id) + '" aria-pressed="' + (on ? "true" : "false") + '">' +
          '<span class="theme-swatch" style="--a:' + esc(th.a) + ";--b:" + esc(th.b) + '">' +
          (on ? '<span class="theme-check">' + icon("check", 14) + "</span>" : "") +
          (locked ? '<span class="theme-lock">' + icon("shield", 13) + "</span>" : "") +
          "</span>" +
          '<span class="theme-name">' + esc(t(th.nameKey)) + "</span>" +
          '<span class="theme-hex">' + esc(th.a) + " · " + esc(th.b) + "</span>" +
          "</button>"
        );
      }).join("") +
      "</div>";
    return sectionCard(
      t("settings.themeTitle"),
      "palette",
      html + '<p class="hint">' + esc(isSupport ? t("settings.themeSub") : t("settings.themeLockedHint")) + "</p>",
      isSupport ? '<span class="chip chip-support">' + icon("star", 11) + "<span>Support</span></span>" : '<span class="chip chip-muted">' + icon("shield", 11) + "<span>" + esc(t("settings.themeSupportOnly")) + "</span></span>"
    );
  }
  async function redeemCode(form) {
    const input = form.querySelector('input[name="code"]');
    const code = String((input && input.value) || "").trim();
    if (!code) {
      MC.toast(t("settings.redeemEmpty"), "warn");
      if (input) input.focus();
      return;
    }
    const btn = form.querySelector('button[type="submit"]');
    if (btn) btn.disabled = true;
    try {
      await api("/api/support/redeem", { method: "POST", body: { code: code }, timeout: 12000 });
      await MC.refreshUser();
      await MC.loadServerSettings();
      MC.toast(t("settings.redeemSuccess"), "success");
      renderPane();
    } catch (e) {
      MC.toast(e && e.status === 400 ? MC.errText(e) || t("settings.redeemFailed") : MC.errText(e), "error");
    } finally {
      if (btn) btn.disabled = false;
    }
  }

  /* ------------------------------------------------------------------ */
  /* Language pane                                                      */
  /* ------------------------------------------------------------------ */
  function paneLanguage() {
    const cur = state.settings.language || "zh-CN";
    return sectionCard(
      t("settings.langTitle"),
      "language",
      '<div class="opt-grid">' +
        consts.LANGUAGES.map((l) => {
          const on = l.id === cur;
          return (
            '<button class="opt-card' + (on ? " is-active" : "") + '" type="button" data-act="lang-apply" data-lang="' + esc(l.id) + '">' +
            '<span class="opt-radio">' + (on ? '<span></span>' : "") + "</span>" +
            '<span class="opt-main"><span class="opt-title">' + esc(l.native || l.label) + "</span>" +
            '<span class="opt-sub">' + esc(l.id) + "</span></span>" +
            "</button>"
          );
        }).join("") +
      "</div>" +
        '<p class="hint">' + esc(t("settings.langHint")) + "</p>",
      '<span class="card-sub">' + esc(t("settings.langSub")) + "</span>"
    );
  }

  /* ------------------------------------------------------------------ */
  /* Isolation pane                                                     */
  /* ------------------------------------------------------------------ */
  function paneIsolation() {
    const cur = state.settings.versionIsolation || "isolated";
    const opt = (id, titleKey, descKey) => {
      const on = cur === id;
      return (
        '<button class="opt-card opt-card-wide' + (on ? " is-active" : "") + '" type="button" data-act="iso-apply" data-iso="' + id + '">' +
        '<span class="opt-radio">' + (on ? "<span></span>" : "") + "</span>" +
        '<span class="opt-main"><span class="opt-title">' + esc(t(titleKey)) + "</span>" +
        '<span class="opt-sub">' + esc(t(descKey)) + "</span></span>" +
        "</button>"
      );
    };
    return sectionCard(
      t("settings.isoTitle"),
      "layers",
      '<div class="opt-grid opt-grid-col">' + opt("isolated", "settings.isoIsolated", "settings.isoIsolatedDesc") + opt("shared", "settings.isoShared", "settings.isoSharedDesc") + "</div>" +
        '<p class="hint">' + esc(t("settings.isoHint")) + "</p>",
      '<span class="card-sub">' + esc(t("settings.isoSub")) + "</span>"
    );
  }
  function applyIsolation(id) {
    if (state.settings.versionIsolation === id) return;
    MC.updateSettings({ versionIsolation: id });
    MC.toast(t("settings.isoSaved"), "success");
  }

  /* ------------------------------------------------------------------ */
  /* Download pane                                                      */
  /* ------------------------------------------------------------------ */
  function paneDownload() {
    const kb = Number(state.settings.downloadSpeedLimitKb) || 0;
    const unlimited = kb <= 0;
    const useMb = kb >= 1024 && kb % 1024 === 0;
    const value = unlimited ? "" : useMb ? kb / 1024 : kb;
    const unit = useMb ? "mb" : "kb";
    return sectionCard(
      t("settings.dlTitle"),
      "download",
      '<form data-form="download">' +
        '<label class="toggle-row"><span class="toggle-main"><span class="toggle-title">' + esc(t("settings.dlUnlimited")) + "</span>" +
        '<span class="toggle-sub">' + esc(t("settings.dlUnlimitedSub")) + "</span></span>" +
        '<input type="checkbox" class="switch" name="unlimited"' + (unlimited ? " checked" : "") + "></label>" +
        '<div class="form-grid">' +
        field(
          t("settings.dlLimit"),
          '<input class="input" name="value" type="number" min="1" step="1" inputmode="numeric" placeholder="' + esc(t("settings.dlLimitPh")) + '" value="' + esc(value) + '"' + (unlimited ? " disabled" : "") + ">"
        ) +
        field(
          t("settings.dlUnit"),
          '<select class="input select" name="unit"' + (unlimited ? " disabled" : "") + ">" +
            '<option value="kb"' + (unit === "kb" ? " selected" : "") + ">" + esc(t("settings.dlUnitKb")) + "</option>" +
            '<option value="mb"' + (unit === "mb" ? " selected" : "") + ">" + esc(t("settings.dlUnitMb")) + "</option>" +
          "</select>"
        ) +
        "</div>" +
        '<div class="form-actions"><button class="btn btn-primary" type="submit">' + icon("check", 15) + "<span>" + esc(t("common.save")) + "</span></button></div>" +
      "</form>" +
        '<p class="hint">' + esc(t("settings.dlHint")) + "</p>",
      '<span class="card-sub">' + esc(t("settings.dlSub")) + "</span>"
    );
  }
  function saveDownload(form) {
    const unlimited = !!(form.querySelector('input[name="unlimited"]') || {}).checked;
    if (unlimited) {
      MC.updateSettings({ downloadSpeedLimitKb: 0 });
      MC.toast(t("settings.dlSaved"), "success");
      renderPane();
      return;
    }
    const raw = String((form.querySelector('input[name="value"]') || {}).value || "").trim();
    const unit = String((form.querySelector('select[name="unit"]') || {}).value || "kb");
    const n = Number(raw);
    if (!raw || !isFinite(n) || n <= 0) {
      MC.toast(t("settings.dlInvalid"), "warn");
      return;
    }
    let kb = unit === "mb" ? Math.round(n * 1024) : Math.round(n);
    if (kb > 1000000) kb = 1000000;
    if (kb < 1) kb = 1;
    MC.updateSettings({ downloadSpeedLimitKb: kb });
    MC.toast(t("settings.dlSaved"), "success");
    renderPane();
  }

  /* ------------------------------------------------------------------ */
  /* Memory pane                                                        */
  /* ------------------------------------------------------------------ */
  function startMemTimer() {
    stopMemTimer();
    S.memTimer = setInterval(() => {
      if (!S.mounted || S.cat !== "memory") return;
      if (bridge.available()) MC.requestStatus();
    }, 2500);
  }
  function stopMemTimer() {
    if (S.memTimer) {
      clearInterval(S.memTimer);
      S.memTimer = null;
    }
  }
  function memBar(label, iconName, usedMb, totalMb, cls) {
    const used = Number(usedMb) || 0;
    const total = Number(totalMb) || 0;
    const pct = total > 0 ? Math.max(0, Math.min(100, Math.round((used / total) * 100))) : 0;
    return (
      '<div class="mem-row">' +
      '<span class="mem-row-head"><span class="mem-row-label">' + icon(iconName, 15) + "<span>" + esc(label) + "</span></span>" +
      '<span class="mem-row-value">' + esc(used ? Math.round(used) + " MB" : "—") + (total ? ' <em>/ ' + esc(Math.round(total)) + " MB</em>" : "") + "</span></span>" +
      '<span class="progress mem-progress"><span class="progress-bar ' + esc(cls || "") + '" style="width:' + (used ? Math.max(3, pct) : 0) + '%"></span></span>' +
      "</div>"
    );
  }
  function paneMemory() {
    const st = state.status || {};
    const s = state.settings;
    const total = Number(st.totalMemoryMb) || 0;
    const launcher = Number(st.launcherMemoryMb) || 0;
    const game = Number(st.gameMemoryMb) || 0;
    const gbVal = Number(s.memoryGb) || 4;
    let html =
      '<div class="mem-grid">' +
      memBar(t("settings.memSystem"), "cpu", launcher, total, "bar-accent") +
      memBar(t("settings.memLauncher"), "settings", launcher, total, "bar-teal") +
      memBar(t("settings.memGame"), "play", game, total, "bar-violet") +
      "</div>" +
      (bridge.available() && st.totalMemoryMb == null ? '<div class="info-banner">' + icon("info", 16) + "<span>" + esc(t("settings.memNoStatus")) + "</span></div>" : "") +
      (!bridge.available() ? '<div class="info-banner">' + icon("info", 16) + "<span>" + esc(t("settings.memNoBridge")) + "</span></div>" : "");
    html +=
      '<form class="set-mem-form" data-form="memory">' +
      '<div class="set-sub-title">' + esc(t("settings.memGameSet")) + "</div>" +
      '<p class="hint">' + esc(t("settings.memGameSetSub")) + "</p>" +
      '<div class="input-row mem-input-row">' +
      '<input class="input" name="value" type="number" step="0.1" min="0.1" max="100" value="' + esc(gbVal) + '" aria-label="' + esc(t("settings.memValue")) + '">' +
      '<select class="input select" name="unit" aria-label="' + esc(t("settings.memUnit")) + '">' +
      '<option value="gb" selected>' + esc(t("settings.memUnitGb")) + "</option>" +
      '<option value="mb">' + esc(t("settings.memUnitMb")) + "</option>" +
      '<option value="kb">' + esc(t("settings.memUnitKb")) + "</option>" +
      "</select>" +
      '<button class="btn btn-primary" type="submit">' + icon("check", 15) + "<span>" + esc(t("common.save")) + "</span></button>" +
      "</div>" +
      '<p class="hint">' + esc(t("settings.memNote")) + "</p>" +
      "</form>";
    return sectionCard(
      t("settings.memTitle"),
      "cpu",
      html,
      '<span class="card-sub">' + esc(t("settings.memSub")) + "</span>"
    );
  }
  function saveMemory(form) {
    const raw = String((form.querySelector('input[name="value"]') || {}).value || "").trim();
    const unit = String((form.querySelector('select[name="unit"]') || {}).value || "gb").toLowerCase();
    const n = Number(raw);
    const boom = () => MC.toast(t("settings.memBoom"), "error", 5000);
    if (!raw || !isFinite(n) || n <= 0) {
      boom();
      return;
    }
    if (unit === "kb") {
      boom();
      return;
    }
    const gb = unit === "mb" ? n / 1024 : n;
    if (!(gb >= 0.1 && gb <= 100)) {
      boom();
      return;
    }
    const rounded = Math.round(gb * 100) / 100;
    MC.updateSettings({ memoryGb: rounded });
    MC.toast(t("settings.memSaved", { gb: rounded }), "success");
    renderPane();
  }

  /* ------------------------------------------------------------------ */
  /* Terms pane                                                         */
  /* ------------------------------------------------------------------ */
  function paneTerms() {
    let html = sectionCard(
      t("settings.termsTitle"),
      "chat",
      toggleRow("showTerms", t("settings.termsShow"), t("settings.termsShowSub"), !!state.settings.showTerms),
      '<span class="card-sub">' + esc(t("settings.termsSub")) + "</span>"
    );
    if (!state.user) {
      html += sectionCard(
        t("settings.termsSubmitTitle"),
        "edit",
        '<div class="gate-inline"><span class="gate-inline-ic">' + icon("login", 28) + "</span>" +
          '<div class="gate-inline-main"><div class="gate-inline-title">' + esc(t("settings.termsLogin")) + "</div>" +
          '<div class="gate-inline-sub">' + esc(t("settings.termsLoginSub")) + "</div></div>" +
          '<button class="btn btn-primary" type="button" data-act="open-login">' + icon("login", 15) + "<span>" + esc(t("settings.loginNow")) + "</span></button></div>"
      );
      return html;
    }
    const len = [...String(S.sub.text || "")].length;
    html += sectionCard(
      t("settings.termsSubmitTitle"),
      "edit",
      '<p class="hint">' + esc(t("settings.termsSubmitSub")) + "</p>" +
        '<form data-form="term">' +
        '<div class="term-input-row">' +
        '<input class="input" name="text" maxlength="20" value="' + esc(S.sub.text || "") + '" placeholder="' + esc(t("settings.termsPlaceholder")) + '" data-input="term" autocomplete="off">' +
        '<span class="term-count" id="term-count">' + len + "/20</span>" +
        '<button class="btn btn-primary" type="submit"' + (len ? "" : " disabled") + ">" + icon("upload", 15) + "<span>" + esc(t("settings.termsSubmit")) + "</span></button>" +
        "</div>" +
        "</form>" +
        '<div class="info-banner">' + icon("info", 16) + "<span>" + esc(t("settings.termsRules")) + "</span></div>",
      '<span class="card-sub">' + esc(t("settings.termsSubmitSub")) + "</span>"
    );
    return html;
  }
  async function submitTerm(form) {
    const input = form.querySelector('input[name="text"]');
    const text = String((input && input.value) || "").trim();
    if (!text) {
      MC.toast(t("settings.termsEmpty"), "warn");
      return;
    }
    if ([...text].length > 20) {
      MC.toast(t("settings.termsTooLong"), "warn");
      return;
    }
    const btn = form.querySelector('button[type="submit"]');
    if (btn) btn.disabled = true;
    try {
      await api("/api/terms/submissions", { method: "POST", body: { text: text }, timeout: 12000 });
      S.sub.text = "";
      MC.toast(t("settings.termsSubmitted"), "success");
      renderPane();
    } catch (e) {
      if (e && e.status === 429) {
        let wait = "";
        const sec = e.data && (e.data.retryAfterSeconds || e.data.retryAfter);
        if (sec != null) wait = " " + t("settings.termsWait", { seconds: sec });
        MC.toast((MC.serverMsg(e, "") || t("err.rateLimited")) + wait, "warn", 6000);
      } else {
        MC.toast(MC.errText(e), "error");
      }
    } finally {
      if (btn) btn.disabled = false;
    }
  }

  /* ------------------------------------------------------------------ */
  /* About pane                                                         */
  /* ------------------------------------------------------------------ */
  function paneAbout() {
    return sectionCard(
      t("settings.aboutTitle"),
      "info",
      '<div class="about-teaser">' +
        '<span class="about-teaser-ic">M</span>' +
        '<span class="about-teaser-main"><span class="about-teaser-name">MChub ' + esc(consts.APP_VERSION) + "</span>" +
        '<span class="about-teaser-sub">' + esc(t("settings.aboutSub")) + "</span></span>" +
        '<button class="btn btn-primary" type="button" data-act="go-about">' + icon("external", 15) + "<span>" + esc(t("settings.aboutOpen")) + "</span></button>" +
        "</div>",
      ""
    );
  }

  function paneFor(cat) {
    switch (cat) {
      case "account":
        return paneAccount();
      case "java":
        return paneJava();
      case "widgets":
        return paneWidgets();
      case "friends":
        return paneFriends();
      case "news":
        return paneNews();
      case "score":
        return paneScore();
      case "theme":
        return paneTheme();
      case "language":
        return paneLanguage();
      case "isolation":
        return paneIsolation();
      case "download":
        return paneDownload();
      case "memory":
        return paneMemory();
      case "terms":
        return paneTerms();
      case "about":
        return paneAbout();
      default:
        return paneAccount();
    }
  }

  /* ------------------------------------------------------------------ */
  /* Events                                                             */
  /* ------------------------------------------------------------------ */
  async function onAct(act, btn) {
    switch (act) {
      case "goto-language":
        setCat("language");
        break;
      case "open-login":
        MC.openLogin();
        break;
      case "refresh-me": {
        const ok = await MC.refreshUser();
        MC.toast(ok ? t("settings.accountRefreshed") : t("settings.accountRefreshFailed"), ok ? "success" : "warn");
        renderPane();
        break;
      }
      case "logout":
        await MC.logout();
        renderPane();
        break;
      case "avatar-pick": {
        const inp = document.getElementById("set-avatar-file");
        if (inp) inp.click();
        break;
      }
      case "bg-apply":
        if (btn.dataset.bg && state.settings.backgroundId !== btn.dataset.bg) {
          MC.updateSettings({ backgroundId: btn.dataset.bg });
          renderPane();
        }
        break;
      case "account-switch":
        switchAccount(btn.dataset.email);
        break;
      case "account-remove": {
        const email = btn.dataset.email;
        const isCur = state.user && state.user.email && state.user.email.toLowerCase() === String(email).toLowerCase();
        if (isCur) await MC.logout(false);
        MC.accounts.remove(email);
        MC.toast(t("settings.accountRemoved"), "success");
        renderPane();
        break;
      }
      case "java-refresh":
        MC.java.refresh();
        break;
      case "java-add":
        MC.java.addLocal();
        break;
      case "java-download":
        MC.java.download(Number(btn.dataset.major) || 21);
        break;
      case "java-default":
        if (btn.dataset.path) MC.java.setDefault(btn.dataset.path);
        break;
      case "java-clear":
        MC.java.setDefault("");
        break;
      case "widget-add":
        if (btn.dataset.type && MC.widgets.add(btn.dataset.type)) {
          MC.toast(t("settings.widgetsAdded"), "success");
          renderPane();
        }
        break;
      case "widget-remove":
        if (btn.dataset.type && MC.widgets.remove(btn.dataset.type)) {
          MC.toast(t("settings.widgetsRemoved"), "info");
          renderPane();
        }
        break;
      case "widgets-reset":
        MC.dialog({
          title: esc(t("settings.widgetsReset")),
          body: "<p>" + esc(t("settings.widgetsResetBody")) + "</p>",
          actions: [
            { label: t("common.cancel"), variant: "ghost" },
            {
              label: t("common.reset"),
              variant: "primary",
              onClick: ({ close }) => {
                MC.widgets.reset();
                MC.toast(t("settings.widgetsResetDone"), "success");
                close();
                renderPane();
              },
            },
          ],
        });
        break;
      case "friends-refresh":
        loadFriends();
        break;
      case "friends-bulk-toggle":
        S.friends.selMode = !S.friends.selMode;
        if (!S.friends.selMode) S.friends.sel = {};
        renderPane();
        break;
      case "friends-bulk-del":
        bulkDeleteFriends();
        break;
      case "friend-tag": {
        const f = S.friends.list.find((x) => x.id === btn.dataset.id);
        if (f) openTagDialog(f);
        break;
      }
      case "friend-del": {
        const f = S.friends.list.find((x) => x.id === btn.dataset.id);
        if (f) deleteFriend(f);
        break;
      }
      case "req-accept":
        acceptRequest(btn.dataset.id);
        break;
      case "req-ignore":
        ignoreRequest(btn.dataset.id);
        break;
      case "score-refresh":
        loadScore();
        break;
      case "theme-apply": {
        const id = btn.dataset.theme;
        if (!id) break;
        if (state.settings.themeColor === id) break;
        const u = state.user;
        if (u && !u.isSupport && !MC.isThemeFree(id)) {
          MC.toast(t("settings.supportOnly"), "warn");
          break;
        }
        if (await putRestricted({ themeColor: id })) {
          MC.toast(t("settings.themeApplied"), "success");
          renderPane();
        }
        break;
      }
      case "lang-apply": {
        const id = btn.dataset.lang;
        if (id && id !== state.settings.language) MC.updateSettings({ language: id });
        break;
      }
      case "iso-apply":
        if (btn.dataset.iso) applyIsolation(btn.dataset.iso);
        break;
      case "go-about":
        MC.go("about");
        break;
      default:
        break;
    }
  }
  function onClick(e) {
    const cat = e.target.closest("[data-cat]");
    if (cat && S.root && S.root.contains(cat)) {
      setCat(cat.dataset.cat);
      return;
    }
    const btn = e.target.closest("[data-act]");
    if (!btn || !S.root || !S.root.contains(btn)) return;
    onAct(btn.dataset.act, btn);
  }
  function onChange(e) {
    const target = e.target;
    if (!target || !target.dataset) return;
    const check = target.dataset.check;
    if (check === "newsEmail") {
      MC.updateSettings({ newsEmail: !!target.checked });
    } else if (check === "showTerms") {
      MC.updateSettings({ showTerms: !!target.checked });
    } else if (check === "javaAuto") {
      setJavaAuto(!!target.checked);
    } else if (check === "account-auto") {
      const email = target.dataset.email;
      if (target.checked) MC.accounts.setAutoLogin(email);
      else {
        const acc = MC.accounts.find(email);
        if (acc) MC.accounts.upsert({ email: email, autoLogin: false });
      }
      MC.toast(t("settings.autoLoginSaved"), "success");
      renderPane();
    } else if (check === "friend-sel") {
      S.friends.sel[target.dataset.id] = !!target.checked;
      const row = target.closest(".friend-mgr-row");
      if (row) row.classList.toggle("is-selected", !!target.checked);
      const bulk = S.root && S.root.querySelector('[data-act="friends-bulk-del"]');
      const selCount = Object.keys(S.friends.sel).filter((k) => S.friends.sel[k]).length;
      if (bulk) {
        bulk.disabled = !selCount;
        bulk.innerHTML = icon("trash", 14) + "<span>" + esc(t("settings.friendBulkDelete", { count: selCount })) + "</span>";
      }
    } else if (check === "avatar-file") {
      onAvatarFile(target);
    } else if (check === "dl-unlimited") {
      /* handled by submit */
    }
  }
  function onInput(e) {
    const target = e.target;
    if (!target || target.dataset.input !== "term") return;
    S.sub.text = String(target.value || "");
    const len = [...S.sub.text].length;
    const counter = document.getElementById("term-count");
    if (counter) counter.textContent = len + "/20";
    const btn = target.closest("form") && target.closest("form").querySelector('button[type="submit"]');
    if (btn) btn.disabled = !len;
  }
  function onSubmit(e) {
    const form = e.target.closest("form[data-form]");
    if (!form) return;
    e.preventDefault();
    const kind = form.dataset.form;
    if (kind === "sig") saveSignature(form);
    else if (kind === "email") saveEmail(form);
    else if (kind === "pwd") savePassword(form);
    else if (kind === "redeem") redeemCode(form);
    else if (kind === "download") saveDownload(form);
    else if (kind === "memory") saveMemory(form);
    else if (kind === "term") submitTerm(form);
  }
  function onFormChange(e) {
    const form = e.target.closest && e.target.closest("form[data-form]");
    if (!form) return;
    if (form.dataset.form !== "download") return;
    const unlimited = !!(form.querySelector('input[name="unlimited"]') || {}).checked;
    const value = form.querySelector('input[name="value"]');
    const unit = form.querySelector('select[name="unit"]');
    if (value) {
      value.disabled = unlimited;
      if (unlimited) value.value = "";
    }
    if (unit) unit.disabled = unlimited;
  }

  /* ------------------------------------------------------------------ */
  /* Mount                                                              */
  /* ------------------------------------------------------------------ */
  function mount(host) {
    S.root = host;
    S.mounted = true;
    S.sub.text = "";
    const params = (state.route && state.route.params) || {};
    S.cat = CATS.some((c) => c.id === params.cat) ? params.cat : "account";
    renderAll();
    host.addEventListener("click", onClick);
    host.addEventListener("change", onChange);
    host.addEventListener("input", onInput);
    host.addEventListener("submit", onSubmit);
    host.addEventListener("change", onFormChange);
    S.unsubs.push(
      MC.bus.on("auth", () => {
        if (!S.mounted) return;
        renderAll();
      })
    );
    S.unsubs.push(
      MC.bus.on("avatar", () => {
        if (!S.mounted) return;
        renderPane();
      })
    );
    S.unsubs.push(
      MC.bus.on("settings", () => {
        if (!S.mounted) return;
        renderPane();
      })
    );
    S.unsubs.push(
      MC.bus.on("java", () => {
        if (!S.mounted || S.cat !== "java") return;
        renderPane();
      })
    );
    S.unsubs.push(
      MC.bus.on("status", () => {
        if (!S.mounted || S.cat !== "memory") return;
        renderPane();
      })
    );
    S.unsubs.push(
      MC.bus.on("widgets", () => {
        if (!S.mounted || S.cat !== "widgets") return;
        renderPane();
      })
    );
    onEnterCat();
    return {
      cleanup() {
        S.mounted = false;
        stopMemTimer();
        host.removeEventListener("click", onClick);
        host.removeEventListener("change", onChange);
        host.removeEventListener("input", onInput);
        host.removeEventListener("submit", onSubmit);
        host.removeEventListener("change", onFormChange);
        S.unsubs.splice(0).forEach((fn) => fn());
        S.root = null;
      },
    };
  }

  MC.pages = MC.pages || {};
  MC.pages["settings"] = { titleKey: "nav.settings", mount: mount };
})();
