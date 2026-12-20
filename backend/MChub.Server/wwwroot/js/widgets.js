/* MChub start-page widget canvas: layout store + default widget renderers. */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const el = MC.el;
  const ls = MC.ls;
  const KEY = "mchub.widgets.v1";
  const CANVAS_MIN_W = 720;
  const CANVAS_MIN_H = 340;

  const DEFS = {
    clock: { icon: "clock", w: 280, h: 140, nameKey: "widget.clock", descKey: "widget.clockDesc" },
    date: { icon: "calendar", w: 280, h: 140, nameKey: "widget.date", descKey: "widget.dateDesc" },
    news: { icon: "news", w: 300, h: 200, nameKey: "widget.news", descKey: "widget.newsDesc" },
    favorites: { icon: "star", w: 300, h: 190, nameKey: "widget.favorites", descKey: "widget.favoritesDesc" },
    modpack: { icon: "package", w: 300, h: 170, nameKey: "widget.modpack", descKey: "widget.modpackDesc" },
  };
  const DEFAULT_LAYOUT = [
    { type: "clock", x: 24, y: 24, w: 280, h: 140, z: 1 },
    { type: "date", x: 324, y: 24, w: 280, h: 140, z: 2 },
  ];

  function sanitize(items) {
    if (!Array.isArray(items)) return null;
    const seen = new Set();
    const out = [];
    let z = 0;
    for (const it of items) {
      if (!it || !DEFS[it.type] || seen.has(it.type)) continue;
      seen.add(it.type);
      const def = DEFS[it.type];
      out.push({
        type: it.type,
        x: Number.isFinite(Number(it.x)) ? Number(it.x) : 24,
        y: Number.isFinite(Number(it.y)) ? Number(it.y) : 24,
        w: Math.max(160, Number(it.w) || def.w),
        h: Math.max(100, Number(it.h) || def.h),
        z: Number(it.z) || ++z,
      });
      z = Math.max(z, out[out.length - 1].z);
    }
    return out;
  }

  let items = sanitize(ls.get(KEY, null));
  if (!items || !items.length) items = DEFAULT_LAYOUT.map((x) => Object.assign({}, x));

  function persist() {
    ls.set(KEY, items);
  }
  function clone() {
    return items.map((x) => Object.assign({}, x));
  }
  const widgets = (MC.widgets = {
    defs: DEFS,
    order: ["clock", "date", "news", "favorites", "modpack"],
    DEFAULT_LAYOUT: DEFAULT_LAYOUT,
    all() {
      return clone();
    },
    has(type) {
      return items.some((x) => x.type === type);
    },
    add(type) {
      if (!DEFS[type] || widgets.has(type)) return false;
      const def = DEFS[type];
      const n = items.length;
      const maxZ = items.reduce((m, x) => Math.max(m, x.z || 0), 0);
      items.push({ type: type, x: 24 + (n % 3) * 308, y: 24 + Math.floor(n / 3) * 220, w: def.w, h: def.h, z: maxZ + 1 });
      persist();
      MC.bus.emit("widgets");
      return true;
    },
    remove(type) {
      const before = items.length;
      items = items.filter((x) => x.type !== type);
      if (items.length === before) return false;
      persist();
      MC.bus.emit("widgets");
      return true;
    },
    reset() {
      items = DEFAULT_LAYOUT.map((x) => Object.assign({}, x));
      persist();
      MC.bus.emit("widgets");
    },
    update(type, patch) {
      const it = items.find((x) => x.type === type);
      if (!it) return;
      Object.assign(it, patch);
      persist();
    },
    bringToFront(type) {
      if (!items.some((x) => x.type === type)) return;
      const maxZ = items.reduce((m, x) => Math.max(m, x.z || 0), 0);
      widgets.update(type, { z: maxZ + 1 });
    },
    bounds() {
      return { minW: CANVAS_MIN_W, minH: CANVAS_MIN_H };
    },
  });

  /* ------------------------------------------------------------------ */
  /* Default widget renderers                                           */
  /* ------------------------------------------------------------------ */
  function bodyFor(type) {
    const wrap = el("div", { class: "widget-body widget-body-" + type });
    if (type === "clock") {
      const time = el("div", { class: "widget-clock-time", text: MC.fmt.clock() });
      const sub = el("div", { class: "widget-clock-sub", text: t("widget.clockSub") });
      wrap.appendChild(time);
      wrap.appendChild(sub);
      const timer = setInterval(() => {
        time.textContent = MC.fmt.clock();
      }, 1000);
      return { node: wrap, cleanup: () => clearInterval(timer) };
    }
    if (type === "date") {
      const now = new Date();
      const day = el("div", { class: "widget-date-day", text: MC.fmt.pad2(now.getDate()) });
      const info = el("div", { class: "widget-date-info" }, [
        el("div", { class: "widget-date-long", text: MC.fmt.dateLong(now) }),
        el("div", { class: "widget-date-sub", text: t("widget.dateSub") }),
      ]);
      wrap.appendChild(day);
      wrap.appendChild(info);
      const timer = setInterval(() => {
        const d = new Date();
        day.textContent = MC.fmt.pad2(d.getDate());
        info.firstChild.textContent = MC.fmt.dateLong(d);
      }, 30000);
      return { node: wrap, cleanup: () => clearInterval(timer) };
    }
    if (type === "news") {
      wrap.appendChild(
        el("div", { class: "widget-placeholder" }, [
          el("span", { class: "widget-ph-icon", html: MC.icon("news", 26) }),
          el("div", { class: "widget-ph-title", text: t("widget.newsPlaceholder") }),
          el("div", { class: "widget-ph-desc", text: t("widget.newsDesc") }),
        ])
      );
      return { node: wrap };
    }
    if (type === "favorites") {
      if (MC.favUI && MC.favUI.favoritesBody) return MC.favUI.favoritesBody();
      const list = el("div", { class: "widget-fav-list" });
      list.appendChild(
        el("div", { class: "widget-placeholder" }, [
          el("span", { class: "widget-ph-icon", html: MC.icon("star", 26) }),
          el("div", { class: "widget-ph-title", text: t("widget.favoritesPlaceholder") }),
          el("div", { class: "widget-ph-desc", text: t("widget.favoritesDesc") }),
        ])
      );
      wrap.appendChild(list);
      return { node: wrap };
    }
    if (type === "modpack") {
      if (MC.favUI && MC.favUI.packHistoryBody) return MC.favUI.packHistoryBody();
      const list = el("div", { class: "widget-modpack-list" });
      list.appendChild(
        el("div", { class: "widget-placeholder" }, [
          el("span", { class: "widget-ph-icon", html: MC.icon("package", 26) }),
          el("div", { class: "widget-ph-title", text: t("widget.modpackPlaceholder") }),
          el("div", { class: "widget-ph-desc", text: t("widget.modpackDesc") }),
        ])
      );
      wrap.appendChild(list);
      return { node: wrap };
    }
    wrap.appendChild(el("div", { class: "widget-ph-desc", text: t("widget.unknown") }));
    return { node: wrap };
  }

  /**
   * Render the editable widget canvas into a container.
   * opts.onChange: optional callback invoked after any layout change.
   */
  function renderCanvas(host) {
    const cleanups = [];
    host.innerHTML = "";
    host.classList.add("widget-canvas");
    const bgGrid = el("div", { class: "widget-canvas-grid" });
    host.appendChild(bgGrid);
    const list = MC.widgets.all();
    if (!list.length) {
      host.appendChild(el("div", { class: "widget-empty", text: t("start.widgetsEmpty") }));
      return { cleanup() {} };
    }

    function clampToCanvas(it) {
      const b = MC.widgets.bounds();
      const maxX = Math.max(8, (host.clientWidth || b.minW) - 48);
      const maxY = Math.max(8, (host.clientHeight || b.minH) - 36);
      it.x = Math.min(Math.max(0, it.x), Math.max(0, maxX));
      it.y = Math.min(Math.max(0, it.y), Math.max(0, maxY));
    }
    function applyPos(node, it) {
      node.style.left = it.x + "px";
      node.style.top = it.y + "px";
      node.style.width = it.w + "px";
      node.style.height = it.h + "px";
      node.style.zIndex = String(it.z || 1);
    }

    for (const it of list) {
      const def = DEFS[it.type] || {};
      clampToCanvas(it);
      const node = el("section", {
        class: "widget widget-" + it.type,
        dataset: { type: it.type },
        "aria-label": t(def.nameKey || "widget.unknown"),
      });
      applyPos(node, it);
      const head = el("header", { class: "widget-head" }, [
        el("span", { class: "widget-grip", html: MC.icon("grip", 14) }),
        el("span", { class: "widget-ic", html: MC.icon(def.icon || "sparkles", 15) }),
        el("span", { class: "widget-title", text: t(def.nameKey || "widget.unknown") }),
        el("span", { class: "widget-tools" }, [
          el("button", { class: "widget-tool", type: "button", title: t("start.widgetPin"), "aria-label": t("start.widgetPin"), dataset: { act: "pin" }, html: MC.icon("arrowUp", 13) }),
          el("button", { class: "widget-tool widget-tool-danger", type: "button", title: t("start.widgetRemove"), "aria-label": t("start.widgetRemove"), dataset: { act: "remove" }, html: MC.icon("x", 13) }),
        ]),
      ]);
      node.appendChild(head);
      const body = bodyFor(it.type);
      if (body.cleanup) cleanups.push(body.cleanup);
      node.appendChild(body.node);
      const resizer = el("span", { class: "widget-resize", title: t("start.widgetResize"), "aria-hidden": "true" });
      node.appendChild(resizer);

      node.addEventListener("pointerdown", (e) => {
        if (e.button !== 0 && e.pointerType === "mouse") return;
        if (e.target.closest("button")) return;
        if (e.target.closest(".widget-resize")) {
          e.preventDefault();
          e.stopPropagation();
          MC.widgets.bringToFront(it.type);
          node.style.zIndex = String(Math.max(...MC.widgets.all().map((x) => x.z || 1)) + 1);
          const startX = e.clientX;
          const startY = e.clientY;
          const startW = it.w;
          const startH = it.h;
          const move = (ev) => {
            const nx = MC.misc.clamp(startW + ev.clientX - startX, 180, 900);
            const ny = MC.misc.clamp(startH + ev.clientY - startY, 110, 720);
            it.w = nx;
            it.h = ny;
            node.style.width = nx + "px";
            node.style.height = ny + "px";
            MC.widgets.update(it.type, { w: nx, h: ny, z: it.z });
          };
          const up = () => {
            window.removeEventListener("pointermove", move);
            window.removeEventListener("pointerup", up);
            MC.widgets.update(it.type, { w: it.w, h: it.h, z: it.z });
          };
          window.addEventListener("pointermove", move);
          window.addEventListener("pointerup", up);
          return;
        }
        MC.widgets.bringToFront(it.type);
        it.z = MC.widgets.all().find((x) => x.type === it.type).z;
        node.style.zIndex = String(it.z);
        const startX = e.clientX;
        const startY = e.clientY;
        const ox = it.x;
        const oy = it.y;
        let moved = false;
        try {
          node.setPointerCapture(e.pointerId);
        } catch (err) {
          /* ignore */
        }
        const move = (ev) => {
          const dx = ev.clientX - startX;
          const dy = ev.clientY - startY;
          if (Math.abs(dx) + Math.abs(dy) > 3) moved = true;
          it.x = ox + dx;
          it.y = oy + dy;
          clampToCanvas(it);
          node.style.left = it.x + "px";
          node.style.top = it.y + "px";
        };
        const up = () => {
          window.removeEventListener("pointermove", move);
          window.removeEventListener("pointerup", up);
          try {
            node.releasePointerCapture(e.pointerId);
          } catch (err) {
            /* ignore */
          }
          if (moved) MC.widgets.update(it.type, { x: it.x, y: it.y, z: it.z });
        };
        window.addEventListener("pointermove", move);
        window.addEventListener("pointerup", up);
      });

      node.addEventListener("click", (e) => {
        const btn = e.target.closest("[data-act]");
        if (!btn) return;
        e.stopPropagation();
        const act = btn.dataset.act;
        if (act === "remove") {
          MC.widgets.remove(it.type);
        } else if (act === "pin") {
          MC.widgets.bringToFront(it.type);
          node.style.zIndex = String(Math.max(...MC.widgets.all().map((x) => x.z || 1)));
          MC.toast(t("start.widgetPinned"), "success");
        }
      });

      host.appendChild(node);
    }

    // Keep widgets inside the canvas when the window resizes.
    const ro = new ResizeObserver(() => {
      let changed = false;
      for (const it of MC.widgets.all()) {
        const w = host.clientWidth || CANVAS_MIN_W;
        const h = host.clientHeight || CANVAS_MIN_H;
        if (it.x > w - 60) {
          it.x = Math.max(0, w - 60);
          changed = true;
        }
        if (it.y > h - 40) {
          it.y = Math.max(0, h - 40);
          changed = true;
        }
        const node = host.querySelector('.widget[data-type="' + it.type + '"]');
        if (node) {
          node.style.left = it.x + "px";
          node.style.top = it.y + "px";
        }
        MC.widgets.update(it.type, { x: it.x, y: it.y });
      }
      if (changed) MC.widgets.update("date", {});
    });
    ro.observe(host);

    return {
      cleanup() {
        ro.disconnect();
        cleanups.forEach((fn) => {
          try {
            fn();
          } catch (e) {
            /* ignore */
          }
        });
      },
    };
  }

  MC.widgetRender = { renderCanvas, bodyFor, DEFS };
})();
