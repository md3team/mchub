/* MChub core: state, storage, api, desktop bridge, settings, icons, helpers. */
(function () {
  "use strict";
  const MC = (window.MC = window.MC || {});
  const t = (MC.t = function (key, vars) {
    return window.t ? window.t(key, vars) : key;
  });

  /* ------------------------------------------------------------------ */
  /* DOM helpers                                                        */
  /* ------------------------------------------------------------------ */
  function $(sel, root) {
    return (root || document).querySelector(sel);
  }
  function $$(sel, root) {
    return Array.from((root || document).querySelectorAll(sel));
  }
  function append(node, children) {
    if (children == null || children === false || children === true) return;
    if (Array.isArray(children)) {
      for (const c of children) append(node, c);
      return;
    }
    node.appendChild(children instanceof Node ? children : document.createTextNode(String(children)));
  }
  function el(tag, attrs, children) {
    const node = document.createElement(tag);
    if (attrs) {
      for (const k in attrs) {
        const v = attrs[k];
        if (v == null || v === false) continue;
        if (k === "class") node.className = v;
        else if (k === "text") node.textContent = v;
        else if (k === "html") node.innerHTML = v;
        else if (k === "style" && typeof v === "object") Object.assign(node.style, v);
        else if (k === "dataset" && typeof v === "object") Object.assign(node.dataset, v);
        else if (k.startsWith("on") && typeof v === "function") node.addEventListener(k.slice(2), v);
        else if (v === true) node.setAttribute(k, "");
        else node.setAttribute(k, v);
      }
    }
    append(node, children);
    return node;
  }
  function esc(v) {
    return String(v == null ? "" : v).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  }
  function safeUrl(u) {
    if (!u) return "";
    const s = String(u).trim();
    if (/^https?:\/\//i.test(s) || /^\/[^/\\]/.test(s) || /^data:image\//i.test(s)) return s;
    return "";
  }
  function hashHue(text) {
    let h = 0;
    const s = String(text || "?");
    for (let i = 0; i < s.length; i++) h = (h * 31 + s.charCodeAt(i)) % 360;
    return h;
  }
  function clamp(n, lo, hi) {
    n = Number(n);
    if (!isFinite(n)) return lo;
    return Math.min(hi, Math.max(lo, n));
  }

  /* ------------------------------------------------------------------ */
  /* localStorage helpers                                               */
  /* ------------------------------------------------------------------ */
  const ls = {
    getRaw(key, fallback) {
      try {
        const raw = localStorage.getItem(key);
        return raw == null ? (fallback === undefined ? "" : fallback) : raw;
      } catch (e) {
        return fallback === undefined ? "" : fallback;
      }
    },
    setRaw(key, value) {
      try {
        localStorage.setItem(key, value == null ? "" : String(value));
      } catch (e) {
        /* storage disabled */
      }
    },
    removeRaw(key) {
      try {
        localStorage.removeItem(key);
      } catch (e) {
        /* ignore */
      }
    },
    get(key, fallback) {
      try {
        const raw = localStorage.getItem(key);
        if (raw == null) return fallback;
        return JSON.parse(raw);
      } catch (e) {
        return fallback;
      }
    },
    set(key, value) {
      try {
        localStorage.setItem(key, JSON.stringify(value));
      } catch (e) {
        /* ignore */
      }
    },
    remove(key) {
      try {
        localStorage.removeItem(key);
      } catch (e) {
        /* ignore */
      }
    },
  };

  /* ------------------------------------------------------------------ */
  /* Event bus                                                          */
  /* ------------------------------------------------------------------ */
  const bus = {
    map: {},
    on(evt, fn) {
      (this.map[evt] = this.map[evt] || []).push(fn);
      return () => this.off(evt, fn);
    },
    off(evt, fn) {
      const arr = this.map[evt];
      if (!arr) return;
      const i = arr.indexOf(fn);
      if (i >= 0) arr.splice(i, 1);
    },
    emit(evt, data) {
      const arr = this.map[evt];
      if (!arr) return;
      for (const fn of arr.slice()) {
        try {
          fn(data);
        } catch (e) {
          console.error("[bus:" + evt + "]", e);
        }
      }
    },
  };

  /* ------------------------------------------------------------------ */
  /* Constants                                                          */
  /* ------------------------------------------------------------------ */
  const APP_VERSION = "v9.1.2";
  const SETTINGS_KEY = "mchub.settings.v1";
  const ACCOUNTS_KEY = "mchub.accounts.v1";
  const DEFAULT_SETTINGS = {
    language: "zh-CN",
    themeColor: "bluewhite",
    backgroundId: "default",
    showTerms: true,
    newsEmail: false,
    versionIsolation: "isolated",
    downloadSpeedLimitKb: 0,
    memoryGb: 4,
    signature: "",
  };
  const LANGUAGES = [
    { id: "zh-CN", label: "简体中文", native: "简体中文" },
    { id: "en-GB", label: "English (UK)", native: "English (UK)" },
    { id: "en-US", label: "English (US)", native: "English (US)" },
    { id: "ru", label: "Русский", native: "Русский" },
    { id: "fr", label: "Français", native: "Français" },
  ];
  const THEMES = [
    { id: "bluewhite", nameKey: "theme.bluewhite", a: "#2563eb", b: "#60a5fa" },
    { id: "cyan", nameKey: "theme.cyan", a: "#0891b2", b: "#22d3ee" },
    { id: "cyan-purple", nameKey: "theme.cyanPurple", a: "#0891b2", b: "#8b5cf6" },
    { id: "blue-purple", nameKey: "theme.bluePurple", a: "#3b82f6", b: "#8b5cf6" },
    { id: "yellow-red", nameKey: "theme.yellowRed", a: "#ca8a04", b: "#f43f5e" },
    { id: "yellow-blue", nameKey: "theme.yellowBlue", a: "#ca8a04", b: "#2563eb" },
    { id: "cyan-red", nameKey: "theme.cyanRed", a: "#0891b2", b: "#e11d48" },
    { id: "pink-red", nameKey: "theme.pinkRed", a: "#db2777", b: "#e11d48" },
    { id: "pink-blue", nameKey: "theme.pinkBlue", a: "#db2777", b: "#2563eb" },
    { id: "pink-orange", nameKey: "theme.pinkOrange", a: "#db2777", b: "#ea580c" },
    { id: "pink-purple", nameKey: "theme.pinkPurple", a: "#7c3aed", b: "#db2777" },
    { id: "pink-white", nameKey: "theme.pinkWhite", a: "#db2777", b: "#f472b6" },
  ];
  const FREE_THEMES = ["bluewhite", "cyan", "cyan-purple", "blue-purple"];
  function isThemeFree(id) {
    return FREE_THEMES.indexOf(id) >= 0;
  }
  const BACKGROUNDS = [
    { id: "default", nameKey: "bg.default" },
    { id: "aurora", nameKey: "bg.aurora" },
    { id: "nebula", nameKey: "bg.nebula" },
    { id: "sunset", nameKey: "bg.sunset" },
    { id: "forest", nameKey: "bg.forest" },
    { id: "ocean", nameKey: "bg.ocean" },
  ];
  const SETTING_BOOLEANS = ["showTerms", "newsEmail"];
  const SETTING_STRINGS = ["language", "themeColor", "backgroundId", "versionIsolation", "signature"];
  const SETTING_NUMBERS = ["downloadSpeedLimitKb", "memoryGb"];
  function normalizeSetting(key, value) {
    if (SETTING_BOOLEANS.includes(key)) return !!value;
    if (SETTING_NUMBERS.includes(key)) {
      const n = Number(value);
      if (!isFinite(n)) return DEFAULT_SETTINGS[key];
      if (key === "memoryGb") return clamp(n, 0.1, 100);
      return Math.max(0, Math.round(n));
    }
    if (key === "language") return LANGUAGES.some((l) => l.id === value) ? value : "zh-CN";
    if (key === "backgroundId") return BACKGROUNDS.some((b) => b.id === value) ? value : "default";
    if (key === "versionIsolation") return value === "shared" ? "shared" : "isolated";
    if (key === "themeColor") {
      if (THEMES.some((x) => x.id === value)) return value;
      if (typeof value === "string" && /^#[0-9a-f]{6}$/i.test(value)) return value.toLowerCase();
      return "bluewhite";
    }
    if (key === "signature") return typeof value === "string" ? String(value).slice(0, 200) : "";
    return value;
  }

  /* ------------------------------------------------------------------ */
  /* State                                                              */
  /* ------------------------------------------------------------------ */
  const savedAccount = ls.get("mchub.mcaccount.v1", null);
  const state = (MC.state = {
    booted: false,
    user: null,
    base: "",
    accounts: [],
    settings: Object.assign({}, DEFAULT_SETTINGS),
    mcAccount: savedAccount && typeof savedAccount === "object" ? { type: "offline", username: String(savedAccount.username || "") } : { type: "offline", username: "" },
    mcAccountSaved: !!savedAccount,
    status: null,
    versions: { installed: [], loaded: false, loading: false, error: "", promise: null },
    selectedVersionId: "",
    install: { busy: false, confirmed: false, versionId: null, target: "", fraction: 0, phase: "", message: "", startedAt: 0, rate: 0, eta: null, cancelling: false, done: null, error: null },
    loader: { busy: false, versionId: null, loader: null, fraction: 0, message: "", phase: "", done: null, error: null },
    game: { running: false, starting: false, versionId: null, pid: null, message: "", log: "", stopping: false },
    java: { loaded: false, loading: false, list: [], override: null, error: "", downloading: null },
    download: null,
    modpack: { busy: false, fraction: 0, message: "", result: null },
    zip: { busy: null, result: null },
    autoDownloadJava: ls.get("mchub.javaAuto", null),
    route: { page: "start", route: "start", params: {} },
    bootError: "",
    booting: false,
  });

  /* ------------------------------------------------------------------ */
  /* Accounts (multi-account remember / auto login)                     */
  /* ------------------------------------------------------------------ */
  const accounts = {
    list() {
      const raw = ls.get(ACCOUNTS_KEY, []);
      if (!Array.isArray(raw)) return [];
      return raw
        .filter((a) => a && typeof a === "object" && a.email)
        .map((a) => ({
          email: String(a.email),
          token: String(a.token || ""),
          refreshToken: String(a.refreshToken || ""),
          nickname: String(a.nickname || ""),
          remember: !!a.remember,
          autoLogin: !!a.autoLogin,
          updatedAt: Number(a.updatedAt) || 0,
        }));
    },
    save(list) {
      ls.set(ACCOUNTS_KEY, list);
      state.accounts = list;
      bus.emit("accounts");
    },
    upsert(entry) {
      const list = accounts.list();
      const idx = list.findIndex((a) => a.email.toLowerCase() === String(entry.email || "").toLowerCase());
      const next = Object.assign({}, idx >= 0 ? list[idx] : {}, entry, { updatedAt: Date.now() });
      next.email = String(entry.email || next.email);
      if (idx >= 0) list[idx] = next;
      else list.push(next);
      accounts.save(list);
      return next;
    },
    remove(email) {
      const low = String(email || "").toLowerCase();
      accounts.save(accounts.list().filter((a) => a.email.toLowerCase() !== low));
    },
    find(email) {
      const low = String(email || "").toLowerCase();
      return accounts.list().find((a) => a.email.toLowerCase() === low) || null;
    },
    setAutoLogin(email) {
      const low = String(email || "").toLowerCase();
      accounts.save(
        accounts.list().map((a) => {
          a.autoLogin = a.email.toLowerCase() === low;
          if (a.autoLogin) a.remember = true;
          return a;
        })
      );
    },
  };

  /* ------------------------------------------------------------------ */
  /* Toast / dialog                                                     */
  /* ------------------------------------------------------------------ */
  function toast(message, type, duration) {
    const root = $("#toasts");
    if (!root) return;
    const node = el("div", { class: "toast toast-" + (type || "info"), role: "status" }, [
      el("span", { class: "toast-icon", html: icon(type === "success" ? "check" : type === "error" ? "alert" : type === "warn" ? "alert" : "info", 16) }),
      el("span", { class: "toast-text", text: String(message || "") }),
    ]);
    root.appendChild(node);
    while (root.children.length > 5) root.firstChild.remove();
    requestAnimationFrame(() => node.classList.add("show"));
    const ms = duration || (type === "error" ? 5200 : 3400);
    setTimeout(() => {
      node.classList.remove("show");
      setTimeout(() => node.remove(), 280);
    }, ms);
  }

  function dialog(opts) {
    opts = opts || {};
    const root = $("#modal-root");
    if (!root) return { close() {}, el: null };
    const title = opts.title || "";
    const body = opts.body || "";
    const actions = opts.actions || [];
    const wrap = el("div", { class: "modal-backdrop" + (opts.className ? " " + opts.className : "") });
    const box = el("div", { class: "modal" + (opts.wide ? " modal-wide" : ""), role: "dialog", "aria-modal": "true" }, [
      el("div", { class: "modal-head" }, [
        el("div", { class: "modal-title", html: title }),
        el("button", { class: "icon-btn modal-close", type: "button", "aria-label": t("common.close"), html: icon("x", 16) }),
      ]),
      el("div", { class: "modal-body", html: body }),
    ]);
    const footer = el("div", { class: "modal-foot" });
    wrap.appendChild(box);
    wrap.appendChild(footer);
    let closed = false;
    const prevFocus = document.activeElement;
    function close(result) {
      if (closed) return;
      closed = true;
      wrap.classList.remove("show");
      document.removeEventListener("keydown", onKey);
      setTimeout(() => wrap.remove(), 180);
      if (prevFocus && prevFocus.focus && document.body.contains(prevFocus)) prevFocus.focus();
      if (typeof opts.onClose === "function") opts.onClose(result);
    }
    function onKey(e) {
      if (e.key === "Escape" && opts.dismissible !== false) {
        e.preventDefault();
        close("cancel");
      }
    }
    document.addEventListener("keydown", onKey);
    for (const a of actions) {
      const btn = el("button", { class: "btn" + (a.variant ? " btn-" + a.variant : ""), type: "button", text: a.label });
      btn.addEventListener("click", async () => {
        if (typeof a.onClick === "function") {
          const r = await a.onClick({ box, close, setBusy });
          if (r === false) return;
        }
        if (a.close !== false) close(a.value);
      });
      footer.appendChild(btn);
      if (a.autofocus) setTimeout(() => btn.focus(), 60);
    }
    function setBusy(flag) {
      $$("button", footer).forEach((b) => (b.disabled = !!flag));
    }
    $(".modal-close", box).addEventListener("click", () => {
      if (opts.dismissible !== false) close("cancel");
    });
    wrap.addEventListener("mousedown", (e) => {
      if (e.target === wrap && opts.dismissible !== false) close("cancel");
    });
    root.appendChild(wrap);
    requestAnimationFrame(() => wrap.classList.add("show"));
    setTimeout(() => {
      const focusEl = box.querySelector("[autofocus], input, textarea, select");
      if (focusEl) focusEl.focus();
      else if (actions[0] && footer.firstChild) footer.firstChild.focus();
    }, 80);
    if (typeof opts.onMount === "function") opts.onMount({ box, footer, close, setBusy });
    return { close, el: box };
  }

  /* ------------------------------------------------------------------ */
  /* Icons (inline SVG, stroke = currentColor)                          */
  /* ------------------------------------------------------------------ */
  const ICONS = {
    play: '<polygon points="7 4 20 12 7 20 7 4"/>',
    download: '<path d="M12 3v12"/><path d="m7 11 5 5 5-5"/><path d="M5 21h14"/>',
    layers: '<path d="m12 3 9 5-9 5-9-5 9-5Z"/><path d="m3 13 9 5 9-5"/>',
    sparkles: '<path d="m12 3 1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8L12 3Z"/><path d="M19 15l.9 2.1L22 18l-2.1.9L19 21l-.9-2.1L16 18l2.1-.9L19 15Z"/>',
    package: '<path d="M21 8 12 3 3 8v8l9 5 9-5V8Z"/><path d="m3 8 9 5 9-5"/><path d="M12 13v8"/>',
    cube: '<path d="M21 8 12 3 3 8v8l9 5 9-5V8Z"/><path d="m3 8 9 5 9-5"/><path d="M12 13v8"/>',
    puzzle: '<path d="M4 7h4V4a1 1 0 0 1 2 0v3h4v4h3a1 1 0 0 1 0 2h-3v4H4v-4h3a1 1 0 0 0 0-2H4V7Z"/>',
    users: '<path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/>',
    user: '<circle cx="12" cy="8" r="4"/><path d="M4 21a8 8 0 0 1 16 0"/>',
    mail: '<rect x="3" y="5" width="18" height="14" rx="2"/><path d="m3 7 9 6 9-6"/>',
    chat: '<path d="M21 15a2 2 0 0 1-2 2H8l-5 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v10Z"/>',
    forum: '<path d="M21 15a2 2 0 0 1-2 2H8l-5 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v10Z"/><path d="M8 9h8"/><path d="M8 13h5"/>',
    heart: '<path d="M20.8 5.6a5 5 0 0 0-7.1 0L12 7.3l-1.7-1.7a5 5 0 0 0-7.1 7.1L12 21l8.8-8.3a5 5 0 0 0 0-7.1Z"/>',
    settings: '<circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.9l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.9-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.2a1.7 1.7 0 0 0-1-1.5 1.7 1.7 0 0 0-1.9.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.9 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.2a1.7 1.7 0 0 0 1.5-1 1.7 1.7 0 0 0-.3-1.9l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.9.3h.1a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.2a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.9-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.9v.1a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.2a1.7 1.7 0 0 0-1.5 1Z"/>',
    info: '<circle cx="12" cy="12" r="9"/><path d="M12 16v-4"/><path d="M12 8h.01"/>',
    alert: '<path d="M12 3 2 21h20L12 3Z"/><path d="M12 10v5"/><path d="M12 18h.01"/>',
    palette: '<circle cx="12" cy="12" r="9"/><circle cx="8.5" cy="10" r="1"/><circle cx="12" cy="7.5" r="1"/><circle cx="15.5" cy="10" r="1"/><path d="M12 21c-1.7 0-2.5-1-2.5-2s1-2 2.5-2c2 0 3-1 3-2.5"/>',
    language: '<path d="M4 5h9"/><path d="M8.5 3v2"/><path d="M5 5c.5 4 3 7 6 8"/><path d="M11 5c-.5 3-2.5 6-6 8"/><path d="m13 20 4-9 4 9"/><path d="M14.5 17h5"/>',
    chip: '<rect x="6" y="6" width="12" height="12" rx="2"/><path d="M9 3v3M15 3v3M9 18v3M15 18v3M3 9h3M3 15h3M18 9h3M18 15h3"/>',
    shield: '<path d="M12 3 4 6v6c0 5 3.4 8 8 9 4.6-1 8-4 8-9V6l-8-3Z"/>',
    tag: '<path d="M20.6 13.4 12 22 2 12V2h10l8.6 8.6a2 2 0 0 1 0 2.8Z"/><circle cx="7.5" cy="7.5" r="1.5"/>',
    news: '<path d="M4 5h13v14H5a2 2 0 0 1-2-2V5Z"/><path d="M17 8h2a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2h-2"/><path d="M7 9h7M7 13h7M7 17h4"/>',
    server: '<rect x="3" y="4" width="18" height="7" rx="2"/><rect x="3" y="13" width="18" height="7" rx="2"/><path d="M7 7.5h.01M7 16.5h.01"/>',
    folder: '<path d="M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7Z"/>',
    check: '<path d="m5 12 5 5L20 7"/>',
    x: '<path d="M6 6l12 12M18 6 6 18"/>',
    plus: '<path d="M12 5v14M5 12h14"/>',
    refresh: '<path d="M21 12a9 9 0 1 1-2.6-6.4"/><path d="M21 3v6h-6"/>',
    trash: '<path d="M4 7h16"/><path d="M9 7V4h6v3"/><path d="M6 7l1 13h10l1-13"/><path d="M10 11v6M14 11v6"/>',
    edit: '<path d="M12 20h9"/><path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L8 18l-4 1 1-4L16.5 3.5Z"/>',
    star: '<path d="m12 3 2.7 5.6 6.1.9-4.4 4.3 1 6.1L12 17l-5.4 2.9 1-6.1L3.2 9.5l6.1-.9L12 3Z"/>',
    search: '<circle cx="11" cy="11" r="7"/><path d="m20 20-3.5-3.5"/>',
    chevronDown: '<path d="m6 9 6 6 6-6"/>',
    chevronRight: '<path d="m9 6 6 6-6 6"/>',
    chevronLeft: '<path d="m15 6-6 6 6 6"/>',
    chevronUp: '<path d="m6 15 6-6 6 6"/>',
    copy: '<rect x="9" y="9" width="12" height="12" rx="2"/><path d="M5 15V5a2 2 0 0 1 2-2h10"/>',
    external: '<path d="M14 4h6v6"/><path d="M20 4 10 14"/><path d="M20 14v5a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2h5"/>',
    upload: '<path d="M12 21V9"/><path d="m7 13 5-5 5 5"/><path d="M5 3h14"/>',
    clock: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
    calendar: '<rect x="3" y="5" width="18" height="16" rx="2"/><path d="M8 3v4M16 3v4M3 10h18"/>',
    bookmark: '<path d="M6 3h12v18l-6-4-6 4V3Z"/>',
    image: '<rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="8.5" cy="9.5" r="1.5"/><path d="m21 16-5-5L5 20"/>',
    sun: '<circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"/>',
    logout: '<path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/><path d="m16 17 5-5-5-5"/><path d="M21 12H9"/>',
    login: '<path d="M15 3h4a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-4"/><path d="m10 17 5-5-5-5"/><path d="M15 12H3"/>',
    stop: '<rect x="6" y="6" width="12" height="12" rx="2"/>',
    minimize: '<path d="M5 12h14"/>',
    maximize: '<rect x="5" y="5" width="14" height="14" rx="1.5"/>',
    eye: '<path d="M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12Z"/><circle cx="12" cy="12" r="3"/>',
    gift: '<rect x="3" y="8" width="18" height="4" rx="1"/><path d="M5 12v8a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1v-8"/><path d="M12 8v13"/><path d="M12 8c-1-3-6-3-6 0 0 1.5 2 2 6 0Z"/><path d="M12 8c1-3 6-3 6 0 0 1.5-2 2-6 0Z"/>',
    grip: '<circle cx="9" cy="6" r="1"/><circle cx="15" cy="6" r="1"/><circle cx="9" cy="12" r="1"/><circle cx="15" cy="12" r="1"/><circle cx="9" cy="18" r="1"/><circle cx="15" cy="18" r="1"/>',
    arrowUp: '<path d="M12 19V5"/><path d="m5 12 7-7 7 7"/>',
    shuffle: '<path d="M16 3h5v5"/><path d="M4 20 21 3"/><path d="M21 16v5h-5"/><path d="m15 15 6 6"/><path d="m4 4 5 5"/>',
    cpu: '<rect x="5" y="5" width="14" height="14" rx="2"/><path d="M9 9h6v6H9z"/>',
    key: '<circle cx="7.5" cy="15.5" r="3.5"/><path d="m10 13 8-8"/><path d="m15 8 3 3"/><path d="m18 5 2 2"/>',
    box: '<path d="M21 8 12 3 3 8v8l9 5 9-5V8Z"/><path d="m3 8 9 5 9-5"/><path d="M12 13v8"/>',
  };
  function icon(name, size) {
    const s = size || 18;
    const body = ICONS[name] || ICONS.info;
    return '<svg class="icon" width="' + s + '" height="' + s + '" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' + body + "</svg>";
  }

  function avatarHtml(name, opts) {
    opts = opts || {};
    const display = String(name || "?").trim() || "?";
    const letter = display.slice(0, 1).toUpperCase();
    const url = safeUrl(opts.url);
    const size = opts.size || 36;
    const hue = hashHue(display);
    const cls = "avatar" + (opts.cls ? " " + opts.cls : "");
    const dim = 'style="width:' + size + "px;height:" + size + "px;font-size:" + Math.round(size * 0.42) + 'px"';
    if (url) {
      return (
        '<span class="' + cls + '" ' + dim + ">" +
        '<img src="' + esc(url) + '" alt="" loading="lazy" onerror="this.remove();this.parentNode.classList.add(\'avatar-fallback\');this.parentNode.style.setProperty(\'--av-h\',' + hue + ');this.parentNode.insertAdjacentHTML(\'beforeend\',\'<span>' + esc(letter) + "</span>')" + ">" +
        "</span>"
      );
    }
    return '<span class="' + cls + '" ' + dim + ' style="--av-h:' + hue + '"><span>' + esc(letter) + "</span></span>";
  }

  /* ------------------------------------------------------------------ */
  /* Format helpers                                                     */
  /* ------------------------------------------------------------------ */
  function lang() {
    return state.settings.language || "zh-CN";
  }
  function pad2(n) {
    return n < 10 ? "0" + n : "" + n;
  }
  function fmtClock(date) {
    const d = date || new Date();
    return pad2(d.getHours()) + ":" + pad2(d.getMinutes()) + ":" + pad2(d.getSeconds());
  }
  function fmtDateTime(iso) {
    if (!iso) return "";
    const d = new Date(iso);
    if (isNaN(d.getTime())) return String(iso);
    const now = new Date();
    const sameDay = d.toDateString() === now.toDateString();
    if (sameDay) return pad2(d.getHours()) + ":" + pad2(d.getMinutes());
    return d.getFullYear() + "-" + pad2(d.getMonth() + 1) + "-" + pad2(d.getDate()) + " " + pad2(d.getHours()) + ":" + pad2(d.getMinutes());
  }
  function fmtDate(date) {
    const d = date instanceof Date ? date : new Date(date || Date.now());
    return pad2(d.getMonth() + 1) + "-" + pad2(d.getDate()) + " " + pad2(d.getHours()) + ":" + pad2(d.getMinutes());
  }
  function fmtDateLong(date) {
    const d = date instanceof Date ? date : new Date(date || Date.now());
    try {
      return new Intl.DateTimeFormat(lang(), { year: "numeric", month: "long", day: "numeric", weekday: "long" }).format(d);
    } catch (e) {
      return d.toDateString();
    }
  }
  function fmtNumber(n) {
    try {
      return new Intl.NumberFormat(lang(), { notation: "compact", maximumFractionDigits: 1 }).format(Number(n) || 0);
    } catch (e) {
      return String(n || 0);
    }
  }
  function fmtMb(mb) {
    const n = Number(mb) || 0;
    if (n < 1024) return Math.round(n) + " MB";
    const gb = n / 1024;
    return (Math.round(gb * 100) / 100) + " GB";
  }
  function fmtBytes(bytes) {
    const n = Number(bytes) || 0;
    if (n < 1024) return n + " B";
    if (n < 1024 * 1024) return (n / 1024).toFixed(1) + " KB";
    if (n < 1024 * 1024 * 1024) return (n / 1048576).toFixed(1) + " MB";
    return (n / 1073741824).toFixed(2) + " GB";
  }
  function fmtSpeedBps(bps) {
    const n = Number(bps) || 0;
    if (n <= 0) return "";
    if (n >= 1048576) return (n / 1048576).toFixed(1) + " MB/s";
    return Math.max(0, Math.round(n / 1024)) + " KB/s";
  }
  function fmtEta(sec) {
    const n = Number(sec);
    if (!isFinite(n) || n < 0) return "";
    if (n < 60) return Math.ceil(n) + "s";
    const m = Math.floor(n / 60);
    const s = Math.round(n % 60);
    return m + "m " + pad2(s) + "s";
  }
  function phaseText(phase) {
    if (!phase) return "";
    const key = "phase." + phase;
    const v = t(key);
    return v === key ? String(phase) : v;
  }
  function errText(err) {
    if (!err) return t("err.unknown");
    if (err.noBridge) return t("err.needDesktop");
    if (err.timeout) return t("err.bridgeTimeout");
    if (err.status === 429) return err.message || t("err.rateLimited");
    if (err.status === 404 && err.serverMessage == null) return t("err.notReady");
    if (err.status === 401 || err.status === 403) return err.message || err.serverMessage || t("err.forbidden");
    if (err.network) return t("err.network");
    return err.serverMessage || err.message || t("err.unknown");
  }
  function serverMsg(data, fallback) {
    if (!data) return fallback;
    if (typeof data === "string") return data || fallback;
    return data.message || data.title || data.error || fallback;
  }

  /* ------------------------------------------------------------------ */
  /* API client                                                         */
  /* ------------------------------------------------------------------ */
  function normalizeBase(input) {
    let s = String(input == null ? "" : input).trim();
    if (!s) return "";
    if (!/^https?:\/\//i.test(s)) s = "http://" + s;
    s = s.replace(/\/+$/, "");
    return s;
  }
  /* 服务器地址锁定：MChub 只能连接提供本页面的服务器（官方 http://189.24.77.6:8099/）。
     不再读取/接受任何用户自定义的服务器地址；历史遗留的 mchub.base 会被清除。 */
  const LOCKED_BASE = (function () {
    try {
      if (location && /^https?:$/.test(location.protocol) && location.origin && location.origin !== "null") return location.origin;
    } catch (e) {}
    return "http://189.24.77.6:8099";
  })();
  function getBase() {
    return LOCKED_BASE;
  }
  function setBase() {
    // 已锁定：忽略任何传入值，并清除历史遗留的自定义地址
    try {
      ls.removeRaw("mchub.base");
    } catch (e) {}
    state.base = LOCKED_BASE;
    return LOCKED_BASE;
  }
  state.base = LOCKED_BASE;
  try {
    ls.removeRaw("mchub.base");
  } catch (e) {}
  function apiUrl(path) {
    // 同源相对地址：请求只会发往当前页面所在的服务器
    return path;
  }
  function apiError(message, extra) {
    const err = new Error(message || "error");
    Object.assign(err, extra || {});
    return err;
  }
  async function parseResponse(res) {
    const ct = (res.headers.get("content-type") || "").toLowerCase();
    let data = null;
    let text = "";
    try {
      if (ct.includes("application/json")) data = await res.json();
      else {
        text = await res.text();
        if (text) {
          try {
            data = JSON.parse(text);
          } catch (e) {
            data = null;
          }
        }
      }
    } catch (e) {
      data = null;
    }
    if (res.ok) return data;
    const msg = serverMsg(data, "") || text.slice(0, 200) || res.statusText || "";
    const err = apiError(msg || "HTTP " + res.status, { status: res.status, data: data, serverMessage: data == null ? (msg || null) : msg });
    if (res.status === 404 && !msg) err.serverMessage = null;
    throw err;
  }
  async function api(path, opts) {
    opts = opts || {};
    const method = (opts.method || "GET").toUpperCase();
    const headers = { Accept: "application/json" };
    const token = ls.getRaw("mchub.token", "");
    if (token && !opts.noAuth) headers.Authorization = "Bearer " + token;
    let body;
    if (opts.body !== undefined) {
      if (opts.body instanceof FormData) body = opts.body;
      else {
        headers["Content-Type"] = "application/json";
        body = JSON.stringify(opts.body);
      }
    }
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), opts.timeout || 20000);
    let res;
    try {
      res = await fetch(apiUrl(path), { method, headers, body, signal: controller.signal, cache: "no-store" });
    } catch (e) {
      clearTimeout(timer);
      const aborted = e && e.name === "AbortError";
      const err = apiError(aborted ? t("err.timeout") : t("err.network"), { network: !aborted, timeout: aborted, status: 0 });
      err.raw = e;
      throw err;
    }
    clearTimeout(timer);
    return parseResponse(res);
  }

  /* ------------------------------------------------------------------ */
  /* Desktop bridge                                                     */
  /* ------------------------------------------------------------------ */
  let reqSeq = 0;
  const pending = [];
  const bridgeListeners = [];
  const bridge = (MC.bridge = {
    available() {
      return !!(window.chrome && window.chrome.webview && typeof window.chrome.webview.postMessage === "function");
    },
    send(cmd, payload) {
      if (!this.available()) return false;
      try {
        window.chrome.webview.postMessage(JSON.stringify(Object.assign({ cmd: cmd }, payload || {})));
        return true;
      } catch (e) {
        console.error("[bridge:send]", e);
        return false;
      }
    },
    on(fn) {
      bridgeListeners.push(fn);
      return () => {
        const i = bridgeListeners.indexOf(fn);
        if (i >= 0) bridgeListeners.splice(i, 1);
      };
    },
    request(cmd, payload, opts) {
      opts = opts || {};
      return new Promise((resolve, reject) => {
        if (!this.available()) {
          reject(apiError(t("err.needDesktop"), { noBridge: true }));
          return;
        }
        const id = "r" + ++reqSeq;
        const entry = {
          id: id,
          cmd: cmd,
          types: opts.types || null,
          match: opts.match || null,
          rejectOnError: !!opts.rejectOnError,
          resolve: null,
          reject: null,
          timer: null,
        };
        entry.resolve = (payloadIn) => {
          if (entry.settled) return;
          entry.settled = true;
          clearTimeout(entry.timer);
          removePending(entry);
          resolve(payloadIn);
        };
        entry.reject = (err) => {
          if (entry.settled) return;
          entry.settled = true;
          clearTimeout(entry.timer);
          removePending(entry);
          reject(err);
        };
        entry.timer = setTimeout(() => entry.reject(apiError(t("err.bridgeTimeout"), { timeout: true })), opts.timeout || 8000);
        pending.push(entry);
        const ok = this.send(cmd, Object.assign({ id: id }, payload || {}));
        if (!ok) entry.reject(apiError(t("err.needDesktop"), { noBridge: true }));
      });
    },
    _handle(payload) {
      if (!payload || typeof payload !== "object" || !payload.type) return;
      const type = payload.type;
      const msg = payload.message || "";
      const unknown = type === "error" && /未知命令|unknown\s+command/i.test(msg);
      for (const entry of pending.slice()) {
        if (unknown) {
          entry.reject(apiError(msg, { serverMessage: msg }));
          continue;
        }
        if (entry.id && payload.id && payload.id !== entry.id) continue;
        if (type === "error") {
          if (entry.rejectOnError) entry.reject(apiError(msg || t("err.unknown"), { serverMessage: msg }));
          continue;
        }
        if (entry.types && !entry.types.includes(type)) continue;
        if (entry.match && !entry.match(payload)) continue;
        entry.resolve(payload);
      }
      hub(payload);
    },
  });
  function removePending(entry) {
    const i = pending.indexOf(entry);
    if (i >= 0) pending.splice(i, 1);
  }
  if (bridge.available()) {
    window.chrome.webview.addEventListener("message", (event) => {
      let payload = event.data;
      if (typeof payload === "string") {
        try {
          payload = JSON.parse(payload);
        } catch (e) {
          return;
        }
      }
      bridge._handle(payload);
    });
  }

  /* ------------------------------------------------------------------ */
  /* Bridge event hub: keeps MC.state in sync, emits bus events         */
  /* ------------------------------------------------------------------ */
  function updateRate(bucket, fraction, now) {
    const frac = clamp(fraction, 0, 1);
    if (!bucket.startedAt) bucket.startedAt = now;
    const dt = (now - (bucket.lastAt || bucket.startedAt)) / 1000;
    const df = frac - (bucket.lastFraction == null ? 0 : bucket.lastFraction);
    if (dt > 0.2 && df > 0) {
      const inst = df / dt;
      bucket.rate = bucket.rate > 0 ? bucket.rate * 0.7 + inst * 0.3 : inst;
      if (bucket.rate > 0) {
        const remain = 1 - frac;
        bucket.eta = remain > 0.0005 ? remain / bucket.rate : 0;
      }
      bucket.lastAt = now;
      bucket.lastFraction = frac;
    }
  }
  function extractUrl(payload) {
    return payload.url || payload.source || payload.path || "";
  }
  function handleStatus(data) {
    if (!data || typeof data !== "object") return;
    state.status = Object.assign({}, state.status || {}, data);
    if (data.offlineUsername && !state.mcAccountSaved && !state.mcAccount.username) {
      state.mcAccount.username = String(data.offlineUsername);
      bus.emit("mcaccount");
    }
    if (state.autoDownloadJava == null && typeof data.autoDownloadJava === "boolean") {
      state.autoDownloadJava = data.autoDownloadJava;
      ls.set("mchub.javaAuto", state.autoDownloadJava);
    }
    if (!state.game.starting) {
      if (data.gameRunning === true) {
        state.game.running = true;
        if (data.gameVersion) state.game.versionId = data.gameVersion;
        if (data.gamePid != null) state.game.pid = data.gamePid;
      } else if (data.gameRunning === false && state.game.running) {
        state.game.running = false;
        state.game.pid = null;
        state.game.stopping = false;
        state.game.message = "";
      }
    }
    if (data.javaPath !== undefined) state.java.override = data.javaPath || null;
    bus.emit("status");
  }
  function hub(payload) {
    const type = payload.type;
    const now = Date.now();
    switch (type) {
      case "status":
        handleStatus(payload.data || payload);
        break;
      case "error": {
        const msg = payload.message || t("err.unknown");
        if (state.install.busy && !state.install.confirmed) {
          state.install.busy = false;
          state.install.phase = "";
          state.install.message = "";
          state.install.cancelling = false;
          bus.emit("install");
        }
        if (state.game.starting) {
          state.game.starting = false;
          state.game.message = msg;
          bus.emit("game");
        }
        toast(msg, "error");
        break;
      }
      case "install-start": {
        const ins = state.install;
        ins.busy = true;
        ins.confirmed = true;
        ins.cancelling = false;
        ins.versionId = payload.versionId || ins.versionId || null;
        ins.target = payload.target || "";
        ins.fraction = 0;
        ins.phase = "Preparing";
        ins.message = "";
        ins.startedAt = now;
        ins.lastAt = now;
        ins.lastFraction = 0;
        ins.rate = 0;
        ins.eta = null;
        ins.done = null;
        ins.error = null;
        bus.emit("install");
        break;
      }
      case "install-phase": {
        const ins = state.install;
        if (payload.message) ins.message = payload.message;
        if (payload.phase) ins.phase = payload.phase;
        bus.emit("install");
        break;
      }
      case "install-progress": {
        const ins = state.install;
        if (!ins.busy && !ins.confirmed) {
          ins.busy = true;
          ins.confirmed = true;
          ins.startedAt = now;
          ins.lastAt = now;
        }
        if (!ins.versionId && payload.versionId) ins.versionId = payload.versionId;
        if (payload.phase) ins.phase = payload.phase;
        if (payload.message) ins.message = payload.message;
        const frac = clamp(payload.fraction, 0, 1);
        ins.fraction = frac;
        updateRate(ins, frac, now);
        bus.emit("install");
        break;
      }
      case "install-done": {
        const ins = state.install;
        ins.busy = false;
        ins.confirmed = false;
        ins.cancelling = false;
        ins.fraction = payload.success ? 1 : ins.fraction;
        ins.done = {
          success: !!payload.success,
          versionId: payload.versionId || ins.versionId || "",
          target: payload.target || ins.target || "",
          files: payload.files,
          skipped: payload.skipped,
          error: payload.error || "",
        };
        ins.error = payload.success ? null : payload.error || t("err.unknown");
        if (payload.success) toast(t("vanilla.installedToast", { version: ins.done.versionId }), "success");
        else toast(t("vanilla.installFailed") + (ins.done.error ? "：" + ins.done.error : ""), "error");
        bus.emit("install");
        if (payload.success) versions.refresh();
        break;
      }
      case "install-cancelled": {
        const ins = state.install;
        ins.busy = false;
        ins.confirmed = false;
        ins.cancelling = false;
        ins.phase = "";
        ins.message = "";
        ins.done = { cancelled: true, versionId: ins.versionId || "" };
        toast(t("vanilla.cancelled"), "warn");
        bus.emit("install");
        break;
      }
      case "launch-start": {
        const g = state.game;
        g.starting = true;
        g.running = false;
        g.stopping = false;
        g.versionId = payload.versionId || state.selectedVersionId || g.versionId;
        g.message = t("start.launching");
        g.log = "";
        g.pid = null;
        bus.emit("game");
        break;
      }
      case "launch-phase": {
        if (payload.message) state.game.message = payload.message;
        bus.emit("game");
        break;
      }
      case "game-started": {
        const g = state.game;
        g.starting = false;
        g.running = true;
        g.stopping = false;
        g.versionId = payload.versionId || g.versionId;
        g.pid = payload.pid || null;
        g.message = t("start.gameRunningHint", { version: g.versionId || "" });
        toast(t("start.gameStarted", { version: g.versionId || "" }), "success");
        bus.emit("game");
        break;
      }
      case "game-stopping": {
        state.game.stopping = true;
        state.game.message = t("start.stopping");
        bus.emit("game");
        break;
      }
      case "game-exited": {
        const g = state.game;
        const wasRunning = g.running || g.starting;
        g.running = false;
        g.starting = false;
        g.stopping = false;
        g.pid = null;
        g.message = payload.cancelled ? t("start.gameStopped") : t("start.gameExited", { code: payload.code == null ? "-" : payload.code });
        if (wasRunning) toast(g.message, payload.cancelled ? "warn" : "info");
        bus.emit("game");
        break;
      }
      case "game-log": {
        const lines = Array.isArray(payload.lines) ? payload.lines : payload.line != null ? [payload.line] : payload.text != null ? String(payload.text).split(/\r?\n/) : [];
        if (lines.length) {
          let log = state.game.log + lines.join("\n") + "\n";
          if (log.length > 120000) log = "…\n" + log.slice(-100000);
          state.game.log = log;
          bus.emit("gamelog");
        }
        break;
      }
      case "launch-error":
      case "pcl-launch-error": {
        const g = state.game;
        if (type === "launch-error" && g.starting && !g.running) {
          g.starting = false;
          g.message = payload.message || t("start.launchFailed");
        }
        toast(payload.message || t("start.launchFailed"), "error");
        bus.emit("game");
        break;
      }
      case "pcl-launched":
        toast(t("start.pclLaunched"), "success");
        break;
      case "dir-opened":
        bridgeListeners.forEach((fn) => fn(payload));
        break;
      case "dir":
        bus.emit("dir", payload);
        break;
      case "download-progress":
        state.download = { id: payload.id || "", fraction: clamp(payload.fraction, 0, 1), speedBps: Number(payload.speedBps) || 0, at: now };
        bus.emit("download-progress");
        break;
      case "download-done":
        state.download = null;
        bus.emit("download-progress");
        break;
      case "java-info":
        MC.java.apply(payload);
        break;
      case "java-progress":
        state.java.downloading = { major: payload.major, fraction: clamp(payload.fraction, 0, 1), message: payload.message || "" };
        bus.emit("java");
        break;
      case "loader-start":
        state.loader = { busy: true, versionId: payload.versionId || "", loader: payload.loader || "", fraction: 0, message: "", phase: "Preparing", done: null, error: null };
        bus.emit("loader");
        break;
      case "loader-progress":
        state.loader.busy = true;
        state.loader.fraction = clamp(payload.fraction, 0, 1);
        if (payload.message) state.loader.message = payload.message;
        if (payload.phase) state.loader.phase = payload.phase;
        bus.emit("loader");
        break;
      case "loader-done": {
        const done = {
          ok: !!payload.ok,
          versionId: payload.versionId || state.loader.versionId,
          loader: payload.loader || state.loader.loader,
          versionIdResult: payload.versionIdResult || "",
          error: payload.error || "",
        };
        state.loader = Object.assign({}, state.loader, { busy: false, fraction: payload.ok ? 1 : state.loader.fraction, done, error: payload.ok ? null : done.error });
        if (payload.ok) {
          toast(t("versions.loaderDone", { version: done.versionIdResult || done.versionId, loader: done.loader }), "success");
          versions.refresh().then(() => {
            if (done.versionIdResult) setLaunchVersion(done.versionIdResult, { silent: true });
          });
        } else {
          toast(t("versions.loaderFailed") + (done.error ? "：" + done.error : ""), "error");
        }
        bus.emit("loader");
        break;
      }
      case "modpack-progress":
        state.modpack.busy = true;
        state.modpack.fraction = clamp(payload.fraction, 0, 1);
        if (payload.message) state.modpack.message = payload.message;
        bus.emit("modpack");
        break;
      case "modpack-done":
        state.modpack.busy = false;
        state.modpack.result = { ok: !!payload.ok, versionId: payload.versionId || "", name: payload.name || "", error: payload.error || "" };
        if (payload.ok) {
          toast(t("store.modpackDone", { name: state.modpack.result.name || state.modpack.result.versionId }), "success");
          if (MC.packHistory && MC.packHistory.record) {
            MC.packHistory.record({ kind: "modpack", versionId: state.modpack.result.versionId, name: state.modpack.result.name, versionDir: payload.versionDir || "", zipPath: payload.zipPath || "" });
          }
          versions.refresh();
        } else {
          toast(t("store.modpackFailed") + (state.modpack.result.error ? "：" + state.modpack.result.error : ""), "error");
        }
        bus.emit("modpack");
        break;
      case "version-imported":
        state.zip.busy = null;
        state.zip.result = { kind: "import", ok: !!payload.ok, cancelled: !!payload.cancelled, path: payload.path || "", versionId: payload.versionId || "", zipPath: payload.zipPath || "", versionDir: payload.versionDir || "", error: payload.error || "" };
        if (payload.ok) {
          toast(t("store.zipImported", { version: state.zip.result.versionId || state.zip.result.path }), "success");
          if (MC.packHistory && MC.packHistory.record) {
            MC.packHistory.record({ kind: "import", versionId: state.zip.result.versionId, name: state.zip.result.versionId, zipPath: state.zip.result.zipPath || state.zip.result.path, versionDir: state.zip.result.versionDir || state.zip.result.path });
          }
          versions.refresh();
        } else if (!payload.cancelled) {
          toast(t("store.zipImportFailed") + (state.zip.result.error ? "：" + state.zip.result.error : ""), "error");
        }
        bus.emit("zip");
        break;
      case "version-exported":
        state.zip.busy = null;
        state.zip.result = { kind: "export", ok: !!payload.ok, path: payload.path || "", versionId: payload.versionId || "", versionDir: payload.versionDir || "", error: payload.error || "" };
        if (payload.ok) {
          toast(t("store.zipExported", { path: state.zip.result.path }), "success");
          if (MC.packHistory && MC.packHistory.record) {
            MC.packHistory.record({ kind: "export", versionId: state.zip.result.versionId, name: state.zip.result.versionId, zipPath: state.zip.result.path, versionDir: state.zip.result.versionDir || "" });
          }
        }
        else toast(t("store.zipExportFailed") + (state.zip.result.error ? "：" + state.zip.result.error : ""), "error");
        bus.emit("zip");
        break;
      case "versions": {
        const list = normalizeInstalled(payload.versions);
        state.versions.installed = list;
        state.versions.loaded = true;
        ensureSelectedVersion();
        bus.emit("versions");
        break;
      }
      default:
        break;
    }
    bridgeListeners.forEach((fn) => {
      try {
        fn(payload);
      } catch (e) {
        console.error("[bridge:listener]", e);
      }
    });
  }

  /* ------------------------------------------------------------------ */
  /* Versions / launch version                                          */
  /* ------------------------------------------------------------------ */
  const VERSION_TYPES = ["release", "snapshot", "april", "old"];
  function normalizeInstalled(list) {
    if (!Array.isArray(list)) return [];
    const seen = new Set();
    const out = [];
    for (const v of list) {
      if (!v || !v.id) continue;
      const id = String(v.id);
      if (seen.has(id)) continue;
      seen.add(id);
      out.push({
        id: id,
        type: VERSION_TYPES.includes(v.type) ? v.type : /^\d{2}w\d{2}[a-z]$/i.test(id) ? "snapshot" : "release",
        installed: v.installed !== false,
        loader: v.loader || null,
        inheritsFrom: v.inheritsFrom || null,
      });
    }
    return out;
  }
  const versions = (MC.versions = {
    list() {
      return state.versions.installed;
    },
    find(id) {
      return state.versions.installed.find((v) => v.id === id) || null;
    },
    async refresh() {
      if (!bridge.available()) {
        state.versions.loaded = true;
        state.versions.loading = false;
        state.versions.error = "";
        state.versions.installed = [];
        bus.emit("versions");
        return [];
      }
      if (state.versions.loading && state.versions.promise) return state.versions.promise;
      state.versions.loading = true;
      state.versions.error = "";
      bus.emit("versions");
      state.versions.promise = (async () => {
        try {
          const res = await bridge.request("list-versions", {}, { types: ["versions"], timeout: 8000, rejectOnError: true });
          state.versions.installed = normalizeInstalled(res.versions);
          state.versions.error = "";
        } catch (e) {
          state.versions.error = errText(e);
        } finally {
          state.versions.loading = false;
          state.versions.loaded = true;
          state.versions.promise = null;
          ensureSelectedVersion();
          bus.emit("versions");
        }
        return state.versions.installed;
      })();
      return state.versions.promise;
    },
  });
  function ensureSelectedVersion() {
    const list = state.versions.installed;
    const cur = state.selectedVersionId;
    let id = cur;
    if (!id || !list.some((v) => v.id === id)) {
      const stored = ls.getRaw("mchub.selectedVersion", "");
      if (stored && list.some((v) => v.id === stored)) id = stored;
      else id = list[0] ? list[0].id : "";
    }
    state.selectedVersionId = id;
    if (id) ls.setRaw("mchub.selectedVersion", id);
    else ls.removeRaw("mchub.selectedVersion");
  }
  function setLaunchVersion(id, opts) {
    opts = opts || {};
    state.selectedVersionId = id || "";
    if (id) ls.setRaw("mchub.selectedVersion", id);
    else ls.removeRaw("mchub.selectedVersion");
    bus.emit("versions");
    if (!opts.silent && id) toast(t("versions.launchSelected", { version: id }), "success");
  }
  // Adopt stored selection early (will be validated when the list arrives).
  state.selectedVersionId = ls.getRaw("mchub.selectedVersion", "");

  /* ------------------------------------------------------------------ */
  /* Minecraft version manifest catalog (shared by vanilla & store)     */
  /* ------------------------------------------------------------------ */
  const CATALOG_URLS = [
    "https://launchermeta.mojang.com/mc/game/version_manifest.json",
    "https://bmclapi2.bangbang93.com/mc/game/version_manifest.json",
  ];
  const catalog = (MC.catalog = {
    list: [],
    loaded: false,
    loading: false,
    error: "",
    source: "",
    async load(force) {
      if (catalog.loading) return catalog.promise || catalog.list;
      if (catalog.loaded && !force) return catalog.list;
      catalog.loading = true;
      catalog.error = "";
      bus.emit("catalog");
      catalog.promise = (async () => {
        let lastErr = "";
        for (const url of CATALOG_URLS) {
          const ctrl = new AbortController();
          const timer = setTimeout(() => ctrl.abort(), 12000);
          try {
            const res = await fetch(url, { cache: "no-store", signal: ctrl.signal });
            clearTimeout(timer);
            if (!res.ok) throw new Error("HTTP " + res.status);
            const data = await res.json();
            if (!data || !Array.isArray(data.versions) || !data.versions.length) throw new Error("bad manifest");
            catalog.list = data.versions
              .filter((v) => v && v.id)
              .map((v) => ({ id: String(v.id), type: String(v.type || "release"), releaseTime: String(v.releaseTime || "") }));
            catalog.source = url;
            catalog.loaded = true;
            catalog.error = "";
            break;
          } catch (e) {
            clearTimeout(timer);
            lastErr = (e && e.message) || String(e);
          }
        }
        if (!catalog.loaded) catalog.error = lastErr || "manifest failed";
        catalog.loading = false;
        catalog.promise = null;
        bus.emit("catalog");
        return catalog.list;
      })();
      return catalog.promise;
    },
    find(id) {
      return catalog.list.find((v) => v.id === id) || null;
    },
  });

  /* ------------------------------------------------------------------ */
  /* Settings                                                           */
  /* ------------------------------------------------------------------ */
  function hexToRgb(hex) {
    const m = /^#?([0-9a-f]{6})$/i.exec(hex || "");
    if (!m) return { r: 34, g: 211, b: 238 };
    const n = parseInt(m[1], 16);
    return { r: (n >> 16) & 255, g: (n >> 8) & 255, b: n & 255 };
  }
  function rgbToHex(r, g, b) {
    return "#" + [r, g, b].map((x) => Math.round(clamp(x, 0, 255)).toString(16).padStart(2, "0")).join("");
  }
  function mixHex(hex, other, ratio) {
    const a = hexToRgb(hex);
    const b = hexToRgb(other);
    return rgbToHex(a.r + (b.r - a.r) * ratio, a.g + (b.g - a.g) * ratio, a.b + (b.b - a.b) * ratio);
  }
  function isLight(hex) {
    const c = hexToRgb(hex);
    return (c.r * 0.299 + c.g * 0.587 + c.b * 0.114) / 255 > 0.68;
  }
  function loadLocalSettings() {
    const raw = ls.get(SETTINGS_KEY, {});
    const merged = Object.assign({}, DEFAULT_SETTINGS);
    if (raw && typeof raw === "object") {
      for (const k of Object.keys(DEFAULT_SETTINGS)) {
        if (k in raw) merged[k] = normalizeSetting(k, raw[k]);
      }
    }
    state.settings = merged;
    // v6.1：默认主题由青色切换为蓝白，旧用户一次性迁移
    if (!ls.get("mchub.theme.v2", false)) {
      ls.set("mchub.theme.v2", true);
      if (state.settings.themeColor === "cyan") {
        state.settings.themeColor = "bluewhite";
        ls.set(SETTINGS_KEY, state.settings);
      }
    }
  }
  function saveLocalSettings() {
    ls.set(SETTINGS_KEY, state.settings);
  }
  function applyTheme() {
    const root = document.documentElement;
    let a = "#2563eb";
    let b = "#60a5fa";
    let presetId = "custom";
    const value = state.settings.themeColor || "bluewhite";
    const preset = THEMES.find((x) => x.id === value);
    if (preset) {
      a = preset.a;
      b = preset.b;
      presetId = preset.id;
    } else if (/^#[0-9a-f]{6}$/i.test(value)) {
      a = value;
      b = mixHex(value, "#ffffff", 0.45);
      presetId = "custom";
    } else {
      a = THEMES[0].a;
      b = THEMES[0].b;
      presetId = THEMES[0].id;
    }
    const rgb = hexToRgb(a);
    root.setAttribute("data-theme-color", presetId);
    root.style.setProperty("--accent", a);
    root.style.setProperty("--accent-2", b);
    root.style.setProperty("--accent-rgb", rgb.r + "," + rgb.g + "," + rgb.b);
    root.style.setProperty("--accent-soft", "rgba(" + rgb.r + "," + rgb.g + "," + rgb.b + ",0.10)");
    root.style.setProperty("--accent-strong", "rgba(" + rgb.r + "," + rgb.g + "," + rgb.b + ",0.20)");
    root.style.setProperty("--accent-ink", isLight(a) ? "#0f1f3a" : "#ffffff");
    root.style.setProperty("--accent-2-rgb", (() => {
      const c = hexToRgb(b);
      return c.r + "," + c.g + "," + c.b;
    })());
  }
  function applyBackground() {
    const id = state.settings.backgroundId || "default";
    document.documentElement.setAttribute("data-bg", BACKGROUNDS.some((x) => x.id === id) ? id : "default");
  }
  function applyLanguage() {
    document.documentElement.lang = state.settings.language || "zh-CN";
    if (window.MC && MC.i18n && MC.i18n.setCurrent) MC.i18n.setCurrent(state.settings.language || "zh-CN");
  }
  function applySettings() {
    applyLanguage();
    applyTheme();
    applyBackground();
  }
  function settingsSnapshot() {
    const s = {};
    for (const k of Object.keys(DEFAULT_SETTINGS)) s[k] = state.settings[k];
    return s;
  }
  let settingsPushTimer = null;
  function pushServerSettings(reason) {
    if (!ls.getRaw("mchub.token", "")) return;
    clearTimeout(settingsPushTimer);
    settingsPushTimer = setTimeout(() => {
      api("/api/me/settings", { method: "PUT", body: settingsSnapshot() }).catch((e) => {
        if (e.status === 403) toast(t("settings.supportOnly"), "warn");
        else if (e.status !== 404) console.warn("[settings push]", e.message || e);
      });
    }, 450);
  }
  function updateSettings(patch, opts) {
    opts = opts || {};
    const prev = Object.assign({}, state.settings);
    let changed = false;
    for (const k of Object.keys(patch)) {
      if (!(k in DEFAULT_SETTINGS)) continue;
      const v = normalizeSetting(k, patch[k]);
      if (state.settings[k] !== v) {
        state.settings[k] = v;
        changed = true;
      }
    }
    if (!changed) return false;
    saveLocalSettings();
    const langChanged = prev.language !== state.settings.language;
    const themeChanged = prev.themeColor !== state.settings.themeColor || prev.backgroundId !== state.settings.backgroundId;
    applySettings();
    bus.emit("settings", { changed: patch, prev: prev });
    if (opts.pushServer !== false) pushServerSettings(opts.reason || "change");
    if (opts.syncBridge !== false) {
      if ("memoryGb" in patch) syncConfig({ memoryMb: Math.round(state.settings.memoryGb * 1024) });
      if ("versionIsolation" in patch) syncConfig({ isolation: state.settings.versionIsolation });
    }
    if (langChanged) rerenderForLanguage();
    else if (themeChanged) bus.emit("theme");
    return true;
  }
  function rerenderForLanguage() {
    applyLanguage();
    bus.emit("language");
    if (MC.refreshChrome) MC.refreshChrome();
    if (MC.rerenderPage) MC.rerenderPage();
  }
  async function loadServerSettings() {
    try {
      const res = await api("/api/me/settings", { timeout: 12000 });
      if (res && typeof res === "object") {
        const patch = {};
        for (const k of Object.keys(DEFAULT_SETTINGS)) {
          if (k in res) patch[k] = normalizeSetting(k, res[k]);
        }
        if (Object.keys(patch).length) updateSettings(patch, { pushServer: false, syncBridge: false });
        return true;
      }
    } catch (e) {
      if (e.status && e.status !== 404 && e.status !== 401) console.warn("[settings load]", e.message || e);
    }
    return false;
  }

  /* ------------------------------------------------------------------ */
  /* Shell config sync                                                  */
  /* ------------------------------------------------------------------ */
  function syncConfig(extra) {
    if (!bridge.available()) return;
    const payload = Object.assign(
      {
        offlineUsername: state.mcAccount.username || "",
        memoryMb: Math.round((state.settings.memoryGb || 4) * 1024),
        isolation: state.settings.versionIsolation || "isolated",
      },
      extra || {}
    );
    bridge.send("set-config", payload);
  }
  function status() {
    if (bridge.available()) bridge.send("status", {});
  }

  /* ------------------------------------------------------------------ */
  /* Clipboard                                                          */
  /* ------------------------------------------------------------------ */
  async function copyText(text) {
    const s = String(text == null ? "" : text);
    try {
      if (navigator.clipboard && window.isSecureContext) {
        await navigator.clipboard.writeText(s);
        return true;
      }
    } catch (e) {
      /* fall through */
    }
    try {
      const ta = document.createElement("textarea");
      ta.value = s;
      ta.style.position = "fixed";
      ta.style.left = "-9999px";
      document.body.appendChild(ta);
      ta.select();
      const ok = document.execCommand("copy");
      ta.remove();
      return ok;
    } catch (e) {
      return false;
    }
  }

  /* ------------------------------------------------------------------ */
  /* Exports                                                            */
  /* ------------------------------------------------------------------ */
  MC.$ = $;
  MC.$$ = $$;
  MC.el = el;
  MC.esc = esc;
  MC.append = append;
  MC.ls = ls;
  MC.bus = bus;
  MC.api = api;
  MC.apiUrl = apiUrl;
  MC.apiError = apiError;
  MC.toast = toast;
  MC.dialog = dialog;
  MC.icon = icon;
  MC.avatarHtml = avatarHtml;
  MC.safeUrl = safeUrl;
  MC.copyText = copyText;
  MC.phaseText = phaseText;
  MC.errText = errText;
  MC.serverMsg = serverMsg;
  MC.accounts = accounts;
  MC.syncConfig = syncConfig;
  MC.requestStatus = status;
  MC.normalizeBase = normalizeBase;
  MC.getBase = getBase;
  MC.setBase = setBase;
  MC.normalizeInstalled = normalizeInstalled;
  MC.ensureSelectedVersion = ensureSelectedVersion;
  MC.setLaunchVersion = setLaunchVersion;
  MC.loadLocalSettings = loadLocalSettings;
  MC.saveLocalSettings = saveLocalSettings;
  MC.applySettings = applySettings;
  MC.applyTheme = applyTheme;
  MC.applyBackground = applyBackground;
  MC.updateSettings = updateSettings;
  MC.loadServerSettings = loadServerSettings;
  MC.settingsSnapshot = settingsSnapshot;
  MC.normalizeSetting = normalizeSetting;
  MC.rerenderForLanguage = rerenderForLanguage;
  MC.fmt = {
    clock: fmtClock,
    dateTime: fmtDateTime,
    date: fmtDate,
    dateLong: fmtDateLong,
    number: fmtNumber,
    mb: fmtMb,
    bytes: fmtBytes,
    speedBps: fmtSpeedBps,
    eta: fmtEta,
    pad2: pad2,
    clamp: clamp,
    lang: lang,
  };
  MC.misc = { APP_VERSION, clamp, hashHue, mixHex, isLight, hexToRgb };
  MC.FREE_THEMES = FREE_THEMES;
  MC.isThemeFree = isThemeFree;
  MC.consts = { SETTINGS_KEY, ACCOUNTS_KEY, DEFAULT_SETTINGS, LANGUAGES, THEMES, BACKGROUNDS, APP_VERSION };
  MC.loadLocalSettings();
  MC.applySettings();
  MC.accounts.list();
  state.base = getBase();
})();
