/* MChub download center: vanilla Minecraft versions page. */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const el = MC.el;
  const esc = MC.esc;
  const icon = MC.icon;
  const fmt = MC.fmt;
  const bridge = MC.bridge;

  const MANIFEST_SOURCES = [
    "https://launchermeta.mojang.com/mc/game/version_manifest.json",
    "https://bmclapi2.bangbang93.com/mc/game/version_manifest.json",
  ];
  const APRIL = new Set([
    "15w14a",
    "1.RV-Pre1",
    "20w14infinite",
    "3D Shareware v1.34",
    "22w13oneblockatatime",
    "23w13a_or_b",
    "24w14potato",
    "25w14craftmine",
  ]);
  const MAX_ROWS = 300;

  const S = {
    list: [],
    loading: false,
    loaded: false,
    error: "",
    source: "",
    filter: "all",
    query: "",
    selectedId: "",
    expanded: {},
    mounted: false,
  };

  function classify(v) {
    if (APRIL.has(v.id) || v.type === "april") return "april";
    if (v.type === "old_beta" || v.type === "old_alpha" || v.type === "old") return "old";
    if (v.type === "snapshot") return "snapshot";
    if (v.type === "release") return "release";
    return "other";
  }
  function typeKey(cls) {
    if (cls === "release") return "vanilla.typeRelease";
    if (cls === "snapshot") return "vanilla.typeSnapshot";
    if (cls === "april") return "vanilla.typeApril";
    if (cls === "old") return "vanilla.typeOld";
    return "vanilla.typeOther";
  }
  function typeLabel(v) {
    const cls = classify(v);
    const key = typeKey(cls);
    return t(key, { type: v.type || "" });
  }
  function cats() {
    return [
      { id: "all", key: "vanilla.catAll" },
      { id: "release", key: "vanilla.catRelease" },
      { id: "snapshot", key: "vanilla.catSnapshot" },
      { id: "april", key: "vanilla.catApril" },
      { id: "old", key: "vanilla.catOld" },
    ];
  }
  function visible() {
    const q = S.query.trim().toLowerCase();
    return S.list.filter((v) => {
      const cls = classify(v);
      if (S.filter === "release" && cls !== "release") return false;
      if (S.filter === "snapshot" && cls !== "snapshot") return false;
      if (S.filter === "april" && cls !== "april") return false;
      if (S.filter === "old" && cls !== "old") return false;
      if (q && !v.id.toLowerCase().includes(q)) return false;
      return true;
    });
  }

  /* Group key: releases by major.minor (1.21, 1.20 ...), snapshots by year, april/old special. */
  function groupInfo(v) {
    const cls = classify(v);
    if (cls === "april") return { key: "april", title: t("vanilla.groupApril") };
    if (cls === "old") return { key: "old", title: t("vanilla.groupOld") };
    const rc = /^(\d+)\.(\d+)/.exec(v.id);
    if (rc) return { key: "r:" + rc[1] + "." + rc[2], title: rc[1] + "." + rc[2] };
    const sw = /^(\d{2})w/.exec(v.id);
    if (sw) return { key: "s:" + sw[1] + "w", title: "20" + sw[1] + " " + t("vanilla.groupSnapshots") };
    if (cls === "snapshot") return { key: "s:other", title: t("vanilla.groupSnapshots") };
    return { key: "other", title: t("vanilla.groupOther") };
  }
  function isGroupExpanded(key, items) {
    if (S.query.trim()) return true;
    if (Object.prototype.hasOwnProperty.call(S.expanded, key)) return !!S.expanded[key];
    const installed = new Set(MC.versions.list().map((v) => v.id));
    return items.some((v) => v.id === S.selectedId || installed.has(v.id));
  }

  async function loadManifest(force) {
    if (S.loading) return;
    if (S.loaded && !force) return;
    S.loading = true;
    S.error = "";
    S.loaded = false;
    refreshAll();
    let lastErr = "";
    for (const url of MANIFEST_SOURCES) {
      const ctrl = new AbortController();
      const timer = setTimeout(() => ctrl.abort(), 12000);
      try {
        const res = await fetch(url, { cache: "no-store", signal: ctrl.signal });
        clearTimeout(timer);
        if (!res.ok) throw new Error("HTTP " + res.status);
        const data = await res.json();
        if (!data || !Array.isArray(data.versions) || !data.versions.length) throw new Error("bad manifest");
        S.list = data.versions
          .filter((v) => v && v.id)
          .map((v) => ({ id: String(v.id), type: String(v.type || "release"), releaseTime: String(v.releaseTime || "") }));
        S.source = url;
        S.loaded = true;
        S.loading = false;
        S.error = "";
        if (!S.selectedId || !S.list.some((v) => v.id === S.selectedId)) {
          const installed = MC.versions.list().map((v) => v.id);
          const pick = S.list.find((v) => installed.includes(v.id)) || S.list.find((v) => classify(v) === "release") || S.list[0];
          S.selectedId = pick ? pick.id : "";
        }
        refreshAll();
        return;
      } catch (e) {
        clearTimeout(timer);
        lastErr = (e && e.message) || String(e);
      }
    }
    S.loading = false;
    S.loaded = false;
    S.error = t("vanilla.manifestFailed") + (lastErr ? "（" + lastErr + "）" : "");
    refreshAll();
  }

  function installButtonState() {
    const ins = MC.state.install;
    const hasBridge = bridge.available();
    const vs = MC.versions;
    if (ins.busy) {
      if (ins.confirmed && ins.versionId === S.selectedId) {
        return { label: ins.cancelling ? t("vanilla.cancelling") : t("vanilla.cancelInstall"), act: "cancel-install", disabled: !!ins.cancelling, cls: "btn-danger-ghost" };
      }
      if (!ins.confirmed) {
        return { label: t("vanilla.preparing"), act: "install", disabled: true, cls: "" };
      }
      return { label: t("vanilla.installingOther", { version: ins.versionId || "?" }), act: "install", disabled: true, cls: "" };
    }
    return { label: t("vanilla.installLocal"), act: "install", disabled: !hasBridge || !S.selectedId, cls: "btn-primary" };
  }

  let root = null;
  const unsubs = [];

  function mount(host) {
    root = host;
    S.mounted = true;
    host.innerHTML =
      '<div class="page-head">' +
      '<div class="page-head-main">' +
      '<div class="eyebrow">' + esc(t("nav.vanillaEyebrow")) + "</div>" +
      '<h1 class="page-title">' + esc(t("nav.vanilla")) + "</h1>" +
      '<p class="page-sub">' + esc(t("vanilla.sub")) + "</p>" +
      "</div>" +
      '<div class="page-actions">' +
      '<button class="btn btn-ghost" type="button" data-act="versions">' + icon("layers", 16) + "<span>" + esc(t("vanilla.manage")) + "</span></button>" +
      '<button class="btn btn-ghost" type="button" data-act="refresh">' + icon("refresh", 16) + "<span>" + esc(t("common.refresh")) + "</span></button>" +
      "</div>" +
      "</div>" +
      '<div class="vanilla-grid">' +
      '<section class="card vn-browser">' +
      '<div class="vn-toolbar">' +
      '<div class="tabs vn-tabs" id="vn-cats"></div>' +
      '<label class="search-box"><span class="search-ic">' + icon("search", 15) + '</span><input id="vn-search" type="search" autocomplete="off" placeholder="' + esc(t("vanilla.searchPlaceholder")) + '" aria-label="' + esc(t("vanilla.searchPlaceholder")) + '"></label>' +
      "</div>" +
      '<div class="vn-list" id="vn-list"></div>' +
      '<div class="vn-foot" id="vn-foot"></div>' +
      "</section>" +
      '<aside class="vn-side">' +
      '<section class="card vn-detail" id="vn-detail"></section>' +
      '<section class="card vn-progress" id="vn-progress"></section>' +
      "</aside>" +
      "</div>";

    host.addEventListener("click", onClick);
    host.addEventListener("input", onInput);
    unsubs.push(MC.bus.on("install", () => { if (S.mounted) { renderProgress(); renderDetail(); } }));
    unsubs.push(MC.bus.on("versions", () => { if (S.mounted) { renderList(); renderDetail(); } }));
    unsubs.push(MC.bus.on("language", () => { if (S.mounted) refreshAll(); }));
    refreshAll();
    if (bridge.available()) MC.versions.refresh();
    if (!S.loaded && !S.loading) loadManifest(false);
    return {
      cleanup() {
        S.mounted = false;
        host.removeEventListener("click", onClick);
        host.removeEventListener("input", onInput);
        unsubs.splice(0).forEach((fn) => fn());
        root = null;
      },
    };
  }

  function onClick(e) {
    if (!root) return;
    const favBtn = e.target.closest("[data-fav-version]");
    if (favBtn) {
      const vid = favBtn.dataset.favVersion || "";
      if (MC.favorites && vid) {
        const added = MC.favorites.toggle({ type: "version", id: vid, title: vid });
        MC.toast(added ? t("store.favAdded") : t("store.favRemoved"), "success");
        renderDetail();
      }
      return;
    }
    const groupHead = e.target.closest("[data-group]");
    if (groupHead) {
      const key = groupHead.dataset.group || "";
      if (key) {
        const open = groupHead.getAttribute("aria-expanded") === "true";
        S.expanded[key] = !open;
        renderList();
      }
      return;
    }
    const btn = e.target.closest("[data-act], [data-cat], [data-id]");
    if (!btn || !root) return;
    if (btn.dataset.act) {
      const act = btn.dataset.act;
      if (act === "versions") MC.go("download/versions");
      else if (act === "refresh") loadManifest(true);
      else if (act === "install") installSelected();
      else if (act === "cancel-install") cancelInstall();
      else if (act === "retry") loadManifest(true);
    } else if (btn.dataset.cat) {
      S.filter = btn.dataset.cat;
      renderTabs();
      renderList();
      renderFoot();
    } else if (btn.dataset.id) {
      S.selectedId = btn.dataset.id;
      const sel = S.list.find((x) => x.id === S.selectedId);
      if (sel) S.expanded[groupInfo(sel).key] = true;
      renderList();
      renderDetail();
      renderProgress();
    }
  }
  function onInput(e) {
    if (e.target && e.target.id === "vn-search") {
      S.query = e.target.value || "";
      renderList();
      renderFoot();
    }
  }

  function installSelected() {
    const job = MC.state.install;
    if (job.busy) {
      if (job.confirmed && job.versionId === S.selectedId) cancelInstall();
      else MC.toast(t("vanilla.busyToast"), "warn");
      return;
    }
    if (!S.selectedId) {
      MC.toast(t("vanilla.selectFirst"), "warn");
      return;
    }
    if (!bridge.available()) {
      MC.toast(t("err.needDesktop"), "warn");
      return;
    }
    const id = S.selectedId;
    job.busy = true;
    job.confirmed = false;
    job.versionId = id;
    job.target = "";
    job.fraction = 0;
    job.phase = "Preparing";
    job.message = "";
    job.startedAt = Date.now();
    job.lastAt = Date.now();
    job.lastFraction = 0;
    job.rate = 0;
    job.eta = null;
    job.done = null;
    job.error = null;
    job.cancelling = false;
    MC.bus.emit("install");
    const ok = bridge.send("install", { versionId: id, speedLimitKb: MC.state.settings.downloadSpeedLimitKb || 0 });
    if (!ok) {
      job.busy = false;
      MC.bus.emit("install");
      MC.toast(t("err.needDesktop"), "warn");
    }
  }
  function cancelInstall() {
    const job = MC.state.install;
    if (!job.busy || !job.confirmed || job.cancelling) return;
    job.cancelling = true;
    MC.bus.emit("install");
    bridge.send("cancel-install", {});
  }

  function refreshAll() {
    if (!root) return;
    renderTabs();
    renderList();
    renderDetail();
    renderProgress();
    renderFoot();
  }

  function renderTabs() {
    const box = root && root.querySelector("#vn-cats");
    if (!box) return;
    box.innerHTML = cats()
      .map((c) => '<button type="button" class="tab' + (S.filter === c.id ? " active" : "") + '" data-cat="' + c.id + '">' + esc(t(c.key)) + "</button>")
      .join("");
  }

  function renderFoot() {
    const box = root && root.querySelector("#vn-foot");
    if (!box) return;
    const list = visible();
    const src = S.source ? (S.source.includes("bmclapi") ? t("vanilla.sourceMirror") : t("vanilla.sourceOfficial")) : "";
    let text = "";
    if (S.loaded) {
      const shown = typeof S.shown === "number" && !S.loading && !S.error ? S.shown : Math.min(list.length, MAX_ROWS);
      text = t("vanilla.footCount", { count: shown, total: S.list.length });
    }
    if (list.length > MAX_ROWS) text += " · " + t("vanilla.footLimit", { n: MAX_ROWS });
    if (src) text += " · " + src;
    box.innerHTML =
      '<span class="vn-foot-text">' + esc(text) + "</span>" +
      (S.loaded && S.list.length ? '<button class="btn btn-ghost btn-sm" type="button" data-act="refresh">' + icon("refresh", 14) + "<span>" + esc(t("vanilla.reload")) + "</span></button>" : "");
  }

  function renderList() {
    const box = root && root.querySelector("#vn-list");
    if (!box) return;
    if (S.loading) {
      box.innerHTML =
        '<div class="vn-state vn-loading">' +
        '<span class="spinner"></span>' +
        "<div>" + esc(t("vanilla.loading")) + "</div>" +
        '<div class="vn-state-sub">' + esc(t("vanilla.loadingSub")) + "</div>" +
        "</div>";
      return;
    }
    if (S.error) {
      box.innerHTML =
        '<div class="vn-state vn-error">' +
        '<span class="state-ic">' + icon("alert", 30) + "</span>" +
        "<div>" + esc(t("vanilla.loadFailed")) + "</div>" +
        '<div class="vn-state-sub">' + esc(S.error) + "</div>" +
        '<button class="btn btn-primary" type="button" data-act="retry">' + icon("refresh", 15) + "<span>" + esc(t("common.retry")) + "</span></button>" +
        "</div>";
      return;
    }
    const list = visible();
    if (!list.length) {
      box.innerHTML =
        '<div class="vn-state">' +
        '<span class="state-ic">' + icon("search", 30) + "</span>" +
        "<div>" + esc(t("vanilla.noMatch")) + "</div>" +
        '<div class="vn-state-sub">' + esc(t("vanilla.noMatchSub")) + "</div>" +
        "</div>";
      return;
    }
    const installed = new Set(MC.versions.list().map((v) => v.id));
    const groups = [];
    const byKey = new Map();
    for (const v of list) {
      const g = groupInfo(v);
      let entry = byKey.get(g.key);
      if (!entry) {
        entry = { key: g.key, title: g.title, items: [] };
        byKey.set(g.key, entry);
        groups.push(entry);
      }
      entry.items.push(v);
    }
    let budget = MAX_ROWS;
    let shownCount = 0;
    box.innerHTML = groups.map((g) => {
      const open = isGroupExpanded(g.key, g.items);
      const count = g.items.length;
      const hasInstalled = g.items.some((v) => installed.has(v.id));
      let body = "";
      let hidden = 0;
      if (open) {
        const shown = budget > 0 ? g.items.slice(0, budget) : [];
        budget -= shown.length;
        shownCount += shown.length;
        hidden = count - shown.length;
        body = shown.map((v) => {
          const cls = classify(v);
          const isInstalled = installed.has(v.id);
          return (
            '<button type="button" class="vn-item' + (S.selectedId === v.id ? " active" : "") + '" data-id="' + esc(v.id) + '">' +
            '<span class="vn-item-main">' +
            '<span class="vn-id">' + esc(v.id) + "</span>" +
            '<span class="vn-date">' + esc((v.releaseTime || "").slice(0, 10)) + "</span>" +
            "</span>" +
            '<span class="vn-item-side">' +
            (isInstalled ? '<span class="chip chip-ok">' + icon("check", 11) + "<span>" + esc(t("vanilla.installed")) + "</span></span>" : "") +
            '<span class="chip chip-type chip-' + cls + '">' + esc(typeLabel(v)) + "</span>" +
            "</span>" +
            "</button>"
          );
        }).join("");
        if (hidden > 0) body += '<div class="vn-group-more">' + esc(t("vanilla.groupMore", { more: hidden })) + "</div>";
      }
      return (
        '<div class="vn-group' + (open ? " is-open" : "") + '">' +
        '<button type="button" class="vn-group-head" data-group="' + esc(g.key) + '" aria-expanded="' + (open ? "true" : "false") + '">' +
        '<span class="vn-group-chev" aria-hidden="true">' + icon(open ? "chevronDown" : "chevronRight", 14) + "</span>" +
        '<span class="vn-group-title">' + esc(g.title) + "</span>" +
        '<span class="vn-group-count">' + count + "</span>" +
        (hasInstalled ? '<span class="vn-group-flag">' + esc(t("vanilla.groupInstalled")) + "</span>" : "") +
        "</button>" +
        (open ? '<div class="vn-group-items">' + body + "</div>" : "") +
        "</div>"
      );
    }).join("");
    S.shown = shownCount;
  }

  function renderDetail() {
    const box = root && root.querySelector("#vn-detail");
    if (!box) return;
    const v = S.list.find((x) => x.id === S.selectedId);
    if (!v) {
      box.innerHTML =
        '<div class="side-head">' + icon("box", 16) + "<span>" + esc(t("vanilla.selected")) + "</span></div>" +
        '<div class="empty-note">' + esc(t("vanilla.selectFirst")) + "</div>";
      return;
    }
    const installedInfo = MC.versions.find(v.id);
    const btn = installButtonState();
    const cls = classify(v);
    const favOn = !!(MC.favorites && MC.favorites.has({ type: "version", id: v.id }));
    box.innerHTML =
      '<div class="side-head">' + icon("box", 16) + "<span>" + esc(t("vanilla.selected")) + "</span></div>" +
      '<div class="vn-detail-id">' + esc(v.id) + "</div>" +
      '<div class="vn-detail-chips">' +
      '<span class="chip chip-type chip-' + cls + '">' + esc(typeLabel(v)) + "</span>" +
      (installedInfo ? '<span class="chip chip-ok">' + icon("check", 11) + "<span>" + esc(t("vanilla.installed")) + "</span></span>" : '<span class="chip">' + esc(t("vanilla.notInstalled")) + "</span>") +
      (installedInfo && installedInfo.loader ? '<span class="chip chip-accent">' + esc(installedInfo.loader) + "</span>" : "") +
      "</div>" +
      '<dl class="kv-list">' +
      "<div><dt>" + esc(t("vanilla.releaseDate")) + "</dt><dd>" + esc(v.releaseTime ? v.releaseTime.slice(0, 10) : "—") + "</dd></div>" +
      "<div><dt>" + esc(t("vanilla.versionType")) + "</dt><dd>" + esc(typeLabel(v)) + "</dd></div>" +
      "<div><dt>" + esc(t("vanilla.idLabel")) + "</dt><dd class=\"mono\">" + esc(v.id) + "</dd></div>" +
      "</dl>" +
      '<div class="vn-detail-actions">' +
      '<button type="button" class="btn ' + btn.cls + ' btn-block" data-act="' + btn.act + '"' + (btn.disabled ? " disabled" : "") + ">" +
      icon(btn.act === "cancel-install" ? "x" : "download", 16) + "<span>" + esc(btn.label) + "</span></button>" +
      '<button type="button" class="btn btn-ghost btn-sm vn-fav-btn' + (favOn ? " is-fav" : "") + '" data-fav-version="' + esc(v.id) + '" aria-pressed="' + (favOn ? "true" : "false") + '">' +
      icon("star", 14) + "<span>" + esc(favOn ? t("store.favRemove") : t("store.fav")) + "</span></button>" +
      "</div>" +
      (btn.disabled && !MC.bridge.available() ? '<div class="hint-line">' + esc(t("err.needDesktopLong")) + "</div>" : "") +
      (btn.disabled && MC.bridge.available() && !MC.state.install.busy ? '<div class="hint-line">' + esc(t("vanilla.selectFirst")) + "</div>" : "");
  }

  function renderProgress() {
    const box = root && root.querySelector("#vn-progress");
    if (!box) return;
    const ins = MC.state.install;
    const head = '<div class="side-head">' + icon("download", 16) + "<span>" + esc(t("vanilla.progressTitle")) + "</span></div>";
    if (ins.busy) {
      const pct = Math.round(MC.misc.clamp(ins.fraction, 0, 1) * 100);
      const speed = ins.rate > 0 ? t("vanilla.avgSpeed", { speed: fmtSpeedPerSec(ins.rate) }) : "";
      const eta = ins.eta != null && ins.eta > 0 ? t("vanilla.eta", { eta: fmt.eta(ins.eta) }) : "";
      box.innerHTML =
        head +
        '<div class="progress-card is-active">' +
        '<div class="progress-ic">' + icon("cube", 20) + "</div>" +
        '<div class="progress-main">' +
        '<div class="progress-top"><span class="progress-title">' + esc(t("vanilla.installing", { version: ins.versionId || S.selectedId || "?" })) + '</span><span class="progress-pct">' + pct + "%</span></div>" +
        '<div class="progress-track"><div class="progress-fill" style="width:' + Math.max(2, pct) + '%"></div></div>' +
        '<div class="progress-meta">' +
        '<span class="progress-phase">' + esc(MC.phaseText(ins.phase) || t("vanilla.installing")) + "</span>" +
        (ins.message ? '<span class="progress-msg" title="' + esc(ins.message) + '">' + esc(ins.message) + "</span>" : "") +
        "</div>" +
        '<div class="progress-sub">' + esc([speed, eta].filter(Boolean).join(" · ") || t("vanilla.estimating")) + "</div>" +
        '<div class="progress-actions"><button type="button" class="btn btn-danger-ghost btn-sm" data-act="cancel-install"' + (ins.cancelling ? " disabled" : "") + ">" + icon("x", 14) + "<span>" + esc(ins.cancelling ? t("vanilla.cancelling") : t("vanilla.cancelInstall")) + "</span></button></div>" +
        "</div>" +
        "</div>";
      return;
    }
    if (ins.done && ins.done.success) {
      box.innerHTML =
        head +
        '<div class="progress-done">' +
        '<span class="done-ic ok">' + icon("check", 22) + "</span>" +
        "<div><div class=\"done-title\">" + esc(t("vanilla.doneTitle", { version: ins.done.versionId || "" })) + "</div>" +
        '<div class="done-sub">' + esc(t("vanilla.doneSub", { files: ins.done.files == null ? "-" : ins.done.files, skipped: ins.done.skipped == null ? "-" : ins.done.skipped })) + "</div>" +
        '<div class="progress-actions"><button type="button" class="btn btn-ghost btn-sm" data-act="versions">' + icon("layers", 14) + "<span>" + esc(t("vanilla.manage")) + "</span></button></div>" +
        "</div></div>";
      return;
    }
    if (ins.done && ins.done.cancelled) {
      box.innerHTML =
        head +
        '<div class="progress-done">' +
        '<span class="done-ic warn">' + icon("x", 22) + "</span>" +
        "<div><div class=\"done-title\">" + esc(t("vanilla.cancelTitle")) + "</div>" +
        '<div class="done-sub">' + esc(t("vanilla.cancelSub", { version: ins.done.versionId || S.selectedId || "" })) + "</div></div></div>";
      return;
    }
    if (ins.error) {
      box.innerHTML =
        head +
        '<div class="progress-done">' +
        '<span class="done-ic err">' + icon("alert", 22) + "</span>" +
        "<div><div class=\"done-title\">" + esc(t("vanilla.failedTitle")) + "</div>" +
        '<div class="done-sub">' + esc(ins.error) + "</div></div></div>";
      return;
    }
    box.innerHTML =
      head +
      '<div class="empty-note">' +
      '<div class="empty-note-ic">' + icon("download", 22) + "</div>" +
      "<p>" + esc(t("vanilla.idleHint")) + "</p>" +
      '<ul class="mini-list">' +
      "<li>" + esc(t("vanilla.idlePoint1")) + "</li>" +
      "<li>" + esc(t("vanilla.idlePoint2")) + "</li>" +
      "<li>" + esc(t("vanilla.idlePoint3")) + "</li>" +
      "</ul>" +
      "</div>";
  }

  function fmtSpeedPerSec(rate) {
    // install.rate is fraction per second; the shell does not always give bytes, so show %/s.
    const pct = Math.max(0.1, rate * 100);
    return t("vanilla.ratePct", { rate: pct < 10 ? pct.toFixed(1) : Math.round(pct) });
  }

  MC.pages = MC.pages || {};
  MC.pages["download/vanilla"] = {
    titleKey: "nav.vanilla",
    mount,
  };
})();
