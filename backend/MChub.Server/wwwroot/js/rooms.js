/* MChub multiplayer rooms: create / lobby / my rooms with members / heartbeat. */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const esc = MC.esc;
  const icon = MC.icon;
  const state = MC.state;

  const S = {
    mounted: false,
    loading: false,
    loaded: false,
    error: "",
    lobby: [],
    lobbyError: "",
    mine: [],
    mineError: "",
    details: {},
    creating: false,
    joiningId: "",
    busyId: "",
    timer: null,
    loadSeq: 0,
  };

  let root = null;
  const unsubs = [];

  function loggedIn() {
    return !!(state.user && (state.user.id || state.user.username));
  }
  function accountMode() {
    return state.mcAccount && state.mcAccount.type === "microsoft" ? "microsoft" : "offline";
  }
  function modeKey(mode) {
    if (mode === "friend") return "rooms.modeFriend";
    if (mode === "password") return "rooms.modePassword";
    return "rooms.modePublic";
  }
  function myId() {
    return state.user ? String(state.user.id || "") : "";
  }
  function normalizeRoom(r) {
    if (!r) return null;
    return {
      id: String(r.id || r.Id || ""),
      name: String(r.name || r.Name || ""),
      mode: String(r.mode || r.Mode || "public").toLowerCase(),
      verifyOfficial: !!(r.verifyOfficial != null ? r.verifyOfficial : r.VerifyOfficial),
      maxPlayers: Number(r.maxPlayers != null ? r.maxPlayers : r.MaxPlayers) || 8,
      gameAddress: r.gameAddress || r.GameAddress || "",
      ownerId: String(r.ownerId || r.OwnerId || ""),
      ownerName: String(r.ownerName || r.OwnerName || "?"),
      memberCount: Number(r.memberCount != null ? r.memberCount : r.MemberCount) || 0,
      hasPassword: !!(r.hasPassword != null ? r.hasPassword : r.HasPassword),
      createdAt: r.createdAt || r.CreatedAt || "",
    };
  }
  function normalizeMember(m) {
    return {
      userId: String(m.userId || m.UserId || ""),
      username: String(m.username || m.Username || "?"),
      level: Number(m.level != null ? m.level : m.Level) || 0,
      accountMode: String(m.accountMode || m.AccountMode || "offline"),
      online: !!(m.online != null ? m.online : m.Online),
    };
  }
  function normalizeDetail(d) {
    if (!d) return null;
    return {
      room: normalizeRoom(d.room || d.Room || d),
      members: (d.members || d.Members || []).map(normalizeMember),
    };
  }

  async function copyText(text) {
    const value = String(text || "");
    if (!value) return false;
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        await navigator.clipboard.writeText(value);
        return true;
      }
    } catch (e) {
      /* fall back below */
    }
    try {
      const ta = document.createElement("textarea");
      ta.value = value;
      ta.setAttribute("readonly", "");
      ta.style.position = "fixed";
      ta.style.opacity = "0";
      document.body.appendChild(ta);
      ta.select();
      const ok = document.execCommand("copy");
      document.body.removeChild(ta);
      return ok;
    } catch (e) {
      return false;
    }
  }

  async function loadLobby() {
    try {
      const data = await MC.api("/api/rooms");
      S.lobby = (Array.isArray(data) ? data : []).map(normalizeRoom).filter((r) => r && r.id);
      S.lobbyError = "";
    } catch (e) {
      S.lobbyError = MC.errText(e);
    }
  }
  async function loadMine() {
    try {
      const data = await MC.api("/api/rooms?scope=mine");
      S.mine = (Array.isArray(data) ? data : []).map(normalizeRoom).filter((r) => r && r.id);
      S.mineError = "";
      const seq = ++S.loadSeq;
      const details = {};
      const rs = await Promise.all(
        S.mine.map((r) =>
          MC.api("/api/rooms/" + encodeURIComponent(r.id))
            .then((d) => normalizeDetail(d))
            .catch(() => null)
        )
      );
      if (seq !== S.loadSeq) return;
      S.mine.forEach((r, i) => {
        if (rs[i] && rs[i].room) details[r.id] = rs[i];
      });
      S.details = details;
      if (state.roomId && !S.mine.some((r) => r.id === state.roomId)) state.roomId = state.mine.length ? state.mine[0].id : "";
      if (!state.roomId && S.mine.length) state.roomId = S.mine[0].id;
    } catch (e) {
      S.mineError = MC.errText(e);
      S.mine = [];
      S.details = {};
    }
  }
  async function loadAll(silent) {
    if (!loggedIn()) return;
    if (!silent) {
      S.loading = true;
      if (!S.loaded) renderAll();
      else updateStatus();
    }
    await Promise.all([loadLobby(), loadMine()]);
    S.loading = false;
    S.loaded = true;
    if (S.mounted) renderAll();
  }

  async function heartbeat() {
    if (!S.mounted || !loggedIn() || document.hidden) return;
    for (const r of S.mine) {
      MC.api("/api/rooms/" + encodeURIComponent(r.id) + "/heartbeat", { method: "POST", body: {} }).catch(() => {});
    }
  }
  function startTimers() {
    stopTimers();
    S.timer = setInterval(async () => {
      if (!S.mounted || !loggedIn() || document.hidden) return;
      if (S.creating || S.joiningId || S.busyId) return;
      await heartbeat();
      await loadAll(true);
    }, 30000);
  }
  function stopTimers() {
    if (S.timer) {
      clearInterval(S.timer);
      S.timer = null;
    }
  }

  /* ------------------------------------------------------------------ */
  /* Actions                                                            */
  /* ------------------------------------------------------------------ */
  async function createRoom(btn) {
    if (S.creating || !root) return;
    const box = root;
    const name = (box.querySelector("#rm-name") || {}).value || "";
    const mode = (box.querySelector("#rm-mode") || {}).value || "public";
    const password = (box.querySelector("#rm-password") || {}).value || "";
    const address = (box.querySelector("#rm-address") || {}).value || "";
    const maxRaw = (box.querySelector("#rm-max") || {}).value || "8";
    const official = !!(box.querySelector("#rm-official") || {}).checked;
    const trimmedName = name.trim();
    const maxPlayers = parseInt(maxRaw, 10);
    if (trimmedName.length < 2 || trimmedName.length > 32) {
      MC.toast(t("rooms.nameInvalid"), "warn");
      return;
    }
    if (mode === "password" && (password.length < 4 || password.length > 32)) {
      MC.toast(t("rooms.passwordInvalid"), "warn");
      return;
    }
    if (!(maxPlayers >= 1 && maxPlayers <= 32)) {
      MC.toast(t("rooms.maxInvalid"), "warn");
      return;
    }
    S.creating = true;
    setBtn(btn, true);
    try {
      const res = await MC.api("/api/rooms", {
        method: "POST",
        body: {
          name: trimmedName,
          mode: mode,
          password: mode === "password" ? password : null,
          verifyOfficial: official,
          maxPlayers: maxPlayers,
          gameAddress: address.trim() || null,
          accountMode: accountMode(),
        },
      });
      const detail = normalizeDetail(res);
      MC.toast(t("rooms.created", { name: trimmedName }), "success");
      if (detail && detail.room) {
        S.details[detail.room.id] = detail;
        state.roomId = detail.room.id;
      }
      if (root) {
        const n = root.querySelector("#rm-name");
        const p = root.querySelector("#rm-password");
        const a = root.querySelector("#rm-address");
        if (n) n.value = "";
        if (p) p.value = "";
        if (a) a.value = "";
      }
      await loadAll(true);
      if (detail && detail.room) {
        const card = root && root.querySelector('[data-room-card="' + detail.room.id + '"]');
        if (card && card.scrollIntoView) card.scrollIntoView({ block: "nearest", behavior: "smooth" });
      }
    } catch (e) {
      MC.toast(MC.errText(e), "error");
    } finally {
      S.creating = false;
      if (S.mounted) {
        setBtn(btn, false);
        renderAll();
      }
    }
  }

  async function joinRoom(room) {
    if (!room || S.joiningId) return;
    if (room.hasPassword || room.mode === "password") {
      openJoinDialog(room);
      return;
    }
    await doJoin(room, "");
  }
  function openJoinDialog(room) {
    MC.dialog({
      title: t("rooms.joinTitle", { name: room.name }),
      body:
        '<div class="form-stack">' +
        '<div class="form-row">' +
        '<label class="form-label" for="rm-join-pw">' + esc(t("rooms.joinPassword")) + "</label>" +
        '<input id="rm-join-pw" class="input" type="password" maxlength="32" autocomplete="off" placeholder="' + esc(t("rooms.joinPasswordPlaceholder")) + '">' +
        "</div>" +
        "</div>",
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t("rooms.join"),
          variant: "primary",
          onClick: async ({ box, setBusy }) => {
            const pw = (box.querySelector("#rm-join-pw") || {}).value || "";
            if (!pw) {
              MC.toast(t("rooms.joinPasswordRequired"), "warn");
              return false;
            }
            setBusy(true);
            const ok = await doJoin(room, pw);
            if (!ok) setBusy(false);
            return ok;
          },
        },
      ],
    });
  }
  async function doJoin(room, password) {
    if (S.joiningId) return false;
    S.joiningId = room.id;
    try {
      await MC.api("/api/rooms/" + encodeURIComponent(room.id) + "/join", {
        method: "POST",
        body: { password: password || "", accountMode: accountMode() },
      });
      MC.toast(t("rooms.joined", { name: room.name }), "success");
      state.roomId = room.id;
      await loadAll(true);
      return true;
    } catch (e) {
      MC.toast(MC.errText(e), "error");
      return false;
    } finally {
      S.joiningId = "";
      if (S.mounted) renderAll();
    }
  }

  async function leaveRoom(room) {
    if (!room || S.busyId) return;
    const isOwner = room.ownerId === myId();
    MC.dialog({
      title: t("rooms.leaveConfirmTitle"),
      body: '<p class="dialog-text">' + esc(isOwner ? t("rooms.leaveOwnerConfirmBody", { name: room.name }) : t("rooms.leaveConfirmBody", { name: room.name })) + "</p>",
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t(isOwner ? "rooms.close" : "rooms.leave"),
          variant: "danger",
          onClick: async () => {
            S.busyId = room.id;
            try {
              await MC.api("/api/rooms/" + encodeURIComponent(room.id) + "/leave", { method: "POST", body: {} });
              MC.toast(t(isOwner ? "rooms.closedToast" : "rooms.leftToast", { name: room.name }), "success");
              await loadAll(true);
            } catch (e) {
              MC.toast(MC.errText(e), "error");
            } finally {
              S.busyId = "";
              if (S.mounted) renderAll();
            }
          },
        },
      ],
    });
  }
  async function closeRoom(room) {
    if (!room || S.busyId) return;
    MC.dialog({
      title: t("rooms.closeConfirmTitle"),
      body: '<p class="dialog-text">' + esc(t("rooms.closeConfirmBody", { name: room.name })) + "</p>",
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t("rooms.close"),
          variant: "danger",
          onClick: async () => {
            S.busyId = room.id;
            try {
              await MC.api("/api/rooms/" + encodeURIComponent(room.id) + "/close", { method: "POST", body: {} });
              MC.toast(t("rooms.closedToast", { name: room.name }), "success");
              await loadAll(true);
            } catch (e) {
              MC.toast(MC.errText(e), "error");
            } finally {
              S.busyId = "";
              if (S.mounted) renderAll();
            }
          },
        },
      ],
    });
  }
  async function copyAddress(room) {
    const text = room.gameAddress || room.id;
    const ok = await copyText(text);
    if (!ok) {
      MC.toast(t("rooms.copyFailed"), "error");
      return;
    }
    MC.toast(room.gameAddress ? t("rooms.addressCopied", { text: room.gameAddress }) : t("rooms.idCopied", { text: room.id }), "success");
  }
  function selectRoom(id) {
    state.roomId = id;
    renderMine();
  }
  function setBtn(btn, busy) {
    if (!btn) return;
    if (busy) {
      btn.dataset.label = btn.innerHTML;
      btn.disabled = true;
      btn.classList.add("is-busy");
    } else {
      btn.disabled = false;
      btn.classList.remove("is-busy");
      if (btn.dataset.label) btn.innerHTML = btn.dataset.label;
    }
  }

  /* ------------------------------------------------------------------ */
  /* Rendering                                                          */
  /* ------------------------------------------------------------------ */
  function badges(room) {
    return (
      '<span class="rm-badge rm-badge-mode rm-mode-' + esc(room.mode) + '">' + esc(t(modeKey(room.mode))) + "</span>" +
      (room.hasPassword ? '<span class="rm-badge rm-badge-lock">' + icon("shield", 11) + "<span>" + esc(t("rooms.hasPassword")) + "</span></span>" : "") +
      (room.verifyOfficial ? '<span class="rm-badge rm-badge-official">' + icon("star", 11) + "<span>" + esc(t("rooms.officialOnly")) + "</span></span>" : "")
    );
  }
  function lobbyCard(room) {
    const joined = S.mine.some((r) => r.id === room.id);
    const joining = S.joiningId === room.id;
    const full = room.memberCount >= room.maxPlayers;
    return (
      '<article class="rm-lobby-card" data-lobby-card="' + esc(room.id) + '">' +
      '<div class="rm-card-top">' +
      '<div class="rm-card-title-wrap">' +
      '<h3 class="rm-card-title">' + esc(room.name) + "</h3>" +
      '<div class="rm-card-badges">' + badges(room) + "</div>" +
      "</div>" +
      '<span class="rm-count">' + icon("users", 13) + "<span>" + esc(room.memberCount) + " / " + esc(room.maxPlayers) + "</span></span>" +
      "</div>" +
      '<div class="rm-card-meta">' +
      '<span class="rm-meta-item">' + icon("user", 13) + "<span>" + esc(room.ownerName) + "</span></span>" +
      '<span class="rm-meta-item">' + icon("server", 13) + "<span>" + esc(room.gameAddress || t("rooms.noAddress")) + "</span></span>" +
      (room.createdAt ? '<span class="rm-meta-item">' + icon("clock", 13) + "<span>" + esc(MC.fmt.dateTime(room.createdAt)) + "</span></span>" : "") +
      "</div>" +
      '<div class="rm-card-foot">' +
      '<button type="button" class="btn btn-primary btn-sm" data-act="join" data-id="' + esc(room.id) + '"' + (joined || joining || full ? " disabled" : "") + ">" +
      (joining ? '<span class="spinner spinner-sm"></span><span>' + esc(t("rooms.joining")) + "</span>" : icon("play", 14) + "<span>" + esc(joined ? t("rooms.alreadyIn") : full ? t("rooms.full") : t("rooms.join")) + "</span>") +
      "</button>" +
      '<button type="button" class="btn btn-ghost btn-sm" data-act="copy-lobby" data-id="' + esc(room.id) + '">' + icon("copy", 14) + "<span>" + esc(t("rooms.copyAddress")) + "</span></button>" +
      "</div>" +
      "</article>"
    );
  }
  function renderLobby() {
    const box = root && root.querySelector("#rm-lobby");
    if (!box) return;
    if (S.loading && !S.loaded) {
      box.innerHTML = '<div class="empty-state compact"><span class="spinner"></span><div class="empty-sub">' + esc(t("rooms.loading")) + "</div></div>";
      return;
    }
    if (S.lobbyError) {
      box.innerHTML =
        '<div class="empty-state compact">' +
        '<span class="state-ic">' + icon("alert", 28) + "</span>" +
        '<div class="empty-title">' + esc(t("rooms.lobbyLoadFailed")) + "</div>" +
        '<div class="empty-sub">' + esc(S.lobbyError) + "</div>" +
        '<button type="button" class="btn btn-primary btn-sm" data-act="reload">' + icon("refresh", 14) + "<span>" + esc(t("common.retry")) + "</span></button>" +
        "</div>";
      return;
    }
    if (!S.lobby.length) {
      box.innerHTML =
        '<div class="empty-state compact">' +
        '<span class="state-ic">' + icon("server", 30) + "</span>" +
        '<div class="empty-title">' + esc(t("rooms.lobbyEmpty")) + "</div>" +
        '<div class="empty-sub">' + esc(t("rooms.lobbyEmptySub")) + "</div>" +
        "</div>";
      return;
    }
    box.innerHTML = S.lobby.map(lobbyCard).join("");
  }
  function memberRow(m, ownerId, myUserId) {
    return (
      '<li class="rm-member">' +
      '<span class="rm-member-av">' + MC.avatarHtml(m.username, { size: 26 }) + '<span class="online-dot' + (m.online ? " on" : "") + '"></span></span>' +
      '<span class="rm-member-name">' + esc(m.username) + (m.userId === myUserId ? '<span class="rm-you">' + esc(t("rooms.me")) + "</span>" : "") + "</span>" +
      (m.userId === ownerId ? '<span class="rm-member-tag rm-tag-owner">' + esc(t("rooms.owner")) + "</span>" : "") +
      '<span class="rm-member-tag">' + esc(m.accountMode === "microsoft" ? t("rooms.accountMicrosoft") : t("rooms.accountOffline")) + "</span>" +
      "</li>"
    );
  }
  function myRoomCard(room) {
    const detail = S.details[room.id] || { room, members: [] };
    const members = detail.members || [];
    const isOwner = room.ownerId === myId();
    const busy = S.busyId === room.id;
    const active = state.roomId === room.id;
    return (
      '<article class="rm-my-card' + (active ? " active" : "") + '" data-room-card="' + esc(room.id) + '">' +
      '<div class="rm-card-top">' +
      '<button type="button" class="rm-card-title-wrap rm-card-select" data-act="select-room" data-id="' + esc(room.id) + '" aria-pressed="' + (active ? "true" : "false") + '">' +
      '<h3 class="rm-card-title">' + esc(room.name) + "</h3>" +
      '<div class="rm-card-badges">' + badges(room) + (isOwner ? '<span class="rm-badge rm-badge-owner">' + icon("star", 11) + "<span>" + esc(t("rooms.myRoom")) + "</span></span>" : "") + "</div>" +
      "</button>" +
      '<span class="rm-count">' + icon("users", 13) + "<span>" + esc(members.length || room.memberCount) + " / " + esc(room.maxPlayers) + "</span></span>" +
      "</div>" +
      '<div class="rm-card-meta">' +
      '<span class="rm-meta-item">' + icon("server", 13) + "<span>" + esc(room.gameAddress || t("rooms.noAddress")) + "</span></span>" +
      '<span class="rm-meta-item">' + icon("clock", 13) + "<span>" + esc(t("rooms.heartbeatHint")) + "</span></span>" +
      "</div>" +
      '<div class="rm-members-wrap">' +
      '<div class="rm-members-title">' + icon("users", 13) + "<span>" + esc(t("rooms.members", { n: members.length || room.memberCount })) + "</span></div>" +
      (members.length
        ? '<ul class="rm-members">' + members.map((m) => memberRow(m, room.ownerId, myId())).join("") + "</ul>"
        : '<div class="rm-members-empty">' + esc(t("rooms.membersEmpty")) + "</div>") +
      "</div>" +
      '<div class="rm-card-foot">' +
      '<button type="button" class="btn btn-ghost btn-sm" data-act="copy-mine" data-id="' + esc(room.id) + '">' + icon("copy", 14) + "<span>" + esc(t("rooms.copyAddress")) + "</span></button>" +
      '<button type="button" class="btn btn-ghost btn-sm" data-act="leave" data-id="' + esc(room.id) + '"' + (busy ? " disabled" : "") + ">" + icon("logout", 14) + "<span>" + esc(t("rooms.leave")) + "</span></button>" +
      (isOwner
        ? '<button type="button" class="btn btn-danger btn-sm" data-act="close" data-id="' + esc(room.id) + '"' + (busy ? " disabled" : "") + ">" + icon("stop", 13) + "<span>" + esc(t("rooms.close")) + "</span></button>"
        : "") +
      "</div>" +
      "</article>"
    );
  }
  function renderMine() {
    const box = root && root.querySelector("#rm-mine");
    if (!box) return;
    if (S.loading && !S.loaded) {
      box.innerHTML = '<div class="empty-state compact"><span class="spinner"></span><div class="empty-sub">' + esc(t("rooms.loading")) + "</div></div>";
      return;
    }
    if (S.mineError) {
      box.innerHTML =
        '<div class="empty-state compact">' +
        '<span class="state-ic">' + icon("alert", 28) + "</span>" +
        '<div class="empty-title">' + esc(t("rooms.mineLoadFailed")) + "</div>" +
        '<div class="empty-sub">' + esc(S.mineError) + "</div>" +
        '<button type="button" class="btn btn-primary btn-sm" data-act="reload">' + icon("refresh", 14) + "<span>" + esc(t("common.retry")) + "</span></button>" +
        "</div>";
      return;
    }
    if (!S.mine.length) {
      box.innerHTML =
        '<div class="empty-state compact">' +
        '<span class="state-ic">' + icon("layers", 30) + "</span>" +
        '<div class="empty-title">' + esc(t("rooms.mineEmpty")) + "</div>" +
        '<div class="empty-sub">' + esc(t("rooms.mineEmptySub")) + "</div>" +
        "</div>";
      return;
    }
    box.innerHTML = S.mine.map(myRoomCard).join("");
  }
  function updateStatus() {
    const el = root && root.querySelector("#rm-status");
    if (!el) return;
    if (S.loading) el.innerHTML = '<span class="spinner spinner-sm"></span><span>' + esc(t("rooms.loading")) + "</span>";
    else el.innerHTML = icon("refresh", 13) + "<span>" + esc(t("rooms.autoRefresh")) + "</span>";
  }
  function formHtml() {
    return (
      '<section class="card rm-form-card">' +
      '<div class="rm-sec-head">' +
      '<div class="rm-sec-title">' + icon("plus", 16) + "<span>" + esc(t("rooms.createTitle")) + "</span></div>" +
      '<span class="rm-sec-sub">' + esc(t("rooms.createSub")) + "</span>" +
      "</div>" +
      '<form class="rm-form" id="rm-form" autocomplete="off" onsubmit="return false">' +
      '<div class="form-grid">' +
      '<div class="form-row span-2"><label class="form-label" for="rm-name">' + esc(t("rooms.nameLabel")) + '</label><input id="rm-name" class="input" type="text" maxlength="32" placeholder="' + esc(t("rooms.namePlaceholder")) + '" required></div>' +
      '<div class="form-row"><label class="form-label" for="rm-mode">' + esc(t("rooms.modeLabel")) + '</label><select id="rm-mode" class="select">' +
      '<option value="public">' + esc(t("rooms.modePublic")) + "</option>" +
      '<option value="friend">' + esc(t("rooms.modeFriend")) + "</option>" +
      '<option value="password">' + esc(t("rooms.modePassword")) + "</option>" +
      "</select></div>" +
      '<div class="form-row" id="rm-pw-row" hidden><label class="form-label" for="rm-password">' + esc(t("rooms.passwordLabel")) + '</label><input id="rm-password" class="input" type="password" maxlength="32" placeholder="' + esc(t("rooms.passwordPlaceholder")) + '"></div>' +
      '<div class="form-row"><label class="form-label" for="rm-max">' + esc(t("rooms.maxLabel")) + '</label><input id="rm-max" class="input" type="number" min="1" max="32" step="1" value="8" inputmode="numeric"></div>' +
      '<div class="form-row span-2"><label class="form-label" for="rm-address">' + esc(t("rooms.addressLabel")) + '</label><input id="rm-address" class="input" type="text" maxlength="80" placeholder="' + esc(t("rooms.addressPlaceholder")) + '"><div class="field-hint">' + esc(t("rooms.addressHint")) + "</div></div>" +
      '<div class="form-row span-2"><label class="check-row"><input id="rm-official" type="checkbox"><span>' + esc(t("rooms.officialLabel")) + "</span></label><div class=\"field-hint\">" + esc(t("rooms.officialHint")) + "</div></div>" +
      "</div>" +
      '<div class="rm-form-foot">' +
      '<div class="rm-form-note">' + icon("shield", 13) + "<span>" + esc(t("rooms.accountModeNote")) + "</span></div>" +
      '<button type="submit" class="btn btn-primary" id="rm-create-btn" data-act="create">' + icon("plus", 15) + "<span>" + esc(t("rooms.createBtn")) + "</span></button>" +
      "</div>" +
      "</form>" +
      "</section>"
    );
  }
  function renderAll() {
    if (!root) return;
    if (!loggedIn()) {
      root.innerHTML =
        '<div class="page-head"><div class="page-head-main">' +
        '<div class="eyebrow">' + esc(t("nav.roomsEyebrow")) + "</div>" +
        '<h1 class="page-title">' + esc(t("nav.rooms")) + "</h1>" +
        '<p class="page-sub">' + esc(t("rooms.sub")) + "</p>" +
        "</div></div>" +
        '<section class="card gate-card">' +
        '<span class="gate-ic">' + icon("server", 44) + "</span>" +
        '<h2 class="gate-title">' + esc(t("rooms.loginTitle")) + "</h2>" +
        '<p class="gate-sub">' + esc(t("rooms.loginSub")) + "</p>" +
        '<button type="button" class="btn btn-primary" data-act="login">' + icon("login", 16) + "<span>" + esc(t("rooms.loginBtn")) + "</span></button>" +
        "</section>";
      return;
    }
    root.innerHTML =
      '<div class="page-head">' +
      '<div class="page-head-main">' +
      '<div class="eyebrow">' + esc(t("nav.roomsEyebrow")) + "</div>" +
      '<h1 class="page-title">' + esc(t("nav.rooms")) + "</h1>" +
      '<p class="page-sub">' + esc(t("rooms.sub")) + "</p>" +
      "</div>" +
      '<div class="page-actions">' +
      '<span class="rm-status" id="rm-status"></span>' +
      '<button type="button" class="btn btn-ghost" data-act="reload">' + icon("refresh", 16) + "<span>" + esc(t("common.refresh")) + "</span></button>" +
      "</div>" +
      "</div>" +
      '<div class="rooms-grid">' +
      '<div class="rooms-col">' +
      formHtml() +
      '<section class="card rm-mine-card">' +
      '<div class="rm-sec-head">' +
      '<div class="rm-sec-title">' + icon("layers", 16) + "<span>" + esc(t("rooms.mineTitle")) + "</span></div>" +
      '<span class="rm-sec-sub">' + esc(t("rooms.mineSub")) + "</span>" +
      "</div>" +
      '<div id="rm-mine"></div>' +
      "</section>" +
      "</div>" +
      '<div class="rooms-col">' +
      '<section class="card rm-lobby-wrap">' +
      '<div class="rm-sec-head">' +
      '<div class="rm-sec-title">' + icon("server", 16) + "<span>" + esc(t("rooms.lobbyTitle")) + "</span></div>" +
      '<span class="rm-sec-sub">' + esc(t("rooms.lobbySub")) + "</span>" +
      "</div>" +
      '<div id="rm-lobby" class="rm-lobby"></div>' +
      "</section>" +
      "</div>" +
      "</div>";
    updateStatus();
    renderLobby();
    renderMine();
  }

  /* ------------------------------------------------------------------ */
  /* Events                                                             */
  /* ------------------------------------------------------------------ */
  let syncPw = false;
  function onChange(e) {
    if (!e.target || e.target.id !== "rm-mode" || !root) return;
    const row = root.querySelector("#rm-pw-row");
    if (row) row.hidden = e.target.value !== "password";
  }
  function onSubmit(e) {
    const form = e.target && e.target.closest ? e.target.closest("#rm-form") : null;
    if (form) {
      e.preventDefault();
      createRoom(root ? root.querySelector("#rm-create-btn") : null);
    }
  }
  async function onClick(e) {
    if (!root) return;
    const btn = e.target.closest("[data-act]");
    if (!btn) return;
    const act = btn.dataset.act;
    const id = btn.dataset.id || "";
    if (act === "login") {
      if (MC.openLogin) MC.openLogin();
    } else if (act === "reload") {
      loadAll(false);
    } else if (act === "create") {
      createRoom(btn);
    } else if (act === "join") {
      const room = S.lobby.find((r) => r.id === id);
      if (room) joinRoom(room);
    } else if (act === "copy-lobby") {
      const room = S.lobby.find((r) => r.id === id);
      if (room) copyAddress(room);
    } else if (act === "copy-mine") {
      const room = S.mine.find((r) => r.id === id);
      if (room) copyAddress(room);
    } else if (act === "leave") {
      const room = S.mine.find((r) => r.id === id);
      if (room) leaveRoom(room);
    } else if (act === "close") {
      const room = S.mine.find((r) => r.id === id);
      if (room) closeRoom(room);
    } else if (act === "select-room") {
      selectRoom(id);
    }
  }

  function mount(host) {
    root = host;
    S.mounted = true;
    host.addEventListener("click", onClick);
    host.addEventListener("change", onChange);
    host.addEventListener("submit", onSubmit);
    S.loading = false;
    S.loaded = false;
    S.error = "";
    S.lobby = [];
    S.lobbyError = "";
    S.mine = [];
    S.mineError = "";
    S.details = {};
    S.creating = false;
    S.joiningId = "";
    S.busyId = "";
    unsubs.push(MC.bus.on("auth", () => {
      if (!S.mounted) return;
      S.loaded = false;
      S.lobby = [];
      S.mine = [];
      S.details = {};
      if (loggedIn()) {
        renderAll();
        loadAll(false);
        startTimers();
      } else {
        stopTimers();
        renderAll();
      }
    }));
    unsubs.push(MC.bus.on("language", () => {
      if (S.mounted) renderAll();
    }));
    renderAll();
    if (loggedIn()) {
      loadAll(false);
      startTimers();
    }
    return {
      cleanup() {
        S.mounted = false;
        stopTimers();
        host.removeEventListener("click", onClick);
        host.removeEventListener("change", onChange);
        host.removeEventListener("submit", onSubmit);
        unsubs.splice(0).forEach((fn) => fn());
        root = null;
      },
    };
  }

  MC.pages = MC.pages || {};
  MC.pages["rooms"] = { titleKey: "nav.rooms", mount: mount };
})();
