/* MChub favorites (versions / online projects / local mods) + modpack import-export history. */
(function () {
  "use strict";
  const MC = window.MC;
  if (!MC) return;
  const el = MC.el;
  const icon = MC.icon;
  const t = MC.t;
  const ls = MC.ls;
  const bus = MC.bus;
  const bridge = MC.bridge;

  const FAV_KEY = "mchub.favorites.v1";
  const PACK_KEY = "mchub.packhistory.v1";
  const FAV_LIMIT = 400;
  const PACK_LIMIT = 80;
  const FOLDER_LIMIT = 40;
  const TYPES = ["version", "mod", "shader", "datapack", "modpack", "localmod"];

  function clean(v, max) {
    return String(v == null ? "" : v).trim().slice(0, max || 200);
  }
  function pad2(n) {
    return n < 10 ? "0" + n : String(n);
  }
  function when(at) {
    const d = new Date(Number(at) || Date.now());
    return d.getMonth() + 1 + "/" + d.getDate() + " " + pad2(d.getHours()) + ":" + pad2(d.getMinutes());
  }
  function itemKey(it) {
    if (!it || typeof it !== "object") return "";
    const type = String(it.type || "");
    if (type === "version") return "version:" + clean(it.id, 80);
    if (type === "localmod") return "localmod:" + clean(it.path, 400).toLowerCase();
    return type + ":" + clean(it.projectId || it.id, 80);
  }
  function normalizeItem(it) {
    if (!it || typeof it !== "object" || TYPES.indexOf(it.type) < 0) return null;
    const out = {
      type: it.type,
      title: clean(it.title || it.name || it.id || it.projectId || it.fileName, 160),
      addedAt: Number(it.addedAt) || Date.now(),
    };
    if (it.type === "version") {
      out.id = clean(it.id, 80);
    } else if (it.type === "localmod") {
      out.path = String(it.path || "");
      out.fileName = clean(it.fileName || it.name, 200);
      out.dirKind = clean(it.dirKind || "mods", 30);
    } else {
      out.projectId = clean(it.projectId || it.id, 80);
      out.subtitle = clean(it.subtitle || it.author, 120);
      out.iconUrl = clean(it.iconUrl, 500);
      out.url = clean(it.url, 500);
    }
    if (it.folderId) out.folderId = clean(it.folderId, 40);
    out.key = itemKey(out);
    if (!out.key || out.key.slice(-1) === ":") return null;
    if (!out.title) out.title = out.type === "version" ? out.id : (out.fileName || out.projectId || out.key);
    return out;
  }
  function normalizeStore(src) {
    const items = [];
    const seen = {};
    (Array.isArray(src && src.items) ? src.items : []).forEach(function (it) {
      const n = normalizeItem(it);
      if (!n || seen[n.key] || items.length >= FAV_LIMIT) return;
      seen[n.key] = true;
      items.push(n);
    });
    const folders = [];
    const fseen = {};
    (Array.isArray(src && src.folders) ? src.folders : []).forEach(function (f) {
      if (!f || typeof f !== "object") return;
      const id = clean(f.id, 40);
      const name = clean(f.name, 30);
      if (!id || !name || fseen[id] || folders.length >= FOLDER_LIMIT) return;
      fseen[id] = true;
      folders.push({ id: id, name: name });
    });
    return { items: items, folders: folders, updatedAt: Number(src && src.updatedAt) || 0 };
  }
  function loadStore() {
    const raw = ls.get(FAV_KEY, null);
    if (!raw || typeof raw !== "object") return { items: [], folders: [], updatedAt: 0 };
    return normalizeStore(raw);
  }

  let store = loadStore();
  let pushTimer = null;
  let syncing = false;

  function hasToken() {
    return !!ls.getRaw("mchub.token", "");
  }
  function persist() {
    store.updatedAt = Date.now();
    ls.set(FAV_KEY, store);
  }
  function commit() {
    persist();
    bus.emit("favorites");
    if (hasToken()) {
      clearTimeout(pushTimer);
      pushTimer = setTimeout(syncPush, 900);
    }
  }
  function snapshot() {
    return { items: store.items, folders: store.folders, updatedAt: store.updatedAt };
  }
  function syncPush() {
    if (!hasToken() || syncing) return Promise.resolve();
    syncing = true;
    return MC.api("/api/me/favorites", { method: "PUT", body: { data: snapshot() } })
      .catch(function (e) {
        console.warn("[favorites] sync push failed", e);
      })
      .then(function () {
        syncing = false;
      });
  }
  function syncPull() {
    if (!hasToken() || syncing) return Promise.resolve();
    return MC.api("/api/me/favorites")
      .then(function (res) {
        const server = res && res.data && typeof res.data === "object" ? res.data : null;
        const serverAt = Number(server && server.updatedAt) || 0;
        if (server && serverAt > (store.updatedAt || 0)) {
          store = normalizeStore({ items: server.items, folders: server.folders, updatedAt: serverAt });
          ls.set(FAV_KEY, store);
          bus.emit("favorites");
        } else if (!server || (store.updatedAt || 0) > serverAt) {
          syncPush();
        }
      })
      .catch(function (e) {
        console.warn("[favorites] sync pull failed", e);
      });
  }

  function add(it) {
    const n = normalizeItem(it);
    if (!n) return null;
    const exists = store.items.find(function (x) {
      return x.key === n.key;
    });
    if (exists) return exists;
    if (itemsAtLimit()) {
      MC.toast(t("fav.limit"), "warn");
      return null;
    }
    store.items.unshift(n);
    commit();
    return n;
  }
  function itemsAtLimit() {
    return store.items.length >= FAV_LIMIT;
  }
  function remove(key) {
    const i = store.items.findIndex(function (x) {
      return x.key === key;
    });
    if (i < 0) return null;
    const removed = store.items.splice(i, 1)[0];
    commit();
    return removed;
  }
  function has(it) {
    const n = normalizeItem(it);
    return !!n && store.items.some(function (x) {
      return x.key === n.key;
    });
  }
  function toggle(it) {
    const n = normalizeItem(it);
    if (!n) return false;
    const i = store.items.findIndex(function (x) {
      return x.key === n.key;
    });
    if (i >= 0) {
      store.items.splice(i, 1);
      commit();
      return false;
    }
    if (itemsAtLimit()) {
      MC.toast(t("fav.limit"), "warn");
      return true;
    }
    store.items.unshift(n);
    commit();
    return true;
  }

  function typeLabel(type) {
    return t("fav.type." + type, { type: String(type || "") });
  }
  function iconName(type) {
    if (type === "version") return "layers";
    if (type === "mod") return "puzzle";
    if (type === "shader") return "sparkles";
    if (type === "datapack") return "bookmark";
    if (type === "modpack") return "package";
    if (type === "localmod") return "cube";
    return "star";
  }
  function typeRoute(type) {
    if (type === "shader") return "download/shaders";
    if (type === "modpack") return "download/modpacks";
    if (type === "mod" || type === "datapack" || type === "localmod") return "download/mods";
    return "download/versions";
  }

  const favorites = (MC.favorites = {
    TYPES: TYPES.slice(),
    keyOf: itemKey,
    all: function () {
      return store.items.slice();
    },
    folders: function () {
      return store.folders.slice();
    },
    count: function () {
      return store.items.length;
    },
    has: has,
    add: add,
    remove: remove,
    toggle: toggle,
    move: function (key, folderId) {
      const it = store.items.find(function (x) {
        return x.key === key;
      });
      if (!it) return false;
      if (folderId && !store.folders.some(function (f) {
        return f.id === folderId;
      })) return false;
      if (folderId) it.folderId = folderId;
      else delete it.folderId;
      commit();
      return true;
    },
    addFolder: function (name) {
      const n = clean(name, 30);
      if (!n || store.folders.some(function (f) {
        return f.name === n;
      })) return null;
      const f = { id: "f" + Date.now().toString(36) + Math.random().toString(36).slice(2, 6), name: n };
      store.folders.push(f);
      commit();
      return f;
    },
    removeFolder: function (id) {
      const i = store.folders.findIndex(function (f) {
        return f.id === id;
      });
      if (i < 0) return false;
      store.folders.splice(i, 1);
      store.items.forEach(function (it) {
        if (it.folderId === id) delete it.folderId;
      });
      commit();
      return true;
    },
    syncNow: function () {
      return hasToken() ? syncPull() : Promise.resolve();
    },
    typeLabel: typeLabel,
    iconName: iconName,
  });
  bus.on("auth", function () {
    if (MC.state && MC.state.user) setTimeout(syncPull, 400);
  });
  if (hasToken()) setTimeout(syncPull, 800);

  /* ------------------------------------------------------------------ */
  /* Modpack import/export history                                      */
  /* ------------------------------------------------------------------ */
  function normalizePack(rec) {
    if (!rec || typeof rec !== "object") return null;
    const kind = rec.kind === "export" ? "export" : rec.kind === "modpack" ? "modpack" : "import";
    const out = {
      id: clean(rec.id, 40) || "",
      kind: kind,
      name: clean(rec.name || rec.versionId, 160),
      versionId: clean(rec.versionId, 120),
      zipPath: String(rec.zipPath || ""),
      versionDir: String(rec.versionDir || ""),
      at: Number(rec.at) || Date.now(),
    };
    if (!out.name) out.name = out.versionId || "?";
    return out;
  }
  function loadPacks() {
    const raw = ls.get(PACK_KEY, null);
    if (!Array.isArray(raw)) return [];
    return raw.map(normalizePack).filter(Boolean).slice(0, PACK_LIMIT);
  }
  let packs = loadPacks();
  function savePacks() {
    ls.set(PACK_KEY, packs);
    bus.emit("packhistory");
  }
  function recordPack(rec) {
    const n = normalizePack(rec);
    if (!n) return null;
    n.at = Date.now();
    const dup = packs.find(function (p) {
      return p.kind === n.kind && p.versionId === n.versionId && p.zipPath === n.zipPath && Math.abs((p.at || 0) - n.at) < 8000;
    });
    if (dup) return dup;
    n.id = "p" + Date.now().toString(36) + Math.random().toString(36).slice(2, 6);
    packs.unshift(n);
    if (packs.length > PACK_LIMIT) packs.length = PACK_LIMIT;
    savePacks();
    return n;
  }
  function removePack(id) {
    const i = packs.findIndex(function (p) {
      return p.id === id;
    });
    if (i < 0) return false;
    packs.splice(i, 1);
    savePacks();
    return true;
  }
  function findPack(id) {
    return packs.find(function (p) {
      return p.id === id;
    }) || null;
  }

  const packHistory = (MC.packHistory = {
    list: function () {
      return packs.slice();
    },
    record: recordPack,
    remove: removePack,
    clear: function () {
      packs = [];
      savePacks();
    },
    kindLabel: function (kind) {
      return t("fav.kind." + kind);
    },
  });

  /* ------------------------------------------------------------------ */
  /* Pack history actions                                               */
  /* ------------------------------------------------------------------ */
  function needDesktop() {
    if (!bridge.available()) {
      MC.toast(t("fav.noDesktop"), "warn");
      return false;
    }
    return true;
  }
  function copyZip(rec) {
    if (!rec || !rec.zipPath) return;
    if (!needDesktop()) return;
    bridge
      .request("copy-file", { path: rec.zipPath }, { types: ["file-copied"], timeout: 600000, rejectOnError: false })
      .then(function (res) {
        if (res && res.ok) MC.toast(t("fav.copyZipOk", { path: res.path || "" }), "success");
      })
      .catch(function () {
        MC.toast(t("fav.copyZipFail"), "error");
      });
  }
  function revealPack(rec) {
    if (!rec) return;
    const path = rec.zipPath || rec.versionDir;
    if (!path) return;
    if (!needDesktop()) return;
    bridge.request("reveal-file", { path: path }, { types: ["file-revealed"], timeout: 60000, rejectOnError: false }).catch(function () {});
  }
  function copyPath(rec) {
    if (!rec) return;
    const path = rec.zipPath || rec.versionDir;
    if (!path) return;
    if (!needDesktop()) return;
    bridge
      .request("copy-text", { text: path }, { types: ["clipboard-copied"], timeout: 60000, rejectOnError: false })
      .then(function (res) {
        if (res && res.ok) MC.toast(t("fav.pathCopied"), "success");
      })
      .catch(function () {});
  }
  function pickLocalMod() {
    if (!bridge.available()) {
      MC.toast(t("fav.noDesktop"), "warn");
      return Promise.resolve(null);
    }
    return bridge
      .request("pick-local-mod", {}, { types: ["local-mod-picked"], timeout: 600000, rejectOnError: false })
      .then(function (res) {
        if (!res || !res.ok) {
          if (!(res && res.cancelled)) MC.toast(t("fav.pickFailed"), "error");
          return null;
        }
        const item = add({ type: "localmod", path: res.path, fileName: res.name, title: res.name, dirKind: "mods" });
        if (item) MC.toast(t("fav.localAdded", { name: res.name }), "success");
        return item;
      })
      .catch(function () {
        MC.toast(t("fav.pickFailed"), "error");
        return null;
      });
  }

  /* ------------------------------------------------------------------ */
  /* Widget bodies                                                      */
  /* ------------------------------------------------------------------ */
  function openFavorite(it) {
    if (!it) return;
    if (it.type === "version") {
      if (MC.setLaunchVersion) {
        MC.setLaunchVersion(it.id, { silent: true });
        MC.toast(t("fav.launchSet", { name: it.id }), "success");
      }
      return;
    }
    if (it.type === "localmod") {
      if (bridge.available()) {
        bridge.request("reveal-file", { path: it.path }, { types: ["file-revealed"], timeout: 60000, rejectOnError: false }).catch(function () {});
      } else {
        MC.go(typeRoute(it.type));
      }
      return;
    }
    MC.go(typeRoute(it.type));
  }

  function favRow(it) {
    const row = el("div", { class: "fav-row" });
    row.appendChild(el("span", { class: "fav-ic", html: icon(iconName(it.type), 14) }));
    const main = el("button", { type: "button", class: "fav-main", title: it.title });
    main.appendChild(el("span", { class: "fav-name", text: it.title || it.key }));
    const sub = typeLabel(it.type) + (it.subtitle ? " · " + it.subtitle : "");
    main.appendChild(el("span", { class: "fav-sub", text: sub }));
    main.addEventListener("click", function () {
      openFavorite(it);
    });
    row.appendChild(main);
    const x = el("button", { type: "button", class: "fav-x", title: t("fav.remove"), html: icon("x", 13) });
    x.addEventListener("click", function (e) {
      e.stopPropagation();
      if (remove(it.key)) MC.toast(t("fav.removed", { name: it.title }), "info");
    });
    row.appendChild(x);
    return row;
  }

  function emptyBox(icName, titleKey, descKey) {
    return el("div", { class: "widget-placeholder" }, [
      el("span", { class: "widget-ph-icon", html: icon(icName, 22) }),
      el("div", { class: "widget-ph-title", text: t(titleKey) }),
      el("div", { class: "widget-ph-desc", text: t(descKey) }),
    ]);
  }

  function favoritesBody() {
    const wrap = el("div", { class: "widget-body widget-body-favorites" });
    const toolbar = el("div", { class: "fav-toolbar" });
    const count = el("span", { class: "fav-count" });
    toolbar.appendChild(count);
    const addBtn = el("button", { type: "button", class: "btn btn-ghost btn-xs fav-add-btn", title: t("fav.addLocal") });
    addBtn.innerHTML = icon("plus", 12) + "<span>" + MC.esc(t("fav.addLocal")) + "</span>";
    addBtn.addEventListener("click", function () {
      pickLocalMod();
    });
    toolbar.appendChild(addBtn);
    wrap.appendChild(toolbar);
    const list = el("div", { class: "widget-fav-list" });
    wrap.appendChild(list);

    function render() {
      list.innerHTML = "";
      count.textContent = store.items.length ? t("fav.count", { count: store.items.length }) : "";
      if (!store.items.length) {
        list.appendChild(emptyBox("star", "fav.empty", "fav.emptySub"));
        return;
      }
      store.items.forEach(function (it) {
        list.appendChild(favRow(it));
      });
    }
    render();
    const off1 = bus.on("favorites", render);
    const off2 = bus.on("language", render);
    return {
      node: wrap,
      cleanup: function () {
        off1();
        off2();
      },
    };
  }

  function packRow(rec) {
    const row = el("div", { class: "pack-row" });
    row.appendChild(
      el("span", { class: "fav-ic", html: icon(rec.kind === "export" ? "download" : rec.kind === "import" ? "upload" : "package", 13) })
    );
    const main = el("div", { class: "pack-main" });
    main.appendChild(el("span", { class: "fav-name", text: rec.name || rec.versionId || "?" }));
    main.appendChild(el("span", { class: "fav-sub", text: t("fav.kind." + rec.kind) + " · " + when(rec.at) }));
    row.appendChild(main);
    if (rec.zipPath) {
      const cp = el("button", { type: "button", class: "btn btn-ghost btn-xs pack-btn", title: t("fav.copyZip") });
      cp.innerHTML = icon("copy", 12) + "<span>" + MC.esc(t("fav.copyZip")) + "</span>";
      cp.addEventListener("click", function () {
        copyZip(rec);
      });
      row.appendChild(cp);
    }
    const rv = el("button", { type: "button", class: "fav-x", title: t("fav.reveal"), html: icon("folder", 13) });
    rv.addEventListener("click", function () {
      revealPack(rec);
    });
    row.appendChild(rv);
    const del = el("button", { type: "button", class: "fav-x", title: t("fav.delete"), html: icon("x", 13) });
    del.addEventListener("click", function () {
      removePack(rec.id);
    });
    row.appendChild(del);
    return row;
  }

  function packHistoryBody() {
    const wrap = el("div", { class: "widget-body widget-body-modpack" });
    const toolbar = el("div", { class: "fav-toolbar" });
    const count = el("span", { class: "fav-count" });
    toolbar.appendChild(count);
    const goBtn = el("button", { type: "button", class: "btn btn-ghost btn-xs fav-add-btn" });
    goBtn.innerHTML = icon("package", 12) + "<span>" + MC.esc(t("fav.packOpen")) + "</span>";
    goBtn.addEventListener("click", function () {
      MC.go("download/modpacks");
    });
    toolbar.appendChild(goBtn);
    wrap.appendChild(toolbar);
    const list = el("div", { class: "widget-modpack-list" });
    wrap.appendChild(list);

    function render() {
      list.innerHTML = "";
      count.textContent = packs.length ? t("fav.historyCount", { count: packs.length }) : "";
      if (!packs.length) {
        list.appendChild(emptyBox("package", "fav.packEmpty", "fav.packEmptySub"));
        return;
      }
      packs.forEach(function (rec) {
        list.appendChild(packRow(rec));
      });
    }
    render();
    const off1 = bus.on("packhistory", render);
    const off2 = bus.on("language", render);
    return {
      node: wrap,
      cleanup: function () {
        off1();
        off2();
      },
    };
  }

  /* HTML variant used by the modpack page (store.js). */
  function packHistoryHtml() {
    if (!packs.length) {
      return '<div class="empty-note">' + MC.esc(t("fav.packEmptySub")) + "</div>";
    }
    let html = '<div class="pack-history">';
    packs.forEach(function (rec) {
      html +=
        '<div class="pack-history-row">' +
        '<span class="pack-history-ic">' +
        icon(rec.kind === "export" ? "download" : rec.kind === "import" ? "upload" : "package", 14) +
        "</span>" +
        '<div class="pack-history-main">' +
        '<div class="pack-history-name">' +
        MC.esc(rec.name || rec.versionId || "?") +
        "</div>" +
        '<div class="pack-history-sub">' +
        MC.esc(t("fav.kind." + rec.kind)) +
        " · " +
        MC.esc(when(rec.at)) +
        (rec.zipPath ? ' · <span class="mono">' + MC.esc(rec.zipPath) + "</span>" : "") +
        "</div>" +
        "</div>" +
        '<div class="pack-history-actions">' +
        (rec.zipPath
          ? '<button type="button" class="btn btn-ghost btn-sm" data-act="pack-copy" data-id="' +
            MC.esc(rec.id) +
            '">' +
            icon("copy", 13) +
            "<span>" +
            MC.esc(t("fav.copyZip")) +
            "</span></button>"
          : "") +
        (rec.zipPath || rec.versionDir
          ? '<button type="button" class="btn btn-ghost btn-sm" data-act="pack-reveal" data-id="' +
            MC.esc(rec.id) +
            '">' +
            icon("folder", 13) +
            "<span>" +
            MC.esc(t("fav.reveal")) +
            "</span></button>" +
            '<button type="button" class="btn btn-ghost btn-sm" data-act="pack-copy-path" data-id="' +
            MC.esc(rec.id) +
            '">' +
            icon("copy", 13) +
            "<span>" +
            MC.esc(t("fav.copyPath")) +
            "</span></button>"
          : "") +
        '<button type="button" class="icon-btn pack-history-del" data-act="pack-del" data-id="' +
        MC.esc(rec.id) +
        '" title="' +
        MC.esc(t("fav.delete")) +
        '">' +
        icon("trash", 14) +
        "</button>" +
        "</div>" +
        "</div>";
    });
    html += "</div>";
    return html;
  }

  MC.favUI = {
    favoritesBody: favoritesBody,
    packHistoryBody: packHistoryBody,
    packHistoryHtml: packHistoryHtml,
    copyZip: copyZip,
    revealPack: revealPack,
    copyPath: copyPath,
    pickLocalMod: pickLocalMod,
    findPack: findPack,
  };
})();
