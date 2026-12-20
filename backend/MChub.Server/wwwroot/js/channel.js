/* MChub game channel: friends (QQ style), and placeholder pages for mail/forum/plaza. */
(function () {
  "use strict";
  const MC = window.MC;
  const t = MC.t;
  const esc = MC.esc;
  const icon = MC.icon;
  const state = MC.state;

  const TAG_KEYS = { normal: "channel.tagNormal", mute: "channel.tagMute", special: "channel.tagSpecial" };
  const TAGS = ["normal", "mute", "special"];

  const S = {
    mounted: false,
    loading: false,
    loaded: false,
    error: "",
    friends: [],
    requests: [],
    query: "",
    selectedId: "",
    bulk: false,
    picked: new Set(),
    messages: [],
    msgLoading: false,
    msgError: "",
    msgKey: "",
    draft: "",
    sending: false,
    pollTimer: null,
    searchTimer: null,
  };

  let root = null;
  const unsubs = [];

  function clearState() {
    S.loading = false;
    S.loaded = false;
    S.error = "";
    S.friends = [];
    S.requests = [];
    S.selectedId = "";
    S.bulk = false;
    S.picked = new Set();
    S.messages = [];
    S.msgLoading = false;
    S.msgError = "";
    S.msgKey = "";
    S.draft = "";
    S.sending = false;
  }

  function loggedIn() {
    return !!(state.user && (state.user.id || state.user.username));
  }
  function msgKey(list) {
    if (!list.length) return "0";
    const last = list[list.length - 1];
    return list.length + ":" + (last.id || "") + ":" + (last.sentAt || "");
  }
  function normalizeMsg(list) {
    if (!Array.isArray(list)) return [];
    const arr = list
      .filter((m) => m && (m.text != null || m.content != null))
      .map((m) => ({
        id: String(m.id || ""),
        fromUserId: String(m.fromUserId || m.senderId || ""),
        text: String(m.text != null ? m.text : m.content || ""),
        sentAt: m.sentAt || m.createdAt || "",
        readAt: m.readAt || null,
      }));
    arr.sort((a, b) => {
      const ta = new Date(a.sentAt).getTime() || 0;
      const tb = new Date(b.sentAt).getTime() || 0;
      return ta - tb;
    });
    return arr;
  }
  function friendName(f) {
    return f.remark ? f.remark : f.username;
  }
  function tagBadge(tag) {
    if (tag === "special") return '<span class="tag-badge tag-special">' + icon("star", 11) + "<span>" + esc(t("channel.tagSpecial")) + "</span></span>";
    if (tag === "mute") return '<span class="tag-badge tag-mute">' + icon("shield", 11) + "<span>" + esc(t("channel.tagMute")) + "</span></span>";
    return "";
  }
  function friendById(id) {
    return S.friends.find((f) => f.id === id) || null;
  }

  /* ------------------------------------------------------------------ */
  /* Data loading                                                       */
  /* ------------------------------------------------------------------ */
  async function loadFriends() {
    if (!loggedIn()) return;
    S.loading = true;
    if (!S.loaded) renderAll();
    try {
      const data = await MC.api("/api/friends");
      const list = (Array.isArray(data) ? data : data && Array.isArray(data.items) ? data.items : []).map((f) => ({
        id: String(f.id || f.userId || ""),
        username: String(f.username || f.name || "?"),
        level: Number(f.level) || 0,
        online: !!f.online,
        remark: String(f.remark || ""),
        tag: TAGS.includes(f.tag) ? f.tag : "normal",
      }));
      S.friends = list.filter((f) => f.id);
      S.error = "";
      S.loaded = true;
      if (S.selectedId && !friendById(S.selectedId)) {
        S.selectedId = "";
        S.messages = [];
        S.msgKey = "";
      }
      if (!S.selectedId && S.friends.length) {
        S.selectedId = S.friends[0].id;
        loadMessages();
      }
    } catch (e) {
      S.error = MC.errText(e);
      S.loaded = true;
    }
    S.loading = false;
    if (S.mounted) {
      renderAll();
      if (S.selectedId) scrollBottom();
    }
  }

  async function loadRequests() {
    if (!loggedIn()) return;
    try {
      const data = await MC.api("/api/friends/requests");
      const list = (Array.isArray(data) ? data : []).map((r) => ({
        id: String(r.id || ""),
        fromUserId: String(r.fromUserId || r.userId || ""),
        username: String(r.fromUsername || r.username || "?"),
        createdAt: r.createdAt || "",
      }));
      S.requests = list.filter((r) => r.id);
      if (S.mounted) renderRequests();
    } catch (e) {
      /* requests are secondary; silent fail keeps the page usable */
    }
  }

  async function loadMessages(silent) {
    const fid = S.selectedId;
    if (!fid || !loggedIn()) return;
    if (!silent) {
      S.msgLoading = true;
      S.msgError = "";
      S.messages = [];
      S.msgKey = "";
      renderChat();
    }
    try {
      const data = await MC.api("/api/messages/" + encodeURIComponent(fid) + "?limit=50");
      if (S.selectedId !== fid) return;
      const list = normalizeMsg(data);
      const key = msgKey(list);
      const changed = key !== S.msgKey;
      S.messages = list;
      S.msgKey = key;
      S.msgError = "";
      S.msgLoading = false;
      if (S.mounted && (changed || !silent)) {
        renderChat();
        scrollBottom();
      }
    } catch (e) {
      if (S.selectedId !== fid) return;
      S.msgLoading = false;
      if (!silent) {
        S.msgError = MC.errText(e);
        renderChat();
      }
    }
  }

  function startPolling() {
    stopPolling();
    S.pollTimer = setInterval(() => {
      if (!S.mounted || !loggedIn() || !S.selectedId) return;
      if (S.sending || S.msgLoading) return;
      if (document.hidden) return;
      loadMessages(true);
    }, 3000);
  }
  function stopPolling() {
    if (S.pollTimer) {
      clearInterval(S.pollTimer);
      S.pollTimer = null;
    }
  }
  function scrollBottom(force) {
    const box = root && root.querySelector("#ch-messages");
    if (!box) return;
    box.scrollTop = box.scrollHeight;
  }

  /* ------------------------------------------------------------------ */
  /* Actions                                                            */
  /* ------------------------------------------------------------------ */
  async function selectFriend(id) {
    if (S.bulk) {
      togglePick(id);
      return;
    }
    if (S.selectedId === id) return;
    S.selectedId = id;
    S.messages = [];
    S.msgKey = "";
    S.msgError = "";
    S.draft = "";
    renderAll();
    loadMessages();
  }
  function togglePick(id) {
    if (S.picked.has(id)) S.picked.delete(id);
    else S.picked.add(id);
    renderFriends();
  }
  function toggleBulk(force) {
    S.bulk = typeof force === "boolean" ? force : !S.bulk;
    S.picked = new Set();
    renderFriends();
    renderToolbar();
  }
  async function doBulkDelete() {
    const ids = Array.from(S.picked);
    if (!ids.length) {
      MC.toast(t("channel.bulkEmpty"), "warn");
      return;
    }
    MC.dialog({
      title: t("channel.bulkConfirmTitle", { n: ids.length }),
      body: '<p class="dialog-text">' + esc(t("channel.bulkConfirmBody", { n: ids.length })) + "</p>",
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t("channel.bulkDeleteBtn", { n: ids.length }),
          variant: "danger",
          onClick: async () => {
            try {
              const res = await MC.api("/api/friends/bulk-delete", { method: "POST", body: { userIds: ids } });
              MC.toast(t("channel.bulkDone", { n: (res && res.removed) != null ? res.removed : ids.length }), "success");
              S.bulk = false;
              S.picked = new Set();
              if (ids.includes(S.selectedId)) {
                S.selectedId = "";
                S.messages = [];
                S.msgKey = "";
              }
              await loadFriends();
            } catch (e) {
              MC.toast(MC.errText(e), "error");
            }
          },
        },
      ],
    });
  }
  function openAddFriend() {
    MC.dialog({
      title: t("channel.addFriendTitle"),
      body:
        '<div class="form-stack">' +
        '<p class="hint-line">' + esc(t("channel.addFriendHint")) + "</p>" +
        '<input id="ch-add-username" class="input" type="text" maxlength="40" autocomplete="off" placeholder="' + esc(t("channel.addFriendPlaceholder")) + '">' +
        "</div>",
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t("channel.addFriendSend"),
          variant: "primary",
          onClick: async ({ box, setBusy }) => {
            const input = box.querySelector("#ch-add-username");
            const v = (input && input.value ? input.value : "").trim();
            if (!v) {
              MC.toast(t("channel.addFriendEmpty"), "warn");
              return false;
            }
            setBusy(true);
            try {
              await MC.api("/api/friends/requests", { method: "POST", body: { username: v } });
              MC.toast(t("channel.addFriendSent", { username: v }), "success");
              await loadRequests();
              return true;
            } catch (e) {
              MC.toast(MC.errText(e), "error");
              setBusy(false);
              return false;
            }
          },
        },
      ],
    });
  }
  function openEditFriend(f) {
    const body =
      '<div class="form-stack">' +
      '<div class="form-row">' +
      '<label class="form-label" for="ch-edit-remark">' + esc(t("channel.remark")) + "</label>" +
      '<input id="ch-edit-remark" class="input" type="text" maxlength="20" autocomplete="off" value="' + esc(f.remark || "") + '" placeholder="' + esc(t("channel.remarkPlaceholder")) + '">' +
      '<div class="field-hint">' + esc(t("channel.remarkHint")) + "</div>" +
      "</div>" +
      '<div class="form-row">' +
      '<label class="form-label" for="ch-edit-tag">' + esc(t("channel.tag")) + "</label>" +
      '<select id="ch-edit-tag" class="select">' +
      TAGS.map((g) => '<option value="' + g + '"' + (f.tag === g ? " selected" : "") + ">" + esc(t(TAG_KEYS[g])) + "</option>").join("") +
      "</select>" +
      '<div class="field-hint">' + esc(t("channel.tagHint")) + "</div>" +
      "</div>" +
      "</div>";
    MC.dialog({
      title: t("channel.editFriend"),
      body,
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t("common.save"),
          variant: "primary",
          onClick: async ({ box, setBusy }) => {
            const remarkEl = box.querySelector("#ch-edit-remark");
            const tagEl = box.querySelector("#ch-edit-tag");
            const remark = (remarkEl && remarkEl.value ? remarkEl.value : "").trim();
            const tag = tagEl && TAGS.includes(tagEl.value) ? tagEl.value : "normal";
            if (remark.length > 20) {
              MC.toast(t("channel.remarkTooLong"), "warn");
              return false;
            }
            setBusy(true);
            try {
              await MC.api("/api/friends/" + encodeURIComponent(f.id) + "/tag", { method: "PUT", body: { tag, remark } });
              MC.toast(t("channel.tagSaved"), "success");
              await loadFriends();
              return true;
            } catch (e) {
              MC.toast(MC.errText(e), "error");
              setBusy(false);
              return false;
            }
          },
        },
      ],
    });
  }
  function removeFriend(f) {
    MC.dialog({
      title: t("channel.removeFriendTitle", { name: friendName(f) }),
      body: '<p class="dialog-text">' + esc(t("channel.removeFriendBody", { name: friendName(f) })) + "</p>",
      actions: [
        { label: t("common.cancel"), variant: "ghost" },
        {
          label: t("channel.removeFriend"),
          variant: "danger",
          onClick: async () => {
            try {
              await MC.api("/api/friends/" + encodeURIComponent(f.id), { method: "DELETE" });
              MC.toast(t("channel.removed", { name: friendName(f) }), "success");
              if (S.selectedId === f.id) {
                S.selectedId = "";
                S.messages = [];
                S.msgKey = "";
              }
              await loadFriends();
            } catch (e) {
              MC.toast(MC.errText(e), "error");
            }
          },
        },
      ],
    });
  }
  async function acceptRequest(r) {
    try {
      await MC.api("/api/friends/requests/" + encodeURIComponent(r.id) + "/accept", { method: "POST", body: {} });
      MC.toast(t("channel.accepted", { name: r.username }), "success");
      await loadRequests();
      await loadFriends();
    } catch (e) {
      MC.toast(MC.errText(e), "error");
    }
  }
  async function ignoreRequest(r) {
    try {
      await MC.api("/api/friends/requests/" + encodeURIComponent(r.id), { method: "DELETE" });
      MC.toast(t("channel.ignored", { name: r.username }), "info");
      await loadRequests();
    } catch (e) {
      if (e && e.status === 404) MC.toast(t("channel.ignoreUnsupported"), "warn");
      else MC.toast(MC.errText(e), "error");
    }
  }
  async function sendMessage() {
    const fid = S.selectedId;
    const text = String(S.draft || "").trim();
    if (!fid || S.sending) return;
    if (!text) return;
    if (text.length > 2000) {
      MC.toast(t("channel.msgTooLong"), "warn");
      return;
    }
    S.sending = true;
    S.msgError = "";
    renderComposer();
    try {
      const res = await MC.api("/api/messages/" + encodeURIComponent(fid), { method: "POST", body: { text } });
      if (S.selectedId !== fid) return;
      S.draft = "";
      if (res && (res.id || res.text != null)) {
        const list = S.messages.concat(normalizeMsg([res]));
        const key = msgKey(list);
        if (key !== S.msgKey) {
          S.messages = list;
          S.msgKey = key;
          renderChat();
        }
      }
      await loadMessages(true);
      scrollBottom(true);
    } catch (e) {
      S.msgError = e && e.status === 403 ? t("channel.notFriend") : MC.errText(e);
      MC.toast(S.msgError, "error");
      renderChat();
    } finally {
      S.sending = false;
      if (S.mounted) renderComposer();
    }
  }

  /* ------------------------------------------------------------------ */
  /* Rendering                                                          */
  /* ------------------------------------------------------------------ */
  function requestsHtml() {
    if (!S.requests.length) return "";
    return (
      '<div class="ch-requests">' +
      '<div class="ch-sec-title">' + icon("mail", 14) + "<span>" + esc(t("channel.requestsTitle", { n: S.requests.length })) + "</span></div>" +
      S.requests
        .map(
          (r) =>
            '<div class="ch-req">' +
            MC.avatarHtml(r.username, { size: 28 }) +
            '<span class="ch-req-name" title="' + esc(r.username) + '">' + esc(r.username) + "</span>" +
            '<span class="ch-req-actions">' +
            '<button type="button" class="btn btn-primary btn-xs" data-act="accept" data-req="' + esc(r.id) + '">' + esc(t("channel.accept")) + "</button>" +
            '<button type="button" class="btn btn-ghost btn-xs" data-act="ignore" data-req="' + esc(r.id) + '">' + esc(t("channel.ignore")) + "</button>" +
            "</span>" +
            "</div>"
        )
        .join("") +
      "</div>"
    );
  }

  function filteredFriends() {
    const q = S.query.trim().toLowerCase();
    if (!q) return S.friends;
    return S.friends.filter((f) => f.username.toLowerCase().includes(q) || (f.remark || "").toLowerCase().includes(q));
  }

  function renderRequests() {
    const box = root && root.querySelector("#ch-requests");
    if (!box) return;
    box.innerHTML = requestsHtml();
  }

  function renderToolbar() {
    const box = root && root.querySelector("#ch-list-tools");
    if (!box) return;
    const sel = S.picked.size;
    box.innerHTML = S.bulk
      ? '<button type="button" class="btn btn-ghost btn-sm" data-act="bulk-cancel">' + icon("x", 14) + "<span>" + esc(t("channel.bulkCancel")) + "</span></button>" +
        '<button type="button" class="btn btn-danger btn-sm" data-act="bulk-delete"' + (sel ? "" : " disabled") + ">" + icon("trash", 14) + "<span>" + esc(t("channel.bulkDelete", { n: sel })) + "</span></button>"
      : '<button type="button" class="btn btn-ghost btn-sm" data-act="add-friend">' + icon("plus", 14) + "<span>" + esc(t("channel.addFriend")) + "</span></button>" +
        '<button type="button" class="btn btn-ghost btn-sm" data-act="bulk-mode"' + (S.friends.length ? "" : " disabled") + ">" + icon("check", 14) + "<span>" + esc(t("channel.bulkMode")) + "</span></button>";
  }

  function renderFriends() {
    const box = root && root.querySelector("#ch-friends");
    if (!box) return;
    if (S.loading && !S.loaded) {
      box.innerHTML = '<div class="empty-state"><span class="spinner"></span><div class="empty-sub">' + esc(t("channel.loading")) + "</div></div>";
      return;
    }
    if (S.error) {
      box.innerHTML =
        '<div class="empty-state">' +
        '<span class="state-ic">' + icon("alert", 30) + "</span>" +
        '<div class="empty-title">' + esc(t("channel.loadFailed")) + "</div>" +
        '<div class="empty-sub">' + esc(S.error) + "</div>" +
        '<button type="button" class="btn btn-primary btn-sm" data-act="reload">' + icon("refresh", 14) + "<span>" + esc(t("common.retry")) + "</span></button>" +
        "</div>";
      return;
    }
    const list = filteredFriends();
    if (!S.friends.length) {
      box.innerHTML =
        '<div class="empty-state">' +
        '<span class="state-ic">' + icon("users", 32) + "</span>" +
        '<div class="empty-title">' + esc(t("channel.noFriends")) + "</div>" +
        '<div class="empty-sub">' + esc(t("channel.noFriendsSub")) + "</div>" +
        '<button type="button" class="btn btn-primary btn-sm" data-act="add-friend">' + icon("plus", 14) + "<span>" + esc(t("channel.addFriend")) + "</span></button>" +
        "</div>";
      return;
    }
    if (!list.length) {
      box.innerHTML = '<div class="empty-state compact"><div class="empty-sub">' + esc(t("channel.noMatch")) + "</div></div>";
      return;
    }
    box.innerHTML = list
      .map((f) => {
        const active = f.id === S.selectedId && !S.bulk;
        const picked = S.picked.has(f.id);
        return (
          '<div class="ch-friend' + (active ? " active" : "") + (picked ? " picked" : "") + '" role="button" tabindex="0" data-friend="' + esc(f.id) + '">' +
          (S.bulk ? '<span class="ch-check' + (picked ? " on" : "") + '">' + (picked ? icon("check", 12) : "") + "</span>" : "") +
          '<span class="ch-av">' + MC.avatarHtml(f.username, { size: 36 }) + '<span class="online-dot' + (f.online ? " on" : "") + '"></span></span>' +
          '<span class="ch-fmain">' +
          '<span class="ch-fname">' + esc(friendName(f)) + (f.remark ? '<span class="ch-fuser">@' + esc(f.username) + "</span>" : "") + "</span>" +
          '<span class="ch-fmeta">' +
          (f.level ? '<span class="ch-level">Lv.' + esc(f.level) + "</span>" : "") +
          tagBadge(f.tag) +
          '<span class="ch-online-text">' + esc(f.online ? t("channel.friendOnline") : t("channel.friendOffline")) + "</span>" +
          "</span>" +
          "</span>" +
          (S.bulk
            ? ""
            : '<span class="ch-factions">' +
              '<button type="button" class="icon-btn icon-btn-sm" data-act="edit-friend" data-id="' + esc(f.id) + '" title="' + esc(t("channel.editFriend")) + '" aria-label="' + esc(t("channel.editFriend")) + '">' + icon("edit", 14) + "</button>" +
              '<button type="button" class="icon-btn icon-btn-sm danger" data-act="remove-friend" data-id="' + esc(f.id) + '" title="' + esc(t("channel.removeFriend")) + '" aria-label="' + esc(t("channel.removeFriend")) + '">' + icon("trash", 14) + "</button>" +
              "</span>") +
          "</div>"
        );
      })
      .join("");
  }

  function chatHeaderHtml() {
    const f = friendById(S.selectedId);
    if (!f) return "";
    return (
      '<span class="ch-av">' + MC.avatarHtml(f.username, { size: 38 }) + '<span class="online-dot' + (f.online ? " on" : "") + '"></span></span>' +
      '<span class="ch-chat-head-main">' +
      '<span class="ch-chat-name">' + esc(friendName(f)) + (f.remark ? '<span class="ch-fuser">@' + esc(f.username) + "</span>" : "") + "</span>" +
      '<span class="ch-chat-sub">' + esc(f.online ? t("channel.friendOnline") : t("channel.friendOffline")) + (f.level ? " · Lv." + esc(f.level) : "") + "</span>" +
      "</span>" +
      '<span class="ch-chat-tags">' + tagBadge(f.tag) + "</span>"
    );
  }

  function messagesHtml() {
    if (S.msgLoading) return '<div class="empty-state compact"><span class="spinner"></span><div class="empty-sub">' + esc(t("channel.msgLoading")) + "</div></div>";
    if (S.msgError) {
      return (
        '<div class="empty-state compact">' +
        '<span class="state-ic">' + icon("alert", 28) + "</span>" +
        '<div class="empty-title">' + esc(t("channel.msgLoadFailed")) + "</div>" +
        '<div class="empty-sub">' + esc(S.msgError) + "</div>" +
        '<button type="button" class="btn btn-primary btn-sm" data-act="reload-msg">' + icon("refresh", 14) + "<span>" + esc(t("common.retry")) + "</span></button>" +
        "</div>"
      );
    }
    if (!S.messages.length) {
      return (
        '<div class="empty-state compact">' +
        '<span class="state-ic">' + icon("chat", 30) + "</span>" +
        '<div class="empty-sub">' + esc(t("channel.msgEmpty")) + "</div>" +
        "</div>"
      );
    }
    const myId = state.user ? String(state.user.id || "") : "";
    const f = friendById(S.selectedId);
    let lastDay = "";
    return S.messages
      .map((m) => {
        const mine = myId && m.fromUserId === myId;
        const d = m.sentAt ? new Date(m.sentAt) : null;
        let sep = "";
        if (d && !isNaN(d.getTime())) {
          const day = d.getFullYear() + "-" + (d.getMonth() + 1) + "-" + d.getDate();
          if (day !== lastDay) {
            lastDay = day;
            sep = '<div class="ch-day">' + esc(MC.fmt.dateLong(d)) + "</div>";
          }
        }
        return (
          sep +
          '<div class="ch-msg' + (mine ? " me" : "") + '">' +
          (!mine ? MC.avatarHtml(f ? f.username : "?", { size: 30, cls: "ch-msg-av" }) : "") +
          '<div class="ch-bubble-wrap">' +
          '<div class="ch-bubble' + (mine ? " me" : "") + '">' + esc(m.text) + "</div>" +
          '<div class="ch-time">' + esc(MC.fmt.dateTime(m.sentAt)) + (mine && m.readAt ? " · " + esc(t("channel.read")) : "") + "</div>" +
          "</div>" +
          (mine ? MC.avatarHtml(state.user ? state.user.username : "me", { size: 30, url: state.user ? state.user.avatarUrl : "", cls: "ch-msg-av" }) : "") +
          "</div>"
        );
      })
      .join("");
  }

  function renderChat() {
    if (!root) return;
    const head = root.querySelector("#ch-chat-head");
    const box = root.querySelector("#ch-messages");
    const err = root.querySelector("#ch-msg-error");
    if (head) head.innerHTML = chatHeaderHtml();
    if (box) box.innerHTML = messagesHtml();
    if (err) {
      err.innerHTML = S.msgError && !S.msgError.startsWith("x") ? "" : "";
      err.className = "ch-msg-error";
    }
  }
  function renderComposer() {
    if (!root) return;
    const btn = root.querySelector("#ch-send-btn");
    const ta = root.querySelector("#ch-input");
    const err = root.querySelector("#ch-msg-error");
    if (btn) btn.disabled = S.sending || !String(S.draft || "").trim();
    if (ta && ta.value !== S.draft && document.activeElement !== ta) ta.value = S.draft;
    if (err) {
      err.textContent = "";
      err.className = "ch-msg-error";
    }
  }

  function renderChatPane() {
    const box = root && root.querySelector("#ch-chat");
    if (!box) return;
    if (!S.selectedId) {
      box.innerHTML =
        '<div class="empty-state ch-chat-empty">' +
        '<span class="state-ic">' + icon("chat", 40) + "</span>" +
        '<div class="empty-title">' + esc(t("channel.selectFriend")) + "</div>" +
        '<div class="empty-sub">' + esc(t("channel.selectFriendSub")) + "</div>" +
        "</div>";
      return;
    }
    const f = friendById(S.selectedId);
    if (!f) {
      box.innerHTML = '<div class="empty-state ch-chat-empty"><div class="empty-sub">' + esc(t("channel.selectFriendSub")) + "</div></div>";
      return;
    }
    box.innerHTML =
      '<div class="ch-chat-head" id="ch-chat-head">' + chatHeaderHtml() + "</div>" +
      '<div class="ch-messages" id="ch-messages">' + messagesHtml() + "</div>" +
      '<div class="ch-composer">' +
      '<div class="ch-msg-error" id="ch-msg-error"></div>' +
      '<div class="ch-composer-row">' +
      '<textarea id="ch-input" class="ch-input" rows="1" maxlength="2000" placeholder="' + esc(t("channel.msgPlaceholder")) + '" aria-label="' + esc(t("channel.msgPlaceholder")) + '">' + esc(S.draft || "") + "</textarea>" +
      '<button type="button" class="btn btn-primary ch-send" id="ch-send-btn" data-act="send"' + (S.sending || !String(S.draft || "").trim() ? " disabled" : "") + ">" + icon("play", 15) + "<span>" + esc(t("channel.send")) + "</span></button>" +
      "</div>" +
      '<div class="ch-composer-hint">' + esc(t("channel.enterHint")) + "</div>" +
      "</div>";
  }
  function renderChatError() {
    if (!root) return;
    const err = root.querySelector("#ch-msg-error");
    if (!err) return;
    err.textContent = S.msgError && !S.msgError.startsWith("x") ? S.msgError : "";
  }

  function renderAll() {
    if (!root) return;
    if (!loggedIn()) {
      root.innerHTML =
        '<div class="page-head"><div class="page-head-main">' +
        '<div class="eyebrow">' + esc(t("nav.channelEyebrow")) + "</div>" +
        '<h1 class="page-title">' + esc(t("nav.friends")) + "</h1>" +
        '<p class="page-sub">' + esc(t("channel.friendsSub")) + "</p>" +
        "</div></div>" +
        '<section class="card gate-card">' +
        '<span class="gate-ic">' + icon("users", 44) + "</span>" +
        '<h2 class="gate-title">' + esc(t("channel.loginTitle")) + "</h2>" +
        '<p class="gate-sub">' + esc(t("channel.loginSub")) + "</p>" +
        '<button type="button" class="btn btn-primary" data-act="login">' + icon("login", 16) + "<span>" + esc(t("channel.loginBtn")) + "</span></button>" +
        "</section>";
      return;
    }
    root.innerHTML =
      '<div class="page-head">' +
      '<div class="page-head-main">' +
      '<div class="eyebrow">' + esc(t("nav.channelEyebrow")) + "</div>" +
      '<h1 class="page-title">' + esc(t("nav.friends")) + "</h1>" +
      '<p class="page-sub">' + esc(t("channel.friendsSub")) + "</p>" +
      "</div>" +
      '<div class="page-actions">' +
      '<button type="button" class="btn btn-ghost" data-act="reload">' + icon("refresh", 16) + "<span>" + esc(t("common.refresh")) + "</span></button>" +
      "</div>" +
      "</div>" +
      '<div class="channel-grid">' +
      '<section class="card ch-list-card">' +
      '<div class="ch-list-head">' +
      '<label class="search-box ch-search"><span class="search-ic">' + icon("search", 15) + '</span><input id="ch-search" type="search" autocomplete="off" value="' + esc(S.query) + '" placeholder="' + esc(t("channel.searchPlaceholder")) + '" aria-label="' + esc(t("channel.searchPlaceholder")) + '"></label>' +
      '<div class="ch-list-tools" id="ch-list-tools"></div>' +
      "</div>" +
      '<div id="ch-requests"></div>' +
      '<div class="ch-friends" id="ch-friends"></div>' +
      "</section>" +
      '<section class="card ch-chat" id="ch-chat"></section>' +
      "</div>";
    renderToolbar();
    renderRequests();
    renderFriends();
    renderChatPane();
    if (S.selectedId) scrollBottom();
  }

  /* ------------------------------------------------------------------ */
  /* Events                                                             */
  /* ------------------------------------------------------------------ */
  function onClick(e) {
    if (!root) return;
    const actBtn = e.target.closest("[data-act]");
    if (actBtn) {
      const act = actBtn.dataset.act;
      if (act === "login") {
        if (MC.openLogin) MC.openLogin();
      } else if (act === "reload") {
        loadFriends();
        loadRequests();
      } else if (act === "reload-msg") {
        loadMessages();
      } else if (act === "add-friend") {
        openAddFriend();
      } else if (act === "bulk-mode") {
        toggleBulk(true);
      } else if (act === "bulk-cancel") {
        toggleBulk(false);
      } else if (act === "bulk-delete") {
        doBulkDelete();
      } else if (act === "accept") {
        const r = S.requests.find((x) => x.id === actBtn.dataset.req);
        if (r) acceptRequest(r);
      } else if (act === "ignore") {
        const r = S.requests.find((x) => x.id === actBtn.dataset.req);
        if (r) ignoreRequest(r);
      } else if (act === "edit-friend") {
        const f = friendById(actBtn.dataset.id);
        if (f) openEditFriend(f);
      } else if (act === "remove-friend") {
        const f = friendById(actBtn.dataset.id);
        if (f) removeFriend(f);
      } else if (act === "send") {
        sendMessage();
      }
      return;
    }
    const row = e.target.closest("[data-friend]");
    if (row && root.contains(row)) selectFriend(row.dataset.friend);
  }
  function onInput(e) {
    if (!e.target) return;
    if (e.target.id === "ch-search") {
      S.query = e.target.value || "";
      clearTimeout(S.searchTimer);
      S.searchTimer = setTimeout(() => {
        if (S.mounted) renderFriends();
      }, 120);
    } else if (e.target.id === "ch-input") {
      S.draft = e.target.value || "";
      S.draft = S.draft.slice(0, 2000);
      renderComposer();
    }
  }
  function onKeydown(e) {
    if (!e.target) return;
    if (e.target.id === "ch-input" && e.key === "Enter" && !e.shiftKey && !e.isComposing) {
      e.preventDefault();
      sendMessage();
    } else if (e.target.id === "ch-friend" || (e.target.classList && e.target.classList.contains("ch-friend"))) {
      if (e.key === "Enter" || e.key === " ") {
        e.preventDefault();
        const row = e.target.closest("[data-friend]");
        if (row) selectFriend(row.dataset.friend);
      }
    }
  }
  document.addEventListener("keydown", onKeydown);

  function mount(host) {
    root = host;
    S.mounted = true;
    host.addEventListener("click", onClick);
    host.addEventListener("input", onInput);
    S.query = "";
    S.error = "";
    clearState();
    unsubs.push(MC.bus.on("auth", () => {
      if (!S.mounted) return;
      clearState();
      if (loggedIn()) {
        loadFriends();
        loadRequests();
        startPolling();
      } else {
        stopPolling();
        renderAll();
      }
    }));
    unsubs.push(MC.bus.on("language", () => {
      if (!S.mounted) return;
      if (loggedIn()) renderAll();
      else renderAll();
    }));
    unsubs.push(MC.bus.on("avatar", () => {
      if (S.mounted && loggedIn()) renderChat();
    }));
    renderAll();
    if (loggedIn()) {
      loadFriends();
      loadRequests();
      startPolling();
    }
    return {
      cleanup() {
        S.mounted = false;
        stopPolling();
        clearTimeout(S.searchTimer);
        host.removeEventListener("click", onClick);
        host.removeEventListener("input", onInput);
        unsubs.splice(0).forEach((fn) => fn());
        root = null;
      },
    };
  }

  /* ------------------------------------------------------------------ */
  /* Placeholder pages                                                  */
  /* ------------------------------------------------------------------ */
  function makePlaceholder(cfg) {
    let r = null;
    const offs = [];
    function draw() {
      if (!r) return;
      r.innerHTML =
        '<div class="page-head"><div class="page-head-main">' +
        '<div class="eyebrow">' + esc(t(cfg.eyebrowKey)) + "</div>" +
        '<h1 class="page-title">' + esc(t(cfg.titleKey)) + "</h1>" +
        '<p class="page-sub">' + esc(t(cfg.subKey)) + "</p>" +
        "</div></div>" +
        '<section class="card gate-card placeholder-card">' +
        '<span class="gate-ic">' + icon(cfg.iconName, 46) + "</span>" +
        '<span class="soon-pill">' + icon("clock", 13) + "<span>" + esc(t("placeholder.soon")) + "</span></span>" +
        '<h2 class="gate-title">' + esc(t(cfg.titleKey)) + "</h2>" +
        '<p class="gate-sub">' + esc(t("placeholder.soonSub", { name: t(cfg.titleKey) })) + "</p>" +
        '<div class="gate-actions">' +
        '<button type="button" class="btn btn-primary" data-act="home">' + icon("play", 15) + "<span>" + esc(t("placeholder.backHome")) + "</span></button>" +
        '<button type="button" class="btn btn-ghost" data-act="friends">' + icon("users", 15) + "<span>" + esc(t("placeholder.goFriends")) + "</span></button>" +
        "</div>" +
        "</section>";
    }
    function onClick(e) {
      const btn = e.target.closest("[data-act]");
      if (!btn) return;
      if (btn.dataset.act === "home") MC.go("start");
      else if (btn.dataset.act === "friends") MC.go("channel/friends");
    }
    function mountPlaceholder(host) {
      r = host;
      host.addEventListener("click", onClick);
      offs.push(MC.bus.on("language", () => { if (r) draw(); }));
      draw();
      return {
        cleanup() {
          host.removeEventListener("click", onClick);
          offs.splice(0).forEach((fn) => fn());
          r = null;
        },
      };
    }
    return { titleKey: cfg.titleKey, mount: mountPlaceholder };
  }

  MC.pages = MC.pages || {};
  MC.pages["channel/friends"] = { titleKey: "nav.friends", mount: mount };
  MC.pages["channel/mail"] = makePlaceholder({ titleKey: "nav.mail", eyebrowKey: "nav.channelEyebrow", subKey: "channel.mailSub", iconName: "mail" });
  MC.pages["channel/forum"] = makePlaceholder({ titleKey: "nav.forum", eyebrowKey: "nav.channelEyebrow", subKey: "channel.forumSub", iconName: "forum" });
  MC.pages["channel/plaza"] = makePlaceholder({ titleKey: "nav.plaza", eyebrowKey: "nav.channelEyebrow", subKey: "channel.plazaSub", iconName: "heart" });
})();
