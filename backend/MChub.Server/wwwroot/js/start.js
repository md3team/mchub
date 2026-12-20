/* MChub start page: widget canvas, version dock, MC account row and launch button. */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const esc = MC.esc;
  const icon = MC.icon;
  const state = MC.state;
  const bridge = MC.bridge;

  let root = null;
  let unsubs = [];
  let canvasRender = null;
  let canvasHost = null;
  let versionMenuOpen = false;
  let accountMenuOpen = false;

  const USER_RE = /^[A-Za-z0-9_]{3,16}$/;

  function installed() {
    return state.versions.installed || [];
  }
  function selectedVersion() {
    const list = installed();
    const id = state.selectedVersionId;
    return list.find((v) => v.id === id) || null;
  }
  function hasShell() {
    return bridge.available();
  }
  function mcFaceSvg() {
    const colors = { H: "#3b2a1c", S: "#c99a6b", W: "#ffffff", E: "#3d4a9c", D: "#8a5a3c" };
    const rows = ["HHHHHHHH", "HHHHHHHH", "HSSSSSSH", "SSSSSSSS", "SWESSEWS", "SSSSSSSS", "SSSDDDSS", "SSSSSSSS"];
    let rects = "";
    for (let y = 0; y < rows.length; y++) {
      for (let x = 0; x < rows[y].length; x++) {
        rects += '<rect x="' + x + '" y="' + y + '" width="1" height="1" fill="' + colors[rows[y][x]] + '"/>';
      }
    }
    return '<svg class="mc-face-svg" viewBox="0 0 8 8" shape-rendering="crispEdges" aria-hidden="true">' + rects + "</svg>";
  }

  /* ------------------------------------------------------------------ */
  /* Widgets                                                            */
  /* ------------------------------------------------------------------ */
  function renderWidgets() {
    if (!root || !canvasHost) return;
    if (canvasRender && typeof canvasRender.cleanup === "function") {
      try {
        canvasRender.cleanup();
      } catch (e) {
        /* ignore */
      }
    }
    canvasRender = MC.widgetRender.renderCanvas(canvasHost);
  }

  /* ------------------------------------------------------------------ */
  /* MC account (offline)                                               */
  /* ------------------------------------------------------------------ */
  function renderAccount() {
    if (!root) return;
    const box = root.querySelector("#st-account");
    if (!box) return;
    const name = state.mcAccount.username || "";
    const type = state.mcAccount.type || "offline";
    const tag = type === "official" ? t("start.officialTag") : type === "authlib" ? t("start.authlibTag") : t("start.offlineTag");
    box.innerHTML =
      '<button class="start-account-btn" type="button" id="st-mc-account" aria-haspopup="true" aria-expanded="' + (accountMenuOpen ? "true" : "false") + '" title="' + esc(t("start.editAccount")) + '">' +
      '<span class="mc-face">' + mcFaceSvg() + "</span>" +
      '<span class="mc-name">' + esc(name || t("start.noUsername")) + "</span>" +
      '<span class="mc-caret">' + icon("chevronDown", 15) + "</span>" +
      '<span class="mc-tag">' + esc(tag) + "</span>" +
      "</button>" +
      '<div class="start-menu start-account-menu" id="st-account-menu"' + (accountMenuOpen ? "" : " hidden") + ">" +
      '<button class="start-menu-item" type="button" data-acct="edit">' + icon("edit", 15) + "<span>" + esc(t("start.editAccount")) + "</span></button>" +
      '<button class="start-menu-item is-soon" type="button" data-soon="official">' + icon("shield", 15) + "<span>" + esc(t("start.microsoft")) + "</span></button>" +
      '<button class="start-menu-item is-soon" type="button" data-soon="authlib">' + icon("key", 15) + "<span>" + esc(t("start.authlib")) + "</span></button>" +
      "</div>";
  }
  function editAccount() {
    MC.dialog({
      title: esc(t("start.editAccountTitle")),
      body:
        '<div class="form-field"><label class="label" for="st-username-input">' + esc(t("start.usernameLabel")) + "</label>" +
        '<input class="input" id="st-username-input" maxlength="16" autocomplete="off" spellcheck="false" placeholder="' +
        esc(t("start.usernamePlaceholder")) + '" value="' + esc(state.mcAccount.username || "") + '">' +
        '<p class="hint">' + esc(t("start.usernameRule")) + "</p></div>",
      actions: [
        { label: t("common.cancel") },
        {
          label: t("common.save"),
          variant: "primary",
          onClick: ({ box }) => {
            const input = box.querySelector("#st-username-input");
            const value = (input.value || "").trim();
            if (!USER_RE.test(value)) {
              MC.toast(t("start.usernameInvalid"), "warn");
              input.focus();
              return false;
            }
            state.mcAccount = { type: "offline", username: value };
            state.mcAccountSaved = true;
            MC.ls.set("mchub.mcaccount.v1", state.mcAccount);
            MC.bus.emit("mcaccount");
            MC.syncConfig();
            MC.toast(t("start.usernameSaved", { name: value }), "success");
            return true;
          },
        },
      ],
    });
  }

  /* ------------------------------------------------------------------ */
  /* Version dock + launch button                                       */
  /* ------------------------------------------------------------------ */
  function launchState() {
    const g = state.game;
    if (g.running) return { kind: "running", label: t("start.stopGame"), icon: "stop", cls: "btn-danger" };
    if (g.starting) return { kind: "starting", label: t("start.launching"), icon: "play", cls: "btn-primary", busy: true };
    return { kind: "launch", label: t("start.launch"), icon: "play", cls: "btn-primary" };
  }
  function renderLaunch() {
    if (!root) return;
    const box = root.querySelector("#st-launch");
    if (!box) return;
    const list = installed();
    const launch = launchState();
    const video = state.versions;
    const noVersions = video.loaded && list.length === 0;
    if (noVersions) {
      box.innerHTML =
        '<button class="btn btn-primary start-launch-btn" type="button" id="st-download-btn">' +
        icon("download", 20) + "<span>" + esc(t("start.downloadGame")) + "</span></button>";
      return;
    }
    const disabled = launch.busy;
    box.innerHTML =
      '<button class="btn ' + launch.cls + ' start-launch-btn" type="button" id="st-launch-btn" data-kind="' + launch.kind + '"' +
      (disabled ? " disabled" : "") + ">" +
      '<span class="' + (launch.busy ? "spin" : "") + '">' + icon(launch.icon, 20) + "</span>" +
      "<span>" + esc(launch.label) + "</span></button>";
  }
  function renderVersion() {
    if (!root) return;
    const box = root.querySelector("#st-version");
    if (!box) return;
    const list = installed();
    const sel = selectedVersion();
    const video = state.versions;
    const noText = video.loading ? t("start.loadingVersions") : t("start.noVersion");

    let menu = "";
    if (!list.length) {
      menu += '<div class="start-menu-empty">' + esc(noText) + "</div>";
    } else {
      menu += list
        .map(
          (v) =>
            '<button class="start-menu-item' + (v.id === state.selectedVersionId ? " is-current" : "") + '" type="button" data-pick-version="' + esc(v.id) + '">' +
            icon(v.id === state.selectedVersionId ? "check" : "cube", 15) +
            '<span class="sm-name">' + esc(v.id) + "</span>" +
            (v.loader ? '<span class="chip chip-loader sm-chip">' + esc(String(v.loader)) + "</span>" : "") +
            "</button>"
        )
        .join("");
    }
    menu +=
      '<div class="start-menu-sep"></div>' +
      '<button class="start-menu-item" type="button" data-go-manage="1">' + icon("layers", 15) + "<span>" + esc(t("start.manageVersions")) + "</span></button>";

    box.innerHTML =
      '<button class="sv-pick" type="button" id="st-version-pick" aria-haspopup="true" aria-expanded="' + (versionMenuOpen ? "true" : "false") + '">' +
      '<span class="sv-icon">' + icon("cube", 19) + "</span>" +
      '<span class="sv-name">minecraft <span class="sv-id">' + esc(sel ? sel.id : noText) + "</span></span>" +
      '<span class="sv-caret">' + icon(versionMenuOpen ? "chevronUp" : "chevronDown", 14) + "</span>" +
      "</button>" +
      '<button class="sv-manage" type="button" id="st-manage-btn">' + icon("layers", 15) + "<span>" + esc(t("start.manageVersions")) + "</span>" + icon("grip", 14) + "</button>" +
      '<div class="start-menu start-version-menu" id="st-version-menu"' + (versionMenuOpen ? "" : " hidden") + ">" + menu + "</div>";
    renderLaunch();
  }

  function doLaunch() {
    if (!hasShell()) {
      MC.toast(t("err.needDesktopLong"), "warn");
      return;
    }
    const sel = selectedVersion();
    if (!sel) {
      MC.toast(t("start.launchNeedVersion"), "warn");
      versionMenuOpen = true;
      accountMenuOpen = false;
      renderVersion();
      return;
    }
    const name = (state.mcAccount.username || "").trim();
    if (!USER_RE.test(name)) {
      MC.toast(t("start.launchNeedUsername"), "warn");
      editAccount();
      return;
    }
    const s = state.settings;
    const payload = {
      versionId: sel.id,
      username: name,
      memoryMb: Math.round((Number(s.memoryGb) || 4) * 1024),
      isolation: s.versionIsolation || "isolated",
      speedLimitKb: Math.max(0, Math.round(Number(s.downloadSpeedLimitKb) || 0)),
    };
    state.game.starting = true;
    state.game.stopping = false;
    state.game.message = t("start.launching");
    state.game.log = "";
    MC.bus.emit("game");
    const ok = bridge.send("launch", payload);
    if (!ok) {
      state.game.starting = false;
      state.game.message = "";
      MC.toast(t("err.needDesktopLong"), "warn");
      MC.bus.emit("game");
    }
  }
  function doStop() {
    if (!hasShell()) {
      MC.toast(t("err.needDesktopLong"), "warn");
      return;
    }
    if (state.game.stopping) return;
    state.game.stopping = true;
    state.game.message = t("start.stopping");
    MC.bus.emit("game");
    const ok = bridge.send("stop-game", {});
    if (!ok) {
      state.game.stopping = false;
      state.game.message = "";
      MC.bus.emit("game");
      MC.toast(t("err.needDesktopLong"), "warn");
    }
  }

  /* ------------------------------------------------------------------ */
  /* Render / events                                                    */
  /* ------------------------------------------------------------------ */
  function skeleton() {
    root.innerHTML =
      '<div class="start-stage">' +
      '<div class="start-canvas-wrap">' +
      '<div id="st-widgets" class="widget-canvas start-canvas"></div>' +
      '<div class="start-version" id="st-version"></div>' +
      "</div>" +
      '<div class="start-bottom">' +
      '<div class="start-account" id="st-account"></div>' +
      '<div class="start-launch" id="st-launch"></div>' +
      "</div>" +
      "</div>";
    canvasHost = root.querySelector("#st-widgets");
    renderWidgets();
    renderAccount();
    renderVersion();
  }

  function closeMenus() {
    if (!versionMenuOpen && !accountMenuOpen) return;
    versionMenuOpen = false;
    accountMenuOpen = false;
    if (root) {
      renderAccount();
      renderVersion();
    }
  }

  function onClick(e) {
    if (e.target.closest("#st-version-pick")) {
      versionMenuOpen = !versionMenuOpen;
      accountMenuOpen = false;
      renderAccount();
      renderVersion();
      return;
    }
    const pick = e.target.closest("[data-pick-version]");
    if (pick) {
      versionMenuOpen = false;
      MC.setLaunchVersion(pick.getAttribute("data-pick-version"), { silent: true });
      renderVersion();
      return;
    }
    if (e.target.closest("[data-go-manage]") || e.target.closest("#st-manage-btn")) {
      versionMenuOpen = false;
      renderVersion();
      MC.go("download/versions");
      return;
    }
    if (e.target.closest("#st-download-btn")) {
      MC.go("download/vanilla");
      return;
    }
    if (e.target.closest("#st-mc-account")) {
      accountMenuOpen = !accountMenuOpen;
      versionMenuOpen = false;
      renderAccount();
      renderVersion();
      return;
    }
    if (e.target.closest('[data-acct="edit"]')) {
      accountMenuOpen = false;
      renderAccount();
      editAccount();
      return;
    }
    const soon = e.target.closest("[data-soon]");
    if (soon) {
      const kind = soon.getAttribute("data-soon");
      MC.toast(kind === "official" ? t("start.officialSoon") : t("start.authlibSoon"), "info");
      closeMenus();
      return;
    }
    const launchBtn = e.target.closest("#st-launch-btn");
    if (launchBtn) {
      if (launchBtn.getAttribute("data-kind") === "running") doStop();
      else doLaunch();
      return;
    }
    if ((versionMenuOpen || accountMenuOpen) && !e.target.closest(".start-menu") && !e.target.closest("#st-version") && !e.target.closest("#st-account")) {
      closeMenus();
    }
  }

  function mount(host) {
    root = host;
    versionMenuOpen = false;
    accountMenuOpen = false;
    skeleton();
    if (!state.versions.loaded && !state.versions.loading) MC.versions.refresh();
    host.addEventListener("click", onClick);

    unsubs = [
      MC.bus.on("versions", () => {
        if (root) renderVersion();
      }),
      MC.bus.on("game", () => {
        if (root) renderVersion();
      }),
      MC.bus.on("mcaccount", () => {
        if (root) renderAccount();
      }),
      MC.bus.on("widgets", () => {
        if (root) renderWidgets();
      }),
      MC.bus.on("language", () => {
        /* page is remounted by chrome on language change */
      }),
    ];

    return {
      cleanup() {
        host.removeEventListener("click", onClick);
        unsubs.splice(0).forEach((fn) => {
          try {
            fn();
          } catch (e) {
            /* ignore */
          }
        });
        if (canvasRender && typeof canvasRender.cleanup === "function") {
          try {
            canvasRender.cleanup();
          } catch (e) {
            /* ignore */
          }
        }
        canvasRender = null;
        canvasHost = null;
        root = null;
      },
    };
  }

  MC.pages = MC.pages || {};
  MC.pages["start"] = { titleKey: "nav.start", mount: mount };
})();
