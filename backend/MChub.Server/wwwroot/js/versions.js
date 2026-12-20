/* MChub download center: local version manager (loaders, launch version, folder). */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const esc = MC.esc;
  const icon = MC.icon;
  const bridge = MC.bridge;

  const LOADERS = [
    { id: "fabric", label: "Fabric", key: "versions.loaderFabric" },
    { id: "forge", label: "Forge", key: "versions.loaderForge" },
    { id: "neoforge", label: "NeoForge", key: "versions.loaderNeoForge" },
  ];

  const state = MC.state;
  const S = { selectedId: state.selectedVersionId || "", mounted: false, busy: false };

  /* Java info hub for the rest of the app (settings page). */
  const java = (MC.java = {
    list() {
      return state.java.list;
    },
    override() {
      return state.java.override;
    },
    apply(payload) {
      const list = Array.isArray(payload && payload.javas) ? payload.javas : [];
      state.java.list = list
        .filter((j) => j && j.path)
        .map((j) => ({ path: String(j.path), major: Number(j.major) || 0, vendor: String(j.vendor || "") }));
      state.java.override = (payload && payload.override) || null;
      state.java.loaded = true;
      state.java.loading = false;
      state.java.error = "";
      MC.bus.emit("java");
    },
    async refresh() {
      if (!bridge.available()) {
        state.java.loaded = true;
        MC.bus.emit("java");
        return [];
      }
      if (state.java.loading) return state.java.list;
      state.java.loading = true;
      state.java.error = "";
      MC.bus.emit("java");
      try {
        const res = await bridge.request("java-info", {}, { types: ["java-info"], timeout: 10000, rejectOnError: true });
        java.apply(res);
      } catch (e) {
        state.java.loading = false;
        state.java.loaded = true;
        state.java.error = MC.errText(e);
        MC.bus.emit("java");
      }
      return state.java.list;
    },
    async addLocal() {
      if (!bridge.available()) {
        MC.toast(t("err.needDesktop"), "warn");
        return false;
      }
      try {
        await bridge.request("pick-java", {}, { types: ["java-info"], timeout: 120000, rejectOnError: true });
        MC.toast(t("settings.javaAdded"), "success");
        return true;
      } catch (e) {
        MC.toast(MC.errText(e), "error");
        return false;
      }
    },
    async download(major) {
      if (!bridge.available()) {
        MC.toast(t("err.needDesktop"), "warn");
        return false;
      }
      if (state.java.downloading) return false;
      state.java.downloading = { major: major || 21, fraction: 0, message: "" };
      MC.bus.emit("java");
      try {
        await bridge.request("java-download", { major: major || 21 }, { types: ["java-info"], timeout: 30 * 60 * 1000, rejectOnError: true });
        MC.toast(t("settings.javaDownloaded"), "success");
        return true;
      } catch (e) {
        MC.toast(MC.errText(e), "error");
        return false;
      } finally {
        state.java.downloading = null;
        MC.bus.emit("java");
      }
    },
    async setDefault(path) {
      if (!bridge.available()) {
        MC.toast(t("err.needDesktop"), "warn");
        return false;
      }
      try {
        await bridge.request("java-set", { path: path || "" }, { types: ["java-info"], timeout: 15000, rejectOnError: true });
        MC.toast(t("settings.javaDefaultSet"), "success");
        return true;
      } catch (e) {
        MC.toast(MC.errText(e), "error");
        return false;
      }
    },
  });

  let root = null;
  const unsubs = [];

  function mount(host) {
    root = host;
    S.mounted = true;
    host.innerHTML =
      '<div class="page-head">' +
      '<div class="page-head-main">' +
      '<div class="eyebrow">' + esc(t("nav.versionsEyebrow")) + "</div>" +
      '<h1 class="page-title">' + esc(t("nav.versions")) + "</h1>" +
      '<p class="page-sub">' + esc(t("versions.sub")) + "</p>" +
      "</div>" +
      '<div class="page-actions">' +
      '<button class="btn btn-ghost" type="button" data-act="refresh">' + icon("refresh", 16) + "<span>" + esc(t("common.refresh")) + "</span></button>" +
      '<button class="btn btn-ghost" type="button" data-act="vanilla">' + icon("download", 16) + "<span>" + esc(t("versions.getVanilla")) + "</span></button>" +
      "</div>" +
      "</div>" +
      '<div class="versions-grid">' +
      '<section class="card versions-list-card">' +
      '<div class="card-head"><div class="card-title">' + icon("layers", 17) + "<span>" + esc(t("versions.installedTitle")) + '</span><span class="count-badge" id="vs-count"></span></div></div>' +
      '<div class="versions-list" id="vs-list"></div>' +
      "</section>" +
      '<aside class="versions-side" id="vs-side"></aside>' +
      "</div>";

    host.addEventListener("click", onClick);
    unsubs.push(MC.bus.on("versions", () => { if (S.mounted) renderAll(); }));
    unsubs.push(MC.bus.on("loader", () => { if (S.mounted) { renderList(); renderSide(); } }));
    unsubs.push(MC.bus.on("language", () => { if (S.mounted) renderAll(); }));
    renderAll();
    if (bridge.available()) MC.versions.refresh();
    return {
      cleanup() {
        S.mounted = false;
        host.removeEventListener("click", onClick);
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
        renderSide();
      }
      return;
    }
    const btn = e.target.closest("[data-act], [data-ver]");
    if (!btn || !root) return;
    if (btn.dataset.ver) {
      S.selectedId = btn.dataset.ver;
      renderList();
      renderSide();
      return;
    }
    const act = btn.dataset.act;
    if (act === "refresh") {
      if (!bridge.available()) MC.toast(t("err.needDesktop"), "warn");
      else MC.versions.refresh();
    } else if (act === "vanilla") {
      MC.go("download/vanilla");
    } else if (act === "open-dir") {
      openDir();
    } else if (act === "set-launch") {
      if (S.selectedId) MC.setLaunchVersion(S.selectedId);
    } else if (act && act.indexOf("loader:") === 0) {
      const loader = act.slice(7);
      installLoader(loader);
    }
  }

  function openDir() {
    if (!bridge.available()) {
      MC.toast(t("err.needDesktop"), "warn");
      return;
    }
    const id = S.selectedId;
    if (!id) {
      MC.toast(t("versions.selectFirst"), "warn");
      return;
    }
    const ok = bridge.send("open-dir", { kind: "version", versionId: id });
    if (!ok) MC.toast(t("err.needDesktop"), "warn");
  }

  function installLoader(loader) {
    const ld = state.loader;
    if (ld.busy) {
      MC.toast(t("versions.loaderBusy"), "warn");
      return;
    }
    if (S.busy) return;
    if (!S.selectedId) {
      MC.toast(t("versions.selectFirst"), "warn");
      return;
    }
    if (!bridge.available()) {
      MC.toast(t("err.needDesktop"), "warn");
      return;
    }
    S.busy = true;
    state.loader = { busy: true, versionId: S.selectedId, loader: loader, fraction: 0, message: "", phase: "Preparing", done: null, error: null };
    MC.bus.emit("loader");
    const ok = bridge.send("install-loader", { versionId: S.selectedId, loader: loader });
    if (!ok) {
      S.busy = false;
      state.loader = { busy: false, versionId: null, loader: null, fraction: 0, message: "", phase: "", done: null, error: null };
      MC.toast(t("err.needDesktop"), "warn");
      MC.bus.emit("loader");
    }
  }

  function ensureSelection() {
    const list = MC.versions.list();
    if (S.selectedId && list.some((v) => v.id === S.selectedId)) return;
    const launch = state.selectedVersionId;
    if (launch && list.some((v) => v.id === launch)) S.selectedId = launch;
    else S.selectedId = list[0] ? list[0].id : "";
  }

  function renderAll() {
    if (!root) return;
    ensureSelection();
    renderList();
    renderSide();
  }

  function renderList() {
    const box = root && root.querySelector("#vs-list");
    const cnt = root && root.querySelector("#vs-count");
    if (!box) return;
    const list = MC.versions.list();
    if (cnt) cnt.textContent = String(list.length);
    if (!bridge.available()) {
      box.innerHTML =
        '<div class="empty-state">' +
        '<span class="state-ic">' + icon("server", 34) + "</span>" +
        '<div class="empty-title">' + esc(t("err.needDesktop")) + "</div>" +
        '<div class="empty-sub">' + esc(t("err.needDesktopLong")) + "</div>" +
        "</div>";
      return;
    }
    if (state.versions.loading && !list.length) {
      box.innerHTML = '<div class="empty-state"><span class="spinner"></span><div class="empty-sub">' + esc(t("versions.loading")) + "</div></div>";
      return;
    }
    if (state.versions.error && !list.length) {
      box.innerHTML =
        '<div class="empty-state">' +
        '<span class="state-ic">' + icon("alert", 34) + "</span>" +
        '<div class="empty-title">' + esc(t("versions.loadFailed")) + "</div>" +
        '<div class="empty-sub">' + esc(state.versions.error) + "</div>" +
        '<button class="btn btn-primary" type="button" data-act="refresh">' + icon("refresh", 15) + "<span>" + esc(t("common.retry")) + "</span></button>" +
        "</div>";
      return;
    }
    if (!list.length) {
      box.innerHTML =
        '<div class="empty-state">' +
        '<span class="state-ic">' + icon("layers", 34) + "</span>" +
        '<div class="empty-title">' + esc(t("versions.emptyTitle")) + "</div>" +
        '<div class="empty-sub">' + esc(t("versions.emptySub")) + "</div>" +
        '<button class="btn btn-primary" type="button" data-act="vanilla">' + icon("download", 15) + "<span>" + esc(t("versions.getVanilla")) + "</span></button>" +
        "</div>";
      return;
    }
    box.innerHTML = list
      .map((v) => {
        const active = v.id === S.selectedId;
        const launch = v.id === state.selectedVersionId;
        return (
          '<button type="button" class="vs-item' + (active ? " active" : "") + '" data-ver="' + esc(v.id) + '">' +
          '<span class="vs-item-ic">' + icon("cube", 18) + "</span>" +
          '<span class="vs-item-main">' +
          '<span class="vs-item-id">' + esc(v.id) + "</span>" +
          '<span class="vs-item-meta">' + esc(t("vanilla.type." + v.type, { type: v.type })) + (v.loader ? " · " + esc(v.loader) : "") + "</span>" +
          "</span>" +
          '<span class="vs-item-side">' +
          (launch ? '<span class="chip chip-accent">' + icon("play", 10) + "<span>" + esc(t("versions.current")) + "</span></span>" : "") +
          "</span>" +
          "</button>"
        );
      })
      .join("");
  }

  function renderSide() {
    const box = root && root.querySelector("#vs-side");
    if (!box) return;
    const list = MC.versions.list();
    const v = list.find((x) => x.id === S.selectedId);
    if (!v) {
      box.innerHTML =
        '<section class="card"><div class="card-head"><div class="card-title">' + icon("info", 17) + "<span>" + esc(t("versions.detailTitle")) + "</span></div></div>" +
        '<div class="empty-note">' + esc(t("versions.selectFirst")) + "</div></section>";
      return;
    }
    const ld = state.loader;
    const busy = ld.busy;
    const isLaunch = v.id === state.selectedVersionId;
    const favOn = !!(MC.favorites && MC.favorites.has({ type: "version", id: v.id }));
    const loaderBtns = LOADERS.map((l) => {
      const current = String(v.loader || "").toLowerCase() === l.id;
      const disabled = busy || !bridge.available() || !state.versions.loaded;
      return (
        '<button type="button" class="loader-btn' + (current ? " active" : "") + '" data-act="loader:' + l.id + '"' + (disabled ? " disabled" : "") + ">" +
        '<span class="loader-ic">' + icon(l.id === "fabric" ? "puzzle" : l.id === "forge" ? "chip" : "sparkles", 18) + "</span>" +
        '<span class="loader-txt"><span class="loader-name">' + esc(t(l.key)) + "</span>" +
        '<span class="loader-sub">' + esc(current ? t("versions.installedLoader") : t("versions.installLoader")) + "</span></span>" +
        "</button>"
      );
    }).join("");

    let progress = "";
    if (busy && ld.versionId === v.id) {
      const pct = Math.round(MC.misc.clamp(ld.fraction || 0, 0, 1) * 100);
      progress =
        '<div class="progress-card is-active vs-loader-progress">' +
        '<div class="progress-ic">' + icon("puzzle", 20) + "</div>" +
        '<div class="progress-main">' +
        '<div class="progress-top"><span class="progress-title">' + esc(t("versions.installingLoader", { loader: ld.loader || "", version: v.id })) + '</span><span class="progress-pct">' + pct + "%</span></div>" +
        '<div class="progress-track"><div class="progress-fill" style="width:' + Math.max(2, pct) + '%"></div></div>' +
        '<div class="progress-meta"><span class="progress-phase">' + esc(MC.phaseText(ld.phase) || t("versions.installingLoader", { loader: ld.loader || "", version: v.id })) + "</span>" +
        (ld.message ? '<span class="progress-msg" title="' + esc(ld.message) + '">' + esc(ld.message) + "</span>" : "") +
        "</div></div></div>";
    } else if (ld.done && ld.versionId === v.id && !busy) {
      if (ld.done.ok) {
        progress =
          '<div class="progress-done">' +
          '<span class="done-ic ok">' + icon("check", 22) + "</span>" +
          "<div><div class=\"done-title\">" + esc(t("versions.loaderDoneTitle", { loader: ld.done.loader || "" })) + "</div>" +
          '<div class="done-sub">' + esc(t("versions.loaderDoneSub", { version: ld.done.versionIdResult || ld.done.versionId || v.id })) + "</div></div></div>";
      } else {
        progress =
          '<div class="progress-done">' +
          '<span class="done-ic err">' + icon("alert", 22) + "</span>" +
          "<div><div class=\"done-title\">" + esc(t("versions.loaderFailed")) + "</div>" +
          '<div class="done-sub">' + esc(ld.done.error || "") + "</div></div></div>";
      }
    }

    box.innerHTML =
      '<section class="card vs-detail">' +
      '<div class="card-head"><div class="card-title">' + icon("cube", 17) + "<span>" + esc(t("versions.detailTitle")) + "</span></div></div>" +
      '<div class="vs-detail-id">' + esc(v.id) + "</div>" +
      '<div class="vs-detail-chips">' +
      '<span class="chip chip-type chip-' + esc(v.type) + '">' + esc(t("vanilla.type." + v.type, { type: v.type })) + "</span>" +
      (v.loader ? '<span class="chip chip-accent">' + esc(v.loader) + "</span>" : '<span class="chip">' + esc(t("versions.noLoader")) + "</span>") +
      (isLaunch ? '<span class="chip chip-ok">' + icon("play", 10) + "<span>" + esc(t("versions.current")) + "</span></span>" : "") +
      "</div>" +
      '<dl class="kv-list">' +
      "<div><dt>" + esc(t("versions.idLabel")) + "</dt><dd class=\"mono\">" + esc(v.id) + "</dd></div>" +
      (v.inheritsFrom ? "<div><dt>" + esc(t("versions.inheritsFrom")) + "</dt><dd class=\"mono\">" + esc(v.inheritsFrom) + "</dd></div>" : "") +
      "<div><dt>" + esc(t("versions.loaderLabel")) + "</dt><dd>" + esc(v.loader || "—") + "</dd></div>" +
      "</dl>" +
      '<div class="vs-actions">' +
      '<button type="button" class="btn btn-primary btn-block" data-act="set-launch"' + (isLaunch ? " disabled" : "") + ">" + icon("play", 15) + "<span>" + esc(isLaunch ? t("versions.isLaunchVersion") : t("versions.setAsLaunch")) + "</span></button>" +
      '<div class="vs-actions-row">' +
      '<button type="button" class="btn btn-ghost vs-fav-btn' + (favOn ? " is-fav" : "") + '" data-fav-version="' + esc(v.id) + '" title="' + esc(favOn ? t("store.favRemove") : t("store.fav")) + '" aria-pressed="' + (favOn ? "true" : "false") + '">' + icon("star", 15) + "</button>" +
      '<button type="button" class="btn btn-ghost" data-act="open-dir">' + icon("folder", 15) + "<span>" + esc(t("versions.openDir")) + "</span></button>" +
      '<button type="button" class="btn btn-ghost" data-act="refresh">' + icon("refresh", 15) + "<span>" + esc(t("versions.refreshList")) + "</span></button>" +
      "</div>" +
      "</div>" +
      "</section>" +
      '<section class="card vs-loaders">' +
      '<div class="card-head"><div class="card-title">' + icon("puzzle", 17) + "<span>" + esc(t("versions.loadersTitle")) + '</span></div><span class="card-hint">' + esc(t("versions.loadersHint")) + "</span></div>" +
      '<div class="loader-grid">' + loaderBtns + "</div>" +
      progress +
      (busy && ld.versionId !== v.id ? '<div class="hint-line">' + esc(t("versions.otherBusy", { version: ld.versionId || "" })) + "</div>" : "") +
      "</section>";
  }

  MC.pages = MC.pages || {};
  MC.pages["download/versions"] = {
    titleKey: "nav.versions",
    mount,
  };
})();
