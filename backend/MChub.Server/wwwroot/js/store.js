/* MChub download center: shaders, mods/datapacks and modpacks (Modrinth proxy). */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const esc = MC.esc;
  const icon = MC.icon;
  const bridge = MC.bridge;

  const LOADERS = [
    { id: "fabric", label: "Fabric" },
    { id: "forge", label: "Forge" },
    { id: "neoforge", label: "NeoForge" },
    { id: "quilt", label: "Quilt" },
  ];
  const SORTS = [
    { id: "relevance", key: "store.sortRelevance" },
    { id: "downloads", key: "store.sortDownloads" },
    { id: "newest", key: "store.sortNewest" },
  ];

  function safeIcon(url) {
    try {
      return MC.safeUrl(url);
    } catch (e) {
      return "";
    }
  }
  function versionOptions(selected, installedOnly) {
    const installed = MC.versions.list();
    const installedIds = new Set(installed.map((v) => v.id));
    const cat = installedOnly ? [] : ((MC.catalog && MC.catalog.list) || []);
    const opt = (id, label) => '<option value="' + esc(id) + '"' + (id === selected ? " selected" : "") + ">" + esc(label) + "</option>";
    let html = "";
    if (selected && !installedIds.has(selected) && !cat.some((v) => v.id === selected)) {
      html += opt(selected, selected);
    }
    if (installed.length) {
      html += '<optgroup label="' + esc(t("store.groupInstalled")) + '">' +
        installed.map((v) => opt(v.id, v.id + (v.loader ? " · " + v.loader : ""))).join("") + "</optgroup>";
    }
    const rel = cat.filter((v) => v.type === "release" && !installedIds.has(v.id));
    const sn = cat.filter((v) => v.type !== "release" && v.type !== "old_beta" && v.type !== "old_alpha" && !installedIds.has(v.id));
    if (rel.length) {
      html += '<optgroup label="' + esc(t("store.groupAllVersions")) + '">' + rel.map((v) => opt(v.id, v.id)).join("") + "</optgroup>";
    }
    if (sn.length) {
      html += '<optgroup label="' + esc(t("store.groupOtherVersions")) + '">' + sn.map((v) => opt(v.id, v.id)).join("") + "</optgroup>";
    }
    return html;
  }

  function buildParams(base) {
    const q = new URLSearchParams();
    if (base.query) q.set("query", base.query);
    if (base.projectType) q.set("projectType", base.projectType);
    if (base.gameVersion) q.set("gameVersion", base.gameVersion);
    if (base.loader) q.set("loader", base.loader);
    if (base.sort) q.set("sort", base.sort);
    q.set("limit", String(base.limit || 24));
    q.set("offset", String(base.offset || 0));
    return q.toString();
  }
  function normalizeHits(data) {
    const hits = data && Array.isArray(data.hits) ? data.hits : [];
    return {
      hits: hits
        .filter((h) => h && (h.projectId || h.slug))
        .map((h) => ({
          projectId: String(h.projectId || h.slug),
          slug: String(h.slug || h.projectId || ""),
          title: String(h.title || h.slug || "?"),
          description: String(h.description || ""),
          iconUrl: h.iconUrl || h.icon_url || "",
          downloads: Number(h.downloads) || 0,
          author: String(h.author || ""),
          categories: Array.isArray(h.categories) ? h.categories : [],
          projectType: String(h.projectType || ""),
        })),
      total: Number(data && data.totalHits) || hits.length,
    };
  }
  async function searchModrinth(params) {
    return normalizeHits(await MC.api("/api/modrinth/search?" + buildParams(params)));
  }
  async function fetchProjectVersions(projectId, gameVersion, loader) {
    const q = new URLSearchParams();
    if (gameVersion) q.set("gameVersion", gameVersion);
    if (loader) q.set("loader", loader);
    const data = await MC.api("/api/modrinth/project/" + encodeURIComponent(projectId) + "/versions" + (q.toString() ? "?" + q.toString() : ""));
    return Array.isArray(data) ? data : [];
  }
  function primaryFile(version) {
    if (!version || !Array.isArray(version.files) || !version.files.length) return null;
    return version.files.find((f) => f && f.primary) || version.files[0];
  }

  /* ------------------------------------------------------------------ */
  /* Page factory                                                       */
  /* ------------------------------------------------------------------ */
  function createStorePage(kind, opts) {
    opts = opts || {};
    let root = null;
    const unsubs = [];
    const S = {
      mounted: false,
      query: "",
      target: "",
      loader: LOADERS[0].id,
      source: "modrinth",
      sort: "relevance",
      tab: "mod",
      results: [],
      total: 0,
      page: 1,
      loading: false,
      loaded: false,
      error: "",
      searchSeq: 0,
      exporting: false,
      localFiles: [],
      localLoaded: false,
      localLoading: false,
    };
    const job = { busy: false, pid: "", title: "", action: "" };
    const PAGE_SIZE = 24;
    let debounce = null;

    /* Target can be any Minecraft version: an installed one or one from the Mojang manifest. */
    function catalogVersions() {
      const list = (MC.catalog && MC.catalog.list) || [];
      return list.filter((v) => v.type !== "old_beta" && v.type !== "old_alpha");
    }
    function knownVersion(id) {
      if (!id) return false;
      if (MC.versions.list().some((v) => v.id === id)) return true;
      return catalogVersions().some((v) => v.id === id);
    }
    function getTarget() {
      const list = MC.versions.list();
      if (S.target && knownVersion(S.target)) return S.target;
      const launch = MC.state.selectedVersionId;
      if (launch && knownVersion(launch)) return launch;
      if (list[0]) return list[0].id;
      const rel = catalogVersions().find((v) => v.type === "release");
      return rel ? rel.id : "";
    }
    function totalPages() {
      return Math.max(1, Math.ceil((S.total || 0) / PAGE_SIZE));
    }
    function gotoPage(n) {
      const pages = totalPages();
      const p = Math.min(Math.max(1, n | 0), pages);
      if (p === S.page && S.loaded) return;
      S.page = p;
      runSearch(true);
    }

    async function runSearch(keepPage) {
      if (kind === "mods" && S.source === "curseforge") {
        S.loading = false;
        S.error = "";
        S.results = [];
        S.total = 0;
        S.page = 1;
        renderAll();
        return;
      }
      const seq = ++S.searchSeq;
      if (!keepPage) S.page = 1;
      S.loading = true;
      S.error = "";
      renderResults();
      const target = getTarget();
      const offset = (Math.max(1, S.page) - 1) * PAGE_SIZE;
      const params = { query: S.query.trim(), gameVersion: target, sort: S.sort, limit: PAGE_SIZE, offset };
      if (kind === "shader") params.projectType = "shader";
      else if (kind === "modpack") params.projectType = "modpack";
      else {
        params.projectType = S.tab === "mod" ? "mod" : "datapack";
        if (S.tab === "mod") params.loader = S.loader;
      }
      try {
        const res = await searchModrinth(params);
        if (seq !== S.searchSeq) return;
        const pages = Math.max(1, Math.ceil(res.total / PAGE_SIZE));
        if (S.page > pages) {
          S.page = pages;
          S.loading = false;
          return runSearch(true);
        }
        S.results = res.hits;
        S.total = res.total;
        S.loaded = true;
        S.error = "";
      } catch (e) {
        if (seq !== S.searchSeq) return;
        S.results = [];
        S.total = 0;
        S.loaded = true;
        S.error = MC.errText(e);
      }
      S.loading = false;
      renderAll();
    }

    function scheduleSearch() {
      clearTimeout(debounce);
      debounce = setTimeout(() => {
        if (S.mounted) runSearch();
      }, 380);
    }

    function toastError(e) {
      const msg = MC.errText(e);
      MC.toast(msg, "error");
    }

    /* ---------- install: shader / mod / datapack -------------------- */
    async function installFile(projectId, title, dirKind, loader) {
      if (job.busy) {
        MC.toast(t("store.busy"), "warn");
        return;
      }
      if (!bridge.available()) {
        MC.toast(t("err.needDesktop"), "warn");
        return;
      }
      const target = getTarget();
      if (!target) {
        MC.toast(t("store.needVersion"), "warn");
        return;
      }
      job.busy = true;
      job.pid = projectId;
      job.title = title;
      job.action = "file";
      renderResults();
      try {
        const dirRes = await bridge.request(
          "ensure-dir",
          { kind: dirKind, versionId: target, isolation: MC.state.settings.versionIsolation || "isolated" },
          { types: ["dir"], timeout: 15000, rejectOnError: true }
        );
        const dir = (dirRes && dirRes.path) || "";
        if (!dir) throw MC.apiError(t("store.dirFailed"), {});
        const versions = await fetchProjectVersions(projectId, target, loader || "");
        const ver = versions[0];
        const file = primaryFile(ver);
        if (!file || !file.url) throw MC.apiError(t("store.noVersionMatch"), {});
        const dl = await bridge.request(
          "download-file",
          {
            url: file.url,
            dir: dir,
            fileName: file.filename || "",
            sha1: file.sha1 || "",
            speedLimitKb: MC.state.settings.downloadSpeedLimitKb || 0,
          },
          { types: ["download-done"], timeout: 30 * 60 * 1000, rejectOnError: false }
        );
        if (!dl || !dl.ok) throw MC.apiError((dl && dl.error) || t("store.installFailed"), {});
        MC.toast(t("store.installDone", { name: title, version: target }), "success");
      } catch (e) {
        if (e && e.status === 404) MC.toast(t("err.notReady"), "error");
        else toastError(e);
      } finally {
        job.busy = false;
        job.pid = "";
        job.title = "";
        job.action = "";
        if (S.mounted) renderResults();
      }
    }

    /* ---------- install: modpack ------------------------------------ */
    async function installModpack(projectId, title) {
      if (!bridge.available()) {
        MC.toast(t("err.needDesktop"), "warn");
        return;
      }
      if (MC.state.modpack.busy || job.busy) {
        MC.toast(t("store.busy"), "warn");
        return;
      }
      job.busy = true;
      job.pid = projectId;
      job.title = title;
      job.action = "modpack";
      renderResults();
      try {
        const versions = await fetchProjectVersions(projectId, "", "");
        const ver = versions[0];
        const file = primaryFile(ver);
        if (!file || !file.url) throw MC.apiError(t("store.noVersionMatch"), {});
        const ok = bridge.send("import-modpack", {
          url: file.url,
          fileName: file.filename || "",
          sha1: file.sha1 || "",
          packName: title,
          speedLimitKb: MC.state.settings.downloadSpeedLimitKb || 0,
        });
        if (!ok) throw MC.apiError(t("err.needDesktop"), {});
      } catch (e) {
        job.busy = false;
        job.pid = "";
        job.title = "";
        job.action = "";
        if (e && e.status === 404) MC.toast(t("err.notReady"), "error");
        else toastError(e);
        if (S.mounted) renderResults();
      }
    }

    /* ---------- zip import / export --------------------------------- */
    function importZip() {
      if (!bridge.available()) {
        MC.toast(t("err.needDesktop"), "warn");
        return;
      }
      if (MC.state.zip.busy) {
        MC.toast(t("store.busy"), "warn");
        return;
      }
      MC.state.zip.busy = "import";
      MC.bus.emit("zip");
      const ok = bridge.send("import-version-zip", {});
      if (!ok) {
        MC.state.zip.busy = null;
        MC.toast(t("err.needDesktop"), "warn");
        MC.bus.emit("zip");
      }
    }
    function exportZip() {
      if (!bridge.available()) {
        MC.toast(t("err.needDesktop"), "warn");
        return;
      }
      if (MC.state.zip.busy) {
        MC.toast(t("store.busy"), "warn");
        return;
      }
      const installed = MC.versions.list();
      let target = getTarget();
      if (!target || !installed.some((v) => v.id === target)) target = installed[0] ? installed[0].id : "";
      if (!target) {
        MC.toast(t("store.needVersion"), "warn");
        return;
      }
      MC.state.zip.busy = "export";
      MC.bus.emit("zip");
      const ok = bridge.send("export-version-zip", { versionId: target });
      if (!ok) {
        MC.state.zip.busy = null;
        MC.toast(t("err.needDesktop"), "warn");
        MC.bus.emit("zip");
      }
    }

    /* ---------- markup ---------------------------------------------- */
    function targetSelect(cls, installedOnly) {
      const list = MC.versions.list();
      const cat = installedOnly ? [] : catalogVersions();
      let value = getTarget();
      if (installedOnly && (!value || !list.some((v) => v.id === value))) value = list[0] ? list[0].id : "";
      if (!installedOnly && !list.length && !cat.length) {
        const loading = MC.catalog && MC.catalog.loading;
        return '<select class="select ' + (cls || "") + '" disabled><option>' + esc(loading ? t("store.loadingVersions") : t("store.noVersionOption")) + "</option></select>";
      }
      return '<select class="select ' + (cls || "") + '" data-field="target" aria-label="' + esc(t("store.targetVersion")) + '">' + versionOptions(value, installedOnly) + "</select>";
    }
    function loaderSelect() {
      return (
        '<select class="select" data-field="loader" aria-label="' + esc(t("store.loader")) + '">' +
        LOADERS.map((l) => '<option value="' + l.id + '"' + (S.loader === l.id ? " selected" : "") + ">" + esc(l.label) + "</option>").join("") +
        "</select>"
      );
    }
    function sortSelect() {
      return (
        '<select class="select" data-field="sort" aria-label="' + esc(t("store.sort")) + '">' +
        SORTS.map((s) => '<option value="' + s.id + '"' + (S.sort === s.id ? " selected" : "") + ">" + esc(t(s.key)) + "</option>").join("") +
        "</select>"
      );
    }
    function sourceSelect() {
      return (
        '<select class="select" data-field="source" aria-label="' + esc(t("store.source")) + '">' +
        '<option value="modrinth"' + (S.source === "modrinth" ? " selected" : "") + ">" + esc(t("store.sourceModrinth")) + "</option>" +
        '<option value="curseforge"' + (S.source === "curseforge" ? " selected" : "") + ">" + esc(t("store.sourceCurseforge")) + "</option>" +
        "</select>"
      );
    }
    function searchBox() {
      return (
        '<label class="search-box store-search"><span class="search-ic">' + icon("search", 15) + "</span>" +
        '<input type="search" data-field="query" autocomplete="off" value="' + esc(S.query) + '" placeholder="' + esc(t("store.searchPlaceholder")) + '" aria-label="' + esc(t("store.searchPlaceholder")) + '">' +
        "</label>"
      );
    }
    function toolbar() {
      let html = '<div class="store-toolbar">';
      if (kind === "mods") {
        html +=
          '<div class="tabs store-tabs">' +
          '<button type="button" class="tab' + (S.tab === "mod" ? " active" : "") + '" data-act="tab:mod">' + esc(t("store.tabMod")) + "</button>" +
          '<button type="button" class="tab' + (S.tab === "datapack" ? " active" : "") + '" data-act="tab:datapack">' + esc(t("store.tabDatapack")) + "</button>" +
          "</div>";
      }
      html += '<div class="store-filters">';
      html += '<label class="field-inline"><span>' + esc(t("store.targetVersion")) + "</span>" + targetSelect() + "</label>";
      if (kind === "mods" && S.tab === "mod") {
        html += '<label class="field-inline"><span>' + esc(t("store.loader")) + "</span>" + loaderSelect() + "</label>";
      }
      if (kind === "mods") {
        html += '<label class="field-inline"><span>' + esc(t("store.source")) + "</span>" + sourceSelect() + "</label>";
      }
      html += '<label class="field-inline"><span>' + esc(t("store.sort")) + "</span>" + sortSelect() + "</label>";
      html += searchBox();
      html += '<button type="button" class="btn btn-primary" data-act="search">' + icon("search", 15) + "<span>" + esc(t("store.search")) + "</span></button>";
      html += '<button type="button" class="btn btn-ghost" data-act="refresh" title="' + esc(t("store.refresh")) + '">' + icon("refresh", 15) + "<span>" + esc(t("store.refresh")) + "</span></button>";
      html += "</div></div>";
      return html;
    }
    function needVersionHint() {
      if (MC.versions.list().length) return "";
      if (MC.catalog && MC.catalog.loaded && catalogVersions().length) {
        return '<div class="inline-banner info">' + icon("info", 16) + "<span>" + esc(t("store.noInstalledHint")) + "</span></div>";
      }
      return (
        '<div class="inline-banner warn">' + icon("alert", 16) +
        '<span>' + esc(t("store.needVersionHint")) + ' <button type="button" class="link-btn" data-act="go-versions">' + esc(t("store.goVersions")) + "</button></span></div>"
      );
    }
    function targetNote() {
      if (kind === "modpack") return "";
      const target = getTarget();
      if (!target || MC.versions.find(target)) return "";
      return '<div class="inline-banner info">' + icon("info", 16) + "<span>" + esc(t("store.targetNotInstalled", { version: target })) + "</span></div>";
    }
    function hitCard(hit) {
      const busy = job.busy && job.pid === hit.projectId;
      const disabled = job.busy || !bridge.available() || MC.state.modpack.busy;
      const ic = safeIcon(hit.iconUrl);
      const typeIcon = kind === "modpack" ? "package" : kind === "shader" ? "image" : S.tab === "datapack" ? "bookmark" : "puzzle";
      const favType = kind === "modpack" ? "modpack" : kind === "shader" ? "shader" : S.tab === "datapack" ? "datapack" : "mod";
      const favOn = !!(MC.favorites && MC.favorites.has({ type: favType, projectId: hit.projectId }));
      return (
        '<article class="store-card' + (busy ? " is-busy" : "") + '">' +
        '<div class="store-ic">' +
        (ic ? '<img src="' + esc(ic) + '" alt="" loading="lazy" onerror="this.remove()">' : "") +
        '<span class="store-ic-fallback">' + icon(typeIcon, 26) + "</span>" +
        "</div>" +
        '<div class="store-card-main">' +
        '<div class="store-card-title" title="' + esc(hit.title) + '">' + esc(hit.title) + "</div>" +
        '<div class="store-card-author">' + esc(hit.author || "—") + "</div>" +
        '<p class="store-card-desc">' + esc(hit.description || t("store.noDesc")) + "</p>" +
        '<div class="store-card-meta">' +
        '<span class="meta-item">' + icon("download", 12) + "<span>" + esc(MC.fmt.number(hit.downloads)) + "</span></span>" +
        (hit.categories.length ? '<span class="meta-item meta-cats">' + esc(hit.categories.slice(0, 3).join(" · ")) + "</span>" : "") +
        "</div>" +
        "</div>" +
        '<div class="store-card-actions">' +
        '<button type="button" class="btn btn-ghost btn-sm store-fav-btn' + (favOn ? " is-fav" : "") + '" data-fav-project="' + esc(hit.projectId) + '" data-fav-type="' + favType + '" title="' + esc(favOn ? t("store.favRemove") : t("store.fav")) + '" aria-pressed="' + (favOn ? "true" : "false") + '">' + icon("star", 14) + "</button>" +
        '<button type="button" class="btn btn-primary btn-sm" data-act="install" data-pid="' + esc(hit.projectId) + '" data-title="' + esc(hit.title) + '"' + (disabled && !busy ? " disabled" : "") + (busy ? " disabled" : "") + ">" +
        icon(busy ? "refresh" : "download", 14) + "<span>" + esc(busy ? t("store.installing") : t("store.install")) + "</span></button>" +
        "</div>" +
        "</article>"
      );
    }
    function renderResults() {
      const box = root && root.querySelector("#store-results");
      const count = root && root.querySelector("#store-count");
      if (!box) return;
      if (count) {
        count.textContent = S.loaded && !S.loading && !S.error && S.source !== "curseforge" ? t("store.resultsCount", { count: S.total, shown: S.results.length }) : "";
      }
      if (kind === "mods" && S.source === "curseforge") {
        box.innerHTML =
          '<div class="empty-state store-placeholder">' +
          '<span class="state-ic">' + icon("shield", 36) + "</span>" +
          '<div class="empty-title">' + esc(t("store.curseforgeTitle")) + "</div>" +
          '<div class="empty-sub">' + esc(t("store.curseforgeDesc")) + "</div>" +
          "</div>";
        return;
      }
      if (S.loading) {
        box.innerHTML = '<div class="empty-state"><span class="spinner"></span><div class="empty-sub">' + esc(t("store.loading")) + "</div></div>";
        return;
      }
      if (S.error) {
        box.innerHTML =
          '<div class="empty-state">' +
          '<span class="state-ic">' + icon("alert", 34) + "</span>" +
          '<div class="empty-title">' + esc(t("store.searchFailed")) + "</div>" +
          '<div class="empty-sub">' + esc(S.error) + "</div>" +
          '<button type="button" class="btn btn-primary" data-act="search">' + icon("refresh", 15) + "<span>" + esc(t("common.retry")) + "</span></button>" +
          "</div>";
        return;
      }
      if (!S.results.length) {
        box.innerHTML =
          '<div class="empty-state">' +
          '<span class="state-ic">' + icon("search", 34) + "</span>" +
          '<div class="empty-title">' + esc(t("store.noResults")) + "</div>" +
          '<div class="empty-sub">' + esc(t("store.noResultsSub")) + "</div>" +
          "</div>";
        return;
      }
      box.innerHTML = '<div class="store-grid">' + S.results.map(hitCard).join("") + "</div>" + pagerHtml();
    }

    function pagerHtml() {
      if (!S.loaded || S.loading || S.error) return "";
      const pages = totalPages();
      if (S.total <= 0 || pages <= 1) {
        return '<div class="store-pager"><span class="store-page-info">' + esc(t("store.pageInfo", { page: 1, pages: 1 })) + "</span></div>";
      }
      return (
        '<div class="store-pager">' +
        '<button type="button" class="btn btn-ghost btn-sm" data-act="page-prev"' + (S.page <= 1 ? " disabled" : "") + ">" + icon("chevronLeft", 14) + "<span>" + esc(t("store.pagePrev")) + "</span></button>" +
        '<span class="store-page-info">' + esc(t("store.pageInfo", { page: S.page, pages })) + "</span>" +
        '<button type="button" class="btn btn-ghost btn-sm" data-act="page-next"' + (S.page >= pages ? " disabled" : "") + ">" + "<span>" + esc(t("store.pageNext")) + "</span>" + icon("chevronRight", 14) + "</button>" +
        '<span class="store-page-jump">' +
        '<input type="number" min="1" max="' + pages + '" id="store-page-input" value="' + S.page + '" aria-label="' + esc(t("store.pageJump")) + '">' +
        '<button type="button" class="btn btn-ghost btn-sm" data-act="page-go">' + esc(t("store.pageGo")) + "</button>" +
        "</span>" +
        "</div>"
      );
    }

    function modpackPanels() {
      if (kind !== "modpack") return "";
      const mp = MC.state.modpack;
      const zp = MC.state.zip;
      let progressHtml = "";
      if (mp.busy) {
        const pct = Math.round(MC.misc.clamp(mp.fraction || 0, 0, 1) * 100);
        progressHtml =
          '<div class="progress-card is-active">' +
          '<div class="progress-ic">' + icon("package", 20) + "</div>" +
          '<div class="progress-main">' +
          '<div class="progress-top"><span class="progress-title">' + esc(t("store.modpackInstalling")) + '</span><span class="progress-pct">' + pct + "%</span></div>" +
          '<div class="progress-track"><div class="progress-fill" style="width:' + Math.max(2, pct) + '%"></div></div>' +
          '<div class="progress-meta">' + (mp.message ? '<span class="progress-msg">' + esc(mp.message) + "</span>" : "") + "</div>" +
          "</div></div>";
      } else if (mp.result && mp.result.ok) {
        progressHtml =
          '<div class="progress-done">' +
          '<span class="done-ic ok">' + icon("check", 22) + "</span>" +
          "<div><div class=\"done-title\">" + esc(t("store.modpackDoneTitle", { name: mp.result.name || mp.result.versionId })) + "</div>" +
          '<div class="done-sub">' + esc(t("store.modpackDoneSub", { version: mp.result.versionId || "" })) + "</div></div></div>";
      } else if (mp.result && !mp.result.ok && mp.result.error) {
        progressHtml =
          '<div class="progress-done">' +
          '<span class="done-ic err">' + icon("alert", 22) + "</span>" +
          "<div><div class=\"done-title\">" + esc(t("store.modpackFailedTitle")) + "</div>" +
          '<div class="done-sub">' + esc(mp.result.error) + "</div></div></div>";
      }

      let zipHtml = "";
      if (zp.busy === "import") {
        zipHtml = '<div class="inline-banner info"><span class="spinner spinner-sm"></span><span>' + esc(t("store.zipImporting")) + "</span></div>";
      } else if (zp.busy === "export") {
        zipHtml = '<div class="inline-banner info"><span class="spinner spinner-sm"></span><span>' + esc(t("store.zipExporting")) + "</span></div>";
      } else if (zp.result) {
        const r = zp.result;
        if (r.ok) {
          zipHtml =
            '<div class="inline-banner ok">' + icon("check", 16) + "<span>" +
            esc(r.kind === "import" ? t("store.zipImportOk", { version: r.versionId || r.path || "?" }) : t("store.zipExportOk", { path: r.path || "?" })) +
            "</span></div>";
        } else if (!r.cancelled) {
          zipHtml = '<div class="inline-banner err">' + icon("alert", 16) + "<span>" + esc(r.error || t("store.zipFailed")) + "</span></div>";
        }
      }
      const list = MC.versions.list();
      return (
        '<div class="modpack-extra">' +
        '<section class="card mp-card">' +
        '<div class="card-head"><div class="card-title">' + icon("package", 17) + "<span>" + esc(t("store.modpackTitle")) + "</span></div></div>" +
        '<div class="card-body">' +
        '<div class="empty-note">' + esc(t("store.modpackHint")) + "</div>" +
        progressHtml +
        "</div></section>" +
        '<section class="card mp-card">' +
        '<div class="card-head"><div class="card-title">' + icon("layers", 17) + "<span>" + esc(t("store.zipTitle")) + "</span></div></div>" +
        '<div class="card-body">' +
        '<div class="empty-note">' + esc(t("store.zipHint")) + "</div>" +
        '<div class="zip-row">' +
        '<button type="button" class="btn btn-ghost" data-act="import-zip"' + (zp.busy ? " disabled" : "") + ">" + icon("upload", 15) + "<span>" + esc(t("store.zipImport")) + "</span></button>" +
        '<span class="zip-row-sep">' + esc(t("store.zipOr")) + "</span>" +
        (list.length
          ? '<label class="field-inline"><span>' + esc(t("store.zipExportPick")) + "</span>" + targetSelect("", true) + "</label>" +
            '<button type="button" class="btn btn-ghost" data-act="export-zip"' + (zp.busy ? " disabled" : "") + ">" + icon("download", 15) + "<span>" + esc(t("store.zipExport")) + "</span></button>"
          : '<span class="hint-line">' + esc(t("store.needVersionHint")) + "</span>") +
        "</div>" +
        zipHtml +
        "</div></section>" +
        '<section class="card mp-card">' +
        '<div class="card-head"><div class="card-title">' + icon("clock", 17) + "<span>" + esc(t("fav.historyTitle")) + "</span></div></div>" +
        '<div class="card-body">' + (MC.favUI && MC.favUI.packHistoryHtml ? MC.favUI.packHistoryHtml() : "") + "</div></section>" +
        "</div>"
      );
    }

    function pageTitleKey() {
      if (kind === "shader") return "nav.shaders";
      if (kind === "modpack") return "nav.modpacks";
      return "nav.mods";
    }
    function pageSubKey() {
      if (kind === "shader") return "shaders.sub";
      if (kind === "modpack") return "modpacks.sub";
      return "mods.sub";
    }
    function pageEyebrowKey() {
      if (kind === "shader") return "nav.shadersEyebrow";
      if (kind === "modpack") return "nav.modpacksEyebrow";
      return "nav.modsEyebrow";
    }

    function renderAll() {
      if (!root) return;
      root.innerHTML =
        '<div class="page-head">' +
        '<div class="page-head-main">' +
        '<div class="eyebrow">' + esc(t(pageEyebrowKey())) + "</div>" +
        '<h1 class="page-title">' + esc(t(pageTitleKey())) + "</h1>" +
        '<p class="page-sub">' + esc(t(pageSubKey())) + "</p>" +
        "</div>" +
        '<div class="page-actions">' +
        '<button type="button" class="btn btn-ghost" data-act="go-versions">' + icon("layers", 16) + "<span>" + esc(t("nav.versions")) + "</span></button>" +
        "</div>" +
        "</div>" +
        '<div class="store-layout' + (kind === "modpack" ? " store-layout-modpack" : "") + '">' +
        '<section class="card store-main">' +
        toolbar() +
        needVersionHint() +
        targetNote() +
        '<div class="store-count" id="store-count"></div>' +
        '<div id="store-results"></div>' +
        "</section>" +
        (kind === "mods" ? localModsPanel() : "") +
        modpackPanels() +
        "</div>";
      renderResults();
      if (kind === "mods") {
        renderLocalMods();
        loadLocalMods();
      }
    }

    function onClick(e) {
      if (!root) return;
      const favBtn = e.target.closest("[data-fav-project]");
      if (favBtn) {
        toggleProjectFavorite(favBtn);
        return;
      }
      const localFavBtn = e.target.closest("[data-fav-local]");
      if (localFavBtn) {
        toggleLocalFavorite(localFavBtn);
        return;
      }
      const btn = e.target.closest("[data-act]");
      if (!btn || !root) return;
      const act = btn.dataset.act;
      if (act === "search") runSearch();
      else if (act === "refresh") runSearch(true);
      else if (act === "page-prev") gotoPage(S.page - 1);
      else if (act === "page-next") gotoPage(S.page + 1);
      else if (act === "page-go") {
        const input = root && root.querySelector("#store-page-input");
        gotoPage(parseInt((input && input.value) || "1", 10) || 1);
      }
      else if (act === "go-versions") MC.go("download/versions");
      else if (act === "tab:mod" || act === "tab:datapack") {
        S.tab = act.slice(4);
        renderAll();
        if (S.source === "modrinth") runSearch();
      } else if (act === "install") {
        const pid = btn.dataset.pid || "";
        const title = btn.dataset.title || "";
        if (kind === "modpack") installModpack(pid, title);
        else {
          const dirKind = kind === "shader" ? "shaderpacks" : S.tab === "datapack" ? "datapacks" : "mods";
          const loader = kind === "shader" ? "" : S.tab === "datapack" ? "" : S.loader;
          installFile(pid, title, dirKind, loader);
        }
      } else if (act === "import-zip") importZip();
      else if (act === "export-zip") exportZip();
      else if (act === "pack-copy" || act === "pack-reveal" || act === "pack-copy-path" || act === "pack-del") {
        handlePackAct(act, btn.dataset.id || "");
      } else if (act === "pick-local") {
        if (MC.favUI && MC.favUI.pickLocalMod) {
          MC.favUI.pickLocalMod().then(function () {
            if (kind === "mods") loadLocalMods(true);
          });
        }
      } else if (act === "favorite-local") {
        const item = { type: "localmod", path: btn.dataset.path || "", fileName: btn.dataset.name || "", title: btn.dataset.name || "", dirKind: "mods" };
        if (MC.favorites && btn.dataset.path) {
          const added = MC.favorites.toggle(item);
          MC.toast(added ? t("store.favAdded") : t("store.favRemoved"), "success");
          renderLocalMods();
        }
      }
    }

    function toggleProjectFavorite(favBtn) {
      if (!MC.favorites) return;
      const pid = favBtn.dataset.favProject || "";
      const ftype = favBtn.dataset.favType || "mod";
      const hit = S.results.find(function (r) {
        return r.projectId === pid;
      });
      const added = MC.favorites.toggle({
        type: ftype,
        projectId: pid,
        title: hit ? hit.title : pid,
        subtitle: hit ? hit.author || "" : "",
        iconUrl: hit ? hit.iconUrl || "" : "",
        url: hit ? "https://modrinth.com/" + ftype + "/" + (hit.slug || pid) : "",
      });
      MC.toast(added ? t("store.favAdded") : t("store.favRemoved"), "success");
      renderResults();
    }

    function toggleLocalFavorite(btn) {
      if (!MC.favorites) return;
      const added = MC.favorites.toggle({
        type: "localmod",
        path: btn.dataset.path || "",
        fileName: btn.dataset.name || "",
        title: btn.dataset.name || "",
        dirKind: "mods",
      });
      MC.toast(added ? t("store.favAdded") : t("store.favRemoved"), "success");
      renderLocalMods();
    }

    function handlePackAct(act, id) {
      const rec = MC.favUI && MC.favUI.findPack ? MC.favUI.findPack(id) : null;
      if (!rec) return;
      if (act === "pack-copy" && MC.favUI) MC.favUI.copyZip(rec);
      else if (act === "pack-reveal" && MC.favUI) MC.favUI.revealPack(rec);
      else if (act === "pack-copy-path" && MC.favUI) MC.favUI.copyPath(rec);
      else if (act === "pack-del" && MC.packHistory) {
        MC.packHistory.remove(id);
        renderAll();
      }
    }

    /* ---------------- local mods (installed files on disk) ---------------- */
    function localModsPanel() {
      if (kind !== "mods") return "";
      return (
        '<section class="card store-local">' +
        '<div class="card-head"><div class="card-title">' +
        icon("cube", 17) +
        "<span>" +
        esc(t("store.localTitle")) +
        "</span>" +
        '<span class="chip" id="local-mods-count"></span></div>' +
        '<button type="button" class="btn btn-ghost btn-sm" data-act="pick-local">' +
        icon("plus", 14) +
        "<span>" +
        esc(t("store.localPick")) +
        "</span></button></div>" +
        '<div class="card-body">' +
        '<div class="empty-note">' +
        esc(t("store.localHint")) +
        "</div>" +
        '<div id="local-mods-list"></div>' +
        "</div></section>"
      );
    }

    function renderLocalMods() {
      const box = root && root.querySelector("#local-mods-list");
      const count = root && root.querySelector("#local-mods-count");
      if (!box) return;
      if (count) count.textContent = S.localFiles.length ? String(S.localFiles.length) : "";
      if (!bridge.available()) {
        box.innerHTML = '<div class="empty-note">' + esc(t("fav.noDesktop")) + "</div>";
        return;
      }
      if (!S.localLoaded) {
        box.innerHTML = '<div class="empty-state"><span class="spinner"></span><div class="empty-sub">' + esc(t("common.loading")) + "</div></div>";
        return;
      }
      if (!S.localFiles.length) {
        box.innerHTML = '<div class="empty-note">' + esc(t("store.localEmpty")) + "</div>";
        return;
      }
      let html = '<div class="local-mod-list">';
      S.localFiles.forEach(function (f) {
        const on = MC.favorites && MC.favorites.has({ type: "localmod", path: f.path });
        html +=
          '<div class="local-mod-item">' +
          '<span class="local-mod-ic">' +
          icon("cube", 15) +
          "</span>" +
          '<div class="local-mod-main"><div class="local-mod-name">' +
          esc(f.name) +
          '</div><div class="local-mod-sub">' +
          esc(f.versionId || "—") +
          (f.size ? " · " + MC.fmt.bytes(f.size) : "") +
          "</div></div>" +
          '<button type="button" class="btn btn-ghost btn-sm store-fav-btn' +
          (on ? " is-fav" : "") +
          '" data-fav-local="1" data-path="' +
          esc(f.path || "") +
          '" data-name="' +
          esc(f.name || "") +
          '" title="' +
          esc(on ? t("store.favRemove") : t("store.fav")) +
          '" aria-pressed="' +
          (on ? "true" : "false") +
          '">' +
          icon("star", 14) +
          "</button>" +
          "</div>";
      });
      html += "</div>";
      box.innerHTML = html;
    }

    function loadLocalMods(force) {
      if (kind !== "mods") return;
      if (!bridge.available()) {
        S.localLoaded = true;
        renderLocalMods();
        return;
      }
      if (S.localLoading && !force) return;
      S.localLoading = true;
      bridge
        .request("list-local-files", { dirKind: "mods" }, { types: ["local-files"], timeout: 60000, rejectOnError: false })
        .then(function (res) {
          S.localFiles = res && Array.isArray(res.files) ? res.files : [];
        })
        .catch(function () {
          S.localFiles = [];
        })
        .then(function () {
          S.localLoading = false;
          S.localLoaded = true;
          renderLocalMods();
        });
    }
    function onChange(e) {
      const elx = e.target;
      if (!elx || !elx.dataset || !elx.dataset.field) return;
      const f = elx.dataset.field;
      const v = elx.value;
      if (f === "target") {
        S.target = v;
        renderAll();
        runSearch();
      } else if (f === "loader") {
        S.loader = v || "fabric";
        runSearch();
      } else if (f === "sort") {
        S.sort = v || "relevance";
        runSearch();
      } else if (f === "source") {
        S.source = v || "modrinth";
        renderAll();
        if (S.source === "modrinth") runSearch();
      }
    }
    function onInput(e) {
      const elx = e.target;
      if (!elx || !elx.dataset || elx.dataset.field !== "query") return;
      S.query = elx.value || "";
      scheduleSearch();
    }
    function onKey(e) {
      if (e.key === "Enter" && e.target && e.target.dataset && e.target.dataset.field === "query") {
        e.preventDefault();
        clearTimeout(debounce);
        runSearch();
      }
    }

    function mount(host) {
      root = host;
      S.mounted = true;
      S.target = getTarget();
      host.addEventListener("click", onClick);
      host.addEventListener("change", onChange);
      host.addEventListener("input", onInput);
      host.addEventListener("keydown", onKey);
      unsubs.push(MC.bus.emitSafe ? () => {} : () => {});
      unsubs.push(MC.bus.on("versions", () => {
        if (!S.mounted) return;
        S.target = getTarget();
        S.localLoaded = false;
        renderAll();
        if (S.loaded) runSearch();
      }));
      unsubs.push(MC.bus.on("language", () => { if (S.mounted) renderAll(); }));
      unsubs.push(MC.bus.on("modpack", () => {
        if (!S.mounted) return;
        if (!MC.state.modpack.busy && job.action === "modpack") {
          job.busy = false;
          job.pid = "";
          job.title = "";
          job.action = "";
        }
        renderAll();
        if (!MC.state.modpack.busy && kind === "modpack" && !S.loading) runSearch();
      }));
      unsubs.push(MC.bus.on("zip", () => { if (S.mounted) renderAll(); }));
      unsubs.push(MC.bus.on("packhistory", () => { if (S.mounted && kind === "modpack") renderAll(); }));
      unsubs.push(MC.bus.on("favorites", () => {
        if (!S.mounted) return;
        renderResults();
        if (kind === "mods") renderLocalMods();
      }));
      renderAll();
      if (bridge.available() && !MC.state.versions.loaded) MC.versions.refresh();
      if (MC.catalog) {
        if (!MC.catalog.loaded && !MC.catalog.loading) MC.catalog.load();
        unsubs.push(MC.bus.on("catalog", () => {
          if (!S.mounted) return;
          const prev = S.target;
          S.target = S.target || getTarget();
          renderAll();
          if (!S.loaded || (S.target && S.target !== prev && !prev)) runSearch();
        }));
      }
      runSearch();
      return {
        cleanup() {
          S.mounted = false;
          clearTimeout(debounce);
          host.removeEventListener("click", onClick);
          host.removeEventListener("change", onChange);
          host.removeEventListener("input", onInput);
          host.removeEventListener("keydown", onKey);
          unsubs.splice(0).forEach((fn) => fn());
          root = null;
        },
      };
    }

    return { titleKey: pageTitleKey(), mount };
  }

  MC.pages = MC.pages || {};
  MC.pages["download/shaders"] = createStorePage("shader");
  MC.pages["download/mods"] = createStorePage("mods");
  MC.pages["download/modpacks"] = createStorePage("modpack");
})();
