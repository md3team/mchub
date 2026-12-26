/* MChub 管理站 v7.2 —— 纯原生 JS，无构建依赖 */
(function () {
  'use strict';

  const $ = (sel, root = document) => root.querySelector(sel);
  const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));
  const ESC = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
  const esc = (s) => String(s == null ? '' : s).replace(/[&<>"']/g, (c) => ESC[c]);
  const fmt = (ts) => {
    if (!ts) return '—';
    const d = new Date(ts);
    if (isNaN(d.getTime())) return '—';
    const p = (n) => String(n).padStart(2, '0');
    return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}`;
  };
  const fmtDate = (ts) => (ts ? fmt(ts).slice(0, 10) : '—');
  const daysText = (d) => (d == null ? '永久' : `${d} 天`);

  const state = {
    token: localStorage.getItem('mchub.admin.token') || '',
    me: null,
    route: 'users',
    page: 1,
    users: { q: '', filter: 'all', total: 0 },
    termsTab: 'library',
    subFilter: 'pending',
    reports: { filter: 'all' },
    rooms: { filter: 'all' },
    scores: { q: '' },
    codes: { filter: 'all' },
  };

  const ROUTES = {
    users: { title: '用户管理', render: renderUsers },
    terms: { title: '标语管理', render: renderTerms },
    reports: { title: '举报处理', render: renderReports },
    rooms: { title: '联机房间', render: renderRooms },
    scores: { title: '隐藏分', render: renderScores },
    codes: { title: 'Support 兑换码', render: renderCodes },
    announcements: { title: '系统公告', render: renderAnnouncements },
  };

  // ------------------------------------------------ 基础

  function toast(msg, isErr) {
    const el = $('#toast');
    el.textContent = msg;
    el.className = 'toast' + (isErr ? ' err' : '');
    clearTimeout(toast._t);
    toast._t = setTimeout(() => el.classList.add('hidden'), 2600);
  }

  async function api(path, opts) {
    opts = opts || {};
    const headers = { 'Content-Type': 'application/json' };
    if (state.token) headers.Authorization = 'Bearer ' + state.token;
    let resp;
    try {
      resp = await fetch(path, {
        method: opts.method || 'GET',
        headers,
        body: opts.body === undefined ? undefined : JSON.stringify(opts.body),
      });
    } catch (e) {
      throw new Error('网络连接失败，请检查到服务器的网络。');
    }
    let data = null;
    const text = await resp.text();
    try { data = text ? JSON.parse(text) : null; } catch (e) { data = null; }
    if (resp.status === 401) {
      if (path !== '/api/admin/login') {
        logoutLocal();
        showLogin();
      }
      throw new Error((data && (data.error || data.message)) || '登录已失效，请重新登录。');
    }
    if (!resp.ok) {
      throw new Error((data && (data.error || data.message)) || `请求失败（${resp.status}）`);
    }
    return data;
  }

  function logoutLocal() {
    state.token = '';
    state.me = null;
    localStorage.removeItem('mchub.admin.token');
  }

  function showLogin() {
    $('#appView').classList.add('hidden');
    $('#loginView').classList.remove('hidden');
    $('#loginMsg').textContent = '';
    setTimeout(() => { const el = $('#loginEmail'); if (el) el.focus(); }, 30);
  }

  function showApp() {
    $('#loginView').classList.add('hidden');
    $('#appView').classList.remove('hidden');
    $('#meName').textContent = state.me ? state.me.username : '管理员';
    route();
  }

  // ------------------------------------------------ 弹层

  function ask(title, bodyHtml, opts) {
    opts = opts || {};
    return new Promise((resolve) => {
      const wrap = document.createElement('div');
      wrap.className = 'modal-backdrop';
      wrap.innerHTML = `<div class="modal ${opts.wide ? 'wide' : ''}">
        <div class="modal-head"><h3>${esc(title)}</h3><button class="icon-btn" data-x>✕</button></div>
        <div class="modal-body">${bodyHtml}</div>
        <div class="modal-foot"><button class="btn ghost" data-x>取消</button><button class="btn ${opts.danger ? 'danger' : 'primary'}" data-ok>${esc(opts.okText || '确定')}</button></div>
      </div>`;
      document.getElementById('modalRoot').appendChild(wrap);
      const close = (v) => { wrap.remove(); resolve(v); };
      $$('[data-x]', wrap).forEach((b) => { b.onclick = () => close(null); });
      $('[data-ok]', wrap).onclick = () => {
        const data = {};
        $$('[name]', wrap).forEach((el) => { data[el.name] = el.type === 'checkbox' ? el.checked : el.value; });
        close(data);
      };
      const first = $('input, textarea, select', wrap);
      if (first) setTimeout(() => first.focus(), 40);
    });
  }

  function viewModal(title, html, wide) {
    const wrap = document.createElement('div');
    wrap.className = 'modal-backdrop';
    wrap.innerHTML = `<div class="modal ${wide ? 'wide' : ''}">
      <div class="modal-head"><h3>${esc(title)}</h3><button class="icon-btn" data-x>✕</button></div>
      <div class="modal-body">${html}</div>
      <div class="modal-foot"><button class="btn primary" data-x>关闭</button></div>
    </div>`;
    document.getElementById('modalRoot').appendChild(wrap);
    const close = () => wrap.remove();
    $$('[data-x]', wrap).forEach((b) => { b.onclick = close; });
    wrap.addEventListener('mousedown', (e) => { if (e.target === wrap) close(); });
    return { wrap, close };
  }

  function copyText(text) {
    const ta = document.createElement('textarea');
    ta.value = text;
    ta.style.position = 'fixed';
    ta.style.left = '-9999px';
    document.body.appendChild(ta);
    ta.select();
    let ok = false;
    try { ok = document.execCommand('copy'); } catch (e) { ok = false; }
    ta.remove();
    if (ok) { toast('已复制到剪贴板'); return; }
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(text).then(() => toast('已复制到剪贴板')).catch(() => toast('复制失败，请手动复制', true));
    } else {
      toast('复制失败，请手动复制', true);
    }
  }

  function pagerHtml(total, page, pageSize, name) {
    const pages = Math.max(1, Math.ceil(total / pageSize));
    return `<div class="pager"><span>共 ${total} 条 · 第 ${page} / ${pages} 页</span>
      <button class="btn small ghost" data-pg="${name}" data-p="${page - 1}" ${page <= 1 ? 'disabled' : ''}>上一页</button>
      <button class="btn small ghost" data-pg="${name}" data-p="${page + 1}" ${page >= pages ? 'disabled' : ''}>下一页</button></div>`;
  }

  function bindPager(root, name, onChange) {
    $$('[data-pg="' + name + '"]', root).forEach((b) => {
      b.onclick = () => { const p = parseInt(b.dataset.p, 10); if (p >= 1) onChange(p); };
    });
  }

  function badge(text, cls) { return `<span class="chip ${cls || ''}">${esc(text)}</span>`; }

  function statusChips(u) {
    let html = '';
    if (u.isAdmin) html += badge('管理员', 'blue');
    if (u.isDeleted) html += badge('已注销', 'gray');
    if (u.isBanned) html += badge('封禁中' + (u.bannedUntil ? '至 ' + fmtDate(u.bannedUntil) : '（永久）'), 'danger');
    if (u.isMuted) html += badge('禁言中' + (u.mutedUntil ? '至 ' + fmtDate(u.mutedUntil) : '（永久）'), 'warn');
    if (u.isSupport) html += badge('Support' + (u.supportExpiresAt ? '至 ' + fmtDate(u.supportExpiresAt) : '（永久）'), 'ok');
    if (!html) html = badge('正常', 'gray');
    return html;
  }

  function userCell(u) {
    const initial = esc((u.username || '?').slice(0, 1).toUpperCase());
    const av = u.avatarUrl ? `<img src="${esc(u.avatarUrl)}" alt="">` : initial;
    return `<div class="user-cell"><span class="avatar">${av}</span><div><b>${esc(u.username)}</b><div class="muted" style="font-size:12px">${esc(u.email || '')}</div></div></div>`;
  }

  // ------------------------------------------------ 路由

  function go(route) {
    if (!ROUTES[route]) route = 'users';
    state.route = route;
    state.page = 1;
    if (location.hash !== '#/' + route) { location.hash = '#/' + route; return; }
    route();
  }

  async function route() {
    const hash = (location.hash || '#/users').replace(/^#\/?/, '') || 'users';
    const name = ROUTES[hash] ? hash : 'users';
    state.route = name;
    $$('#nav a').forEach((a) => a.classList.toggle('active', a.dataset.route === name));
    $('#pageTitle').textContent = ROUTES[name].title;
    document.title = ROUTES[name].title + ' · MChub 管理站';
    $('#content').innerHTML = '<div class="empty">加载中…</div>';
    try {
      await ROUTES[name].render();
    } catch (e) {
      $('#content').innerHTML = `<div class="card"><div class="empty">加载失败：${esc(e.message)}</div></div>`;
    }
  }

  // ================================================ 用户管理

  async function renderUsers() {
    const us = state.users;
    const qs = new URLSearchParams({ q: us.q, filter: us.filter, page: String(state.page), pageSize: '20' });
    const data = await api('/api/admin/users?' + qs.toString());
    us.total = data.total;
    const rows = data.items.map((u) => `<tr>
      <td>${userCell(u)}</td>
      <td>${u.level} <span class="muted">/ ${u.experience} EXP</span></td>
      <td>${statusChips(u)}</td>
      <td>${u.friendCount} 好友 · 被举报 ${u.reportCount} 次</td>
      <td>${fmt(u.createdAt)}<br><span class="muted">最近 ${fmt(u.lastSeenAt)}</span></td>
      <td><button class="btn small primary" data-user="${esc(u.id)}">详情 / 管理</button></td>
    </tr>`).join('');
    $('#content').innerHTML = `<div class="card">
      <div class="toolbar">
        <input id="uQ" placeholder="搜索用户名 / 邮箱" value="${esc(us.q)}" />
        <select id="uFilter">
          <option value="all" ${us.filter === 'all' ? 'selected' : ''}>全部用户</option>
          <option value="support" ${us.filter === 'support' ? 'selected' : ''}>Support 用户</option>
          <option value="banned" ${us.filter === 'banned' ? 'selected' : ''}>封禁中</option>
          <option value="muted" ${us.filter === 'muted' ? 'selected' : ''}>禁言中</option>
          <option value="deleted" ${us.filter === 'deleted' ? 'selected' : ''}>已注销</option>
          <option value="admin" ${us.filter === 'admin' ? 'selected' : ''}>管理员</option>
          <option value="normal" ${us.filter === 'normal' ? 'selected' : ''}>普通用户</option>
        </select>
        <button class="btn primary" id="uSearch">搜索</button>
        <button class="btn ghost" id="uRefresh">刷新</button>
        <span class="grow"></span><span class="muted">共 ${data.total} 位用户</span>
      </div>
      <div class="table-wrap"><table>
        <thead><tr><th>用户</th><th>等级 / 经验</th><th>状态</th><th>社交</th><th>注册 / 最近在线</th><th>操作</th></tr></thead>
        <tbody>${rows || '<tr><td colspan="6"><div class="empty">没有符合条件的用户</div></td></tr>'}</tbody>
      </table></div>
      ${pagerHtml(data.total, data.page, data.pageSize, 'users')}
    </div>`;
    const doSearch = () => { us.q = $('#uQ').value.trim(); us.filter = $('#uFilter').value; state.page = 1; renderUsers().catch((e) => toast(e.message, true)); };
    $('#uSearch').onclick = doSearch;
    $('#uQ').onkeydown = (e) => { if (e.key === 'Enter') doSearch(); };
    $('#uRefresh').onclick = () => renderUsers().catch((e) => toast(e.message, true));
    $$('[data-user]').forEach((b) => { b.onclick = () => openUserDetail(b.dataset.user).catch((e) => toast(e.message, true)); });
    bindPager($('#content'), 'users', (p) => { state.page = p; renderUsers().catch((e) => toast(e.message, true)); });
  }

  async function openUserDetail(id) {
    const data = await api('/api/admin/users/' + id);
    const u = data.user;
    const friends = data.friends.length
      ? data.friends.map((f) => `${esc(f.username)} <span class="chip">Lv.${f.level}</span> ${f.online ? badge('在线', 'ok') : badge('离线', 'gray')}${f.tag ? ' ' + badge(f.tag === 'special' ? '特别关心' : f.tag === 'mute' ? '免打扰' : '普通', 'gray') : ''}`).join('、')
      : '<span class="muted">该用户还没有好友</span>';
    const logs = data.audit.length
      ? data.audit.map((a) => `<div style="padding:6px 0;border-bottom:1px solid var(--line2)"><b>${esc(a.adminName)}</b> · ${esc(a.action)} · ${fmt(a.createdAt)}<br><span class="muted">${esc(a.reason || '')}${a.detail ? '（' + esc(a.detail) + '）' : ''}</span></div>`).join('')
      : '<span class="muted">暂无操作记录</span>';
    const adjusts = data.adjustments.length
      ? data.adjustments.map((a) => `<div style="padding:6px 0;border-bottom:1px solid var(--line2)"><b>${esc(a.adminName)}</b> · ${a.mode === 'set' ? '设定' : '调整'} ${a.oldScore} → ${a.newScore}（${a.delta >= 0 ? '+' : ''}${a.delta}）· ${fmt(a.createdAt)}<br><span class="muted">原因：${esc(a.reason)}</span></div>`).join('')
      : '<span class="muted">暂无隐藏分调整记录</span>';

    const html = `
      <div class="user-cell" style="margin-bottom:12px"><span class="avatar" style="width:46px;height:46px;font-size:18px">${u.avatarUrl ? `<img src="${esc(u.avatarUrl)}" alt="">` : esc((u.username || '?').slice(0, 1).toUpperCase())}</span><div><b style="font-size:17px">${esc(u.username)}</b> <span class="muted">${esc(u.email)}</span><div>${statusChips(u)}</div></div></div>
      <div class="notice">${u.isAdmin ? '这是受保护的管理员账号：不能封禁 / 禁言 / 重置密码 / 注销 / 修改等级或 Support。' : '隐私说明：可查看该用户的好友列表，但不会也不能查看私聊内容。'}</div>
      <dl class="kv">
        <dt>用户 ID</dt><dd class="mono">${esc(u.id)}</dd>
        <dt>等级 / 经验</dt><dd>Lv.${u.level} · ${u.experience} EXP</dd>
        <dt>Support</dt><dd>${u.isSupport ? '有效' + (u.supportExpiresAt ? '（到期：' + fmt(u.supportExpiresAt) + '）' : '（永久）') : '未开通'}</dd>
        <dt>注册时间</dt><dd>${fmt(u.createdAt)}</dd>
        <dt>最近在线</dt><dd>${fmt(u.lastSeenAt)}</dd>
        <dt>注册 IP</dt><dd class="mono">${esc(u.registerIp || '—')}</dd>
        ${u.isBanned ? `<dt>封禁</dt><dd class="danger-text">${u.bannedUntil ? '至 ' + fmt(u.bannedUntil) : '永久'} · 原因：${esc(u.banReason || '—')}</dd>` : ''}
        ${u.isMuted ? `<dt>禁言</dt><dd>${u.mutedUntil ? '至 ' + fmt(u.mutedUntil) : '永久'} · 原因：${esc(u.muteReason || '—')}</dd>` : ''}
        ${u.isDeleted ? `<dt>注销时间</dt><dd>${fmt(u.deletedAt)}</dd>` : ''}
      </dl>
      <div class="row-actions">
        ${u.isAdmin ? '' : (u.isBanned
          ? `<button class="btn small ok" data-act="unban">解除封禁</button>`
          : `<button class="btn small danger" data-act="ban">封禁</button>`)}
        ${u.isAdmin ? '' : (u.isMuted
          ? `<button class="btn small ok" data-act="unmute">解除禁言</button>`
          : `<button class="btn small danger" data-act="mute">禁言</button>`)}
        ${u.isAdmin ? '' : `<button class="btn small" data-act="support">开通 / 续期 Support</button>`}
        ${u.isAdmin || !u.isSupport ? '' : `<button class="btn small ghost" data-act="unsupport">取消 Support</button>`}
        ${u.isAdmin ? '' : `<button class="btn small" data-act="level">修改等级 / 经验</button>`}
        ${u.isAdmin ? '' : `<button class="btn small" data-act="resetpwd">重置密码</button>`}
        ${u.isAdmin ? '' : (u.isDeleted
          ? `<button class="btn small ok" data-act="restore">恢复账号</button>`
          : `<button class="btn small danger" data-act="delete">注销账号</button>`)}
      </div>
      <div class="section-title">好友列表（${data.friends.length}）</div>
      <div>${friends}</div>
      <div class="section-title">隐藏分调整记录（${data.adjustments.length}）</div>
      <div>${adjusts}</div>
      <div class="section-title">操作日志（最近 ${data.audit.length} 条）</div>
      <div>${logs}</div>`;

    const modal = viewModal('用户详情 · ' + u.username, html, true);
    const closeAndReload = async () => { modal.close(); await renderUsers(); };

    const act = async (action, payload, okMsg) => {
      await api(`/api/admin/users/${id}/${action}`, { method: 'POST', body: payload || {} });
      toast(okMsg || '操作成功');
      modal.close();
      await renderUsers();
      await openUserDetail(id);
    };

    const bind = (name, fn) => { const b = $('[data-act="' + name + '"]', modal.wrap); if (b) b.onclick = () => fn().catch((e) => toast(e.message, true)); };

    bind('ban', async () => {
      const r = await ask('封禁用户 · ' + u.username, `
        <label>封禁时长<select name="duration"><option value="1">1 天</option><option value="7">7 天</option><option value="30">30 天</option><option value="">永久</option><option value="custom">自定义天数…</option></select></label>
        <label>自定义天数（选了“自定义”时填，1~3650）<input name="customDays" type="number" min="1" max="3650" placeholder="例如 14" /></label>
        <label>封禁原因（必填）<textarea name="reason" maxlength="200" placeholder="将展示给被封禁的用户"></textarea></label>
        <div class="notice">封禁立即生效：该用户当前登录会话会立刻失效，封禁期间无法登录。到期自动解除。</div>`, { danger: true, okText: '确认封禁' });
      if (!r) return;
      let days = r.duration === '' ? null : (r.duration === 'custom' ? parseInt(r.customDays, 10) : parseInt(r.duration, 10));
      if (r.duration === 'custom' && (!Number.isFinite(days) || days < 1 || days > 3650)) { toast('自定义天数需在 1~3650 之间', true); return; }
      if (!r.reason.trim()) { toast('请填写封禁原因', true); return; }
      await act('ban', { reason: r.reason.trim(), durationDays: days }, '已封禁');
    });

    bind('unban', async () => {
      const r = await ask('解除封禁 · ' + u.username, `<label>原因（必填）<textarea name="reason" maxlength="200"></textarea></label>`, { okText: '解除封禁' });
      if (!r || !r.reason.trim()) return;
      await act('unban', { reason: r.reason.trim() }, '已解除封禁');
    });

    bind('mute', async () => {
      const r = await ask('禁言用户 · ' + u.username, `
        <label>禁言时长<select name="duration"><option value="1">1 天</option><option value="7">7 天</option><option value="30">30 天</option><option value="">永久</option><option value="custom">自定义天数…</option></select></label>
        <label>自定义天数（1~3650）<input name="customDays" type="number" min="1" max="3650" /></label>
        <label>禁言原因（必填）<textarea name="reason" maxlength="200" placeholder="将展示给被禁言的用户"></textarea></label>
        <div class="notice">禁言立即生效：不能发私聊、不能发好友请求；仍可正常登录与浏览。到期自动解除。</div>`, { danger: true, okText: '确认禁言' });
      if (!r) return;
      let days = r.duration === '' ? null : (r.duration === 'custom' ? parseInt(r.customDays, 10) : parseInt(r.duration, 10));
      if (r.duration === 'custom' && (!Number.isFinite(days) || days < 1 || days > 3650)) { toast('自定义天数需在 1~3650 之间', true); return; }
      if (!r.reason.trim()) { toast('请填写禁言原因', true); return; }
      await act('mute', { reason: r.reason.trim(), durationDays: days }, '已禁言');
    });

    bind('unmute', async () => {
      const r = await ask('解除禁言 · ' + u.username, `<label>原因（必填）<textarea name="reason" maxlength="200"></textarea></label>`, { okText: '解除禁言' });
      if (!r || !r.reason.trim()) return;
      await act('unmute', { reason: r.reason.trim() }, '已解除禁言');
    });

    bind('support', async () => {
      const r = await ask('开通 / 续期 Support · ' + u.username, `
        <label>Support 时长<select name="days"><option value="30">30 天</option><option value="90">90 天</option><option value="365">365 天</option><option value="">永久</option><option value="custom">自定义天数…</option></select></label>
        <label>自定义天数（1~3650）<input name="customDays" type="number" min="1" max="3650" /></label>
        <label>原因（必填）<textarea name="reason" maxlength="200"></textarea></label>
        <div class="notice">仍在有效期内的 Support 会从原到期时间顺延；已过期的从现在起算。到期后自动失效。</div>`, { okText: '确认开通' });
      if (!r) return;
      let days = r.days === '' ? null : (r.days === 'custom' ? parseInt(r.customDays, 10) : parseInt(r.days, 10));
      if (r.days === 'custom' && (!Number.isFinite(days) || days < 1 || days > 3650)) { toast('自定义天数需在 1~3650 之间', true); return; }
      if (!r.reason.trim()) { toast('请填写原因', true); return; }
      await act('support', { enabled: true, days, reason: r.reason.trim() }, '已开通 / 续期 Support');
    });

    bind('unsupport', async () => {
      const r = await ask('取消 Support · ' + u.username, `<label>原因（必填）<textarea name="reason" maxlength="200"></textarea></label><div class="notice">取消后立即失效，付费主题等 Support 权益会重新锁定。</div>`, { danger: true, okText: '确认取消' });
      if (!r || !r.reason.trim()) return;
      await act('support', { enabled: false, reason: r.reason.trim() }, '已取消 Support');
    });

    bind('level', async () => {
      const r = await ask('修改等级 / 经验 · ' + u.username, `
        <div class="row2"><label>等级（1~9999）<input name="level" type="number" min="1" max="9999" value="${u.level}" /></label>
        <label>经验值（0~1000000000）<input name="experience" type="number" min="0" max="1000000000" value="${u.experience}" /></label></div>
        <label>原因（必填）<textarea name="reason" maxlength="200"></textarea></label>`, { okText: '保存' });
      if (!r) return;
      const level = parseInt(r.level, 10), experience = parseInt(r.experience, 10);
      if (!Number.isFinite(level) || !Number.isFinite(experience)) { toast('请填写合法的等级与经验值', true); return; }
      if (!r.reason.trim()) { toast('请填写原因', true); return; }
      await act('level', { level, experience, reason: r.reason.trim() }, '已修改等级 / 经验');
    });

    bind('resetpwd', async () => {
      const r = await ask('重置密码 · ' + u.username, `<label>原因（必填）<textarea name="reason" maxlength="200"></textarea></label><div class="notice">将生成一个随机 12 位新密码（只显示这一次），并使该用户所有已登录会话立刻失效。</div>`, { danger: true, okText: '确认重置' });
      if (!r || !r.reason.trim()) return;
      const res = await api(`/api/admin/users/${id}/reset-password`, { method: 'POST', body: { reason: r.reason.trim() } });
      modal.close();
      await renderUsers();
      await ask('新密码（只显示这一次）· ' + u.username, `<div class="notice">请立即把新密码告知该用户。关闭后无法再次查看。</div><div class="mono" style="font-size:20px;font-weight:700;padding:10px 14px;background:#f4f8ff;border-radius:10px;user-select:all;letter-spacing:1px">${esc(res.password)}</div>`, { okText: '我已记下', wide: false });
      openUserDetail(id).catch(() => {});
    });

    bind('delete', async () => {
      const r = await ask('注销账号（软删除）· ' + u.username, `<label>原因（必填）<textarea name="reason" maxlength="200"></textarea></label><div class="notice">账号将被标记“已注销”：不能登录，对外显示“已注销”，用户名与邮箱保留且不能再注册。数据仍保留，可在详情里恢复。</div>`, { danger: true, okText: '确认注销' });
      if (!r || !r.reason.trim()) return;
      await act('delete', { reason: r.reason.trim() }, '已注销该账号');
    });

    bind('restore', async () => {
      const r = await ask('恢复账号 · ' + u.username, `<label>原因（必填）<textarea name="reason" maxlength="200"></textarea></label>`, { okText: '恢复账号' });
      if (!r || !r.reason.trim()) return;
      await act('restore', { reason: r.reason.trim() }, '已恢复账号');
    });
  }

  // ================================================ 标语管理

  async function renderTerms() {
    const tabs = `<div class="tabs">
      <button class="tab ${state.termsTab === 'library' ? 'active' : ''}" data-ttab="library">标语库</button>
      <button class="tab ${state.termsTab === 'submissions' ? 'active' : ''}" data-ttab="submissions">投稿审核</button>
    </div>`;
    if (state.termsTab === 'library') await renderTermLibrary(tabs);
    else await renderTermSubmissions(tabs);
    $$('[data-ttab]').forEach((b) => { b.onclick = () => { state.termsTab = b.dataset.ttab; renderTerms().catch((e) => toast(e.message, true)); }; });
  }

  const TAG_TEXT = { '': '普通', religion: '宗教', folk: '民俗' };
  const CAT_TEXT = { daily: '每日', festival: '节日' };

  async function renderTermLibrary(tabs) {
    const list = await api('/api/admin/terms');
    const rows = list.map((t) => `<tr>
      <td><b>${esc(t.text)}</b></td>
      <td>${CAT_TEXT[t.category] || esc(t.category)}${t.festivalName ? ' · ' + esc(t.festivalName) : ''}</td>
      <td>${t.tag ? badge(TAG_TEXT[t.tag] || t.tag, t.tag === 'religion' ? 'warn' : 'blue') : badge('普通', 'gray')}</td>
      <td>${t.weight}</td>
      <td>${t.active ? badge('启用', 'ok') : badge('停用', 'gray')}</td>
      <td><button class="btn small" data-edit="${esc(t.id)}">编辑</button> <button class="btn small ghost" data-toggle="${esc(t.id)}">${t.active ? '停用' : '启用'}</button> <button class="btn small danger" data-del="${esc(t.id)}">删除</button></td>
    </tr>`).join('');
    $('#content').innerHTML = `${tabs}<div class="card">
      <div class="toolbar"><button class="btn primary" id="termAdd">＋ 新增标语</button><span class="grow"></span><span class="muted">共 ${list.length} 条标语（含停用）· 宗教/民俗标签的标语默认不在客户端展示</span></div>
      <div class="table-wrap"><table><thead><tr><th>标语文本</th><th>分类</th><th>标签</th><th>权重</th><th>状态</th><th>操作</th></tr></thead><tbody>${rows || '<tr><td colspan="6"><div class="empty">还没有标语</div></td></tr>'}</tbody></table></div>
    </div>`;

    const termForm = (t) => `
      <label>标语文本（1~20 字）<textarea name="text" maxlength="200" placeholder="例如：今天也要开心呀">${esc(t ? t.text : '')}</textarea></label>
      <div class="row2">
        <label>分类<select name="category"><option value="daily" ${!t || t.category === 'daily' ? 'selected' : ''}>每日标语</option><option value="festival" ${t && t.category === 'festival' ? 'selected' : ''}>节日标语</option></select></label>
        <label>标签<select name="tag"><option value="" ${!t || !t.tag ? 'selected' : ''}>普通</option><option value="religion" ${t && t.tag === 'religion' ? 'selected' : ''}>宗教</option><option value="folk" ${t && t.tag === 'folk' ? 'selected' : ''}>民俗</option></select></label>
      </div>
      <div class="row2">
        <label>节日名称（仅节日标语需要）<input name="festivalName" value="${esc(t && t.festivalName ? t.festivalName : '')}" maxlength="32" placeholder="例如：春节" /></label>
        <label>权重（1~100，数字越小越靠前）<input name="weight" type="number" min="1" max="100" value="${t ? t.weight : 5}" /></label>
      </div>
      <label style="display:flex;align-items:center;gap:8px;margin-top:4px"><input type="checkbox" name="active" style="width:auto;margin:0" ${!t || t.active ? 'checked' : ''} /> 启用（在客户端标语库中可用）</label>`;

    $('#termAdd').onclick = async () => {
      const r = await ask('新增标语', termForm(null), { okText: '创建' });
      if (!r) return;
      try {
        await api('/api/admin/terms', { method: 'POST', body: { text: r.text, category: r.category, festivalName: r.festivalName, tag: r.tag, weight: parseInt(r.weight, 10) || 1, active: r.active } });
        toast('已新增标语');
        renderTerms();
      } catch (e) { toast(e.message, true); }
    };
    $$('[data-edit]').forEach((b) => {
      b.onclick = async () => {
        const t = list.find((x) => x.id === b.dataset.edit);
        const r = await ask('编辑标语', termForm(t), { okText: '保存' });
        if (!r) return;
        try {
          await api('/api/admin/terms/' + t.id, { method: 'PUT', body: { text: r.text, category: r.category, festivalName: r.festivalName, tag: r.tag, weight: parseInt(r.weight, 10) || 1, active: r.active } });
          toast('已保存');
          renderTerms();
        } catch (e) { toast(e.message, true); }
      };
    });
    $$('[data-toggle]').forEach((b) => {
      b.onclick = async () => {
        const t = list.find((x) => x.id === b.dataset.toggle);
        try {
          await api('/api/admin/terms/' + t.id, { method: 'PUT', body: { active: !t.active } });
          toast(t.active ? '已停用' : '已启用');
          renderTerms();
        } catch (e) { toast(e.message, true); }
      };
    });
    $$('[data-del]').forEach((b) => {
      b.onclick = async () => {
        const t = list.find((x) => x.id === b.dataset.del);
        const r = await ask('删除标语', `<div class="notice">确定要删除这条标语吗？删除后不可恢复。</div><p><b>${esc(t.text)}</b></p>`, { danger: true, okText: '删除' });
        if (!r) return;
        try {
          await api('/api/admin/terms/' + t.id, { method: 'DELETE' });
          toast('已删除');
          renderTerms();
        } catch (e) { toast(e.message, true); }
      };
    });
  }

  async function renderTermSubmissions(tabs) {
    const st = state.subFilter;
    const data = await api('/api/admin/term-submissions?status=' + encodeURIComponent(st) + '&page=1&pageSize=100');
    const SUB_STATUS = { pending: ['待审核', 'warn'], approved: ['已通过', 'ok'], rejected: ['已拒绝', 'gray'] };
    const rows = data.items.map((s) => {
      const badgeInfo = SUB_STATUS[s.status] || [s.status, 'gray'];
      const ops = s.status === 'pending'
        ? `<button class="btn small ok" data-appr="${esc(s.id)}">通过…</button> <button class="btn small danger" data-rej="${esc(s.id)}">驳回…</button>`
        : `<span class="muted">${esc(s.reviewNote || '—')}</span>`;
      return `<tr>
        <td><b>${esc(s.username)}</b><div class="muted mono" style="font-size:11px">${esc(s.userId)}</div></td>
        <td style="max-width:360px">${esc(s.text)}</td>
        <td>${badge(badgeInfo[0], badgeInfo[1])}</td>
        <td>${fmt(s.createdAt)}${s.reviewedAt ? '<br><span class="muted">审核 ' + fmt(s.reviewedAt) + '</span>' : ''}</td>
        <td>${ops}</td>
      </tr>`;
    }).join('');
    $('#content').innerHTML = `${tabs}<div class="card">
      <div class="toolbar">
        <button class="tab ${st === 'pending' ? 'active' : ''}" data-sub="pending">待审核</button>
        <button class="tab ${st === 'approved' ? 'active' : ''}" data-sub="approved">已通过</button>
        <button class="tab ${st === 'rejected' ? 'active' : ''}" data-sub="rejected">已拒绝</button>
        <button class="tab ${st === 'all' ? 'active' : ''}" data-sub="all">全部</button>
        <span class="grow"></span><span class="muted">共 ${data.total} 条投稿</span>
      </div>
      <div class="table-wrap"><table><thead><tr><th>投稿人</th><th>投稿内容</th><th>状态</th><th>投稿 / 审核时间</th><th>操作</th></tr></thead><tbody>${rows || '<tr><td colspan="5"><div class="empty">没有符合条件的投稿</div></td></tr>'}</tbody></table></div>
      <div class="notice" style="margin-top:12px">通过时可编辑文本并设置分类、节日名、标签与权重，通过后成为正式标语；驳回理由仅后台可见，同时会通知投稿人。</div>
    </div>`;
    $$('[data-sub]').forEach((b) => { b.onclick = () => { state.subFilter = b.dataset.sub; renderTerms().catch((e) => toast(e.message, true)); }; });
    $$('[data-appr]').forEach((b) => {
      b.onclick = async () => {
        const s = data.items.find((x) => x.id === b.dataset.appr);
        const r = await ask('通过投稿 · ' + s.username, `
          <label>标语文本（可编辑，1~20 字）<textarea name="text" maxlength="200">${esc(s.text)}</textarea></label>
          <div class="row2">
            <label>分类<select name="category"><option value="daily">每日标语</option><option value="festival">节日标语</option></select></label>
            <label>标签<select name="tag"><option value="">普通</option><option value="religion">宗教</option><option value="folk">民俗</option></select></label>
          </div>
          <div class="row2">
            <label>节日名称（节日标语必填）<input name="festivalName" maxlength="32" placeholder="例如：春节" /></label>
            <label>权重（1~100）<input name="weight" type="number" min="1" max="100" value="5" /></label>
          </div>
          <label>备注（选填）<input name="note" maxlength="200" /></label>`, { okText: '通过并加入标语库' });
        if (!r) return;
        try {
          await api('/api/admin/term-submissions/' + s.id + '/approve', { method: 'POST', body: { text: r.text, category: r.category, festivalName: r.festivalName, tag: r.tag, weight: parseInt(r.weight, 10) || 5, note: r.note } });
          toast('已通过并加入标语库');
          renderTerms();
        } catch (e) { toast(e.message, true); }
      };
    });
    $$('[data-rej]').forEach((b) => {
      b.onclick = async () => {
        const s = data.items.find((x) => x.id === b.dataset.rej);
        const r = await ask('驳回投稿 · ' + s.username, `<div class="notice">投稿内容：${esc(s.text)}</div><label>驳回理由（必填，会通知投稿人）<textarea name="note" maxlength="200"></textarea></label>`, { danger: true, okText: '驳回' });
        if (!r || !r.note.trim()) return;
        try {
          await api('/api/admin/term-submissions/' + s.id + '/reject', { method: 'POST', body: { note: r.note.trim() } });
          toast('已驳回');
          renderTerms();
        } catch (e) { toast(e.message, true); }
      };
    });
  }

  // ================================================ 举报处理

  const REPORT_STATUS = { open: ['待处理', 'warn'], handled: ['已处理', 'ok'], rejected: ['已驳回', 'gray'] };
  const REPORT_CATS = { spam: '垃圾广告', abuse: '辱骂 / 骚扰', cheat: '外挂 / 作弊', inappropriate: '不当内容', impersonation: '冒充他人', other: '其他' };

  async function renderReports() {
    const data = await api('/api/admin/reports?status=' + encodeURIComponent(state.reports.filter) + '&page=1&pageSize=100');
    const rows = data.items.map((r) => {
      const st = REPORT_STATUS[r.status] || [r.status, 'gray'];
      return `<tr>
        <td><b>${esc(r.reporterName)}</b></td>
        <td>${r.targetUsername ? '<b>' + esc(r.targetUsername) + '</b>' : '<span class="muted">（未指定）</span>'}</td>
        <td>${esc(REPORT_CATS[r.category] || r.category)}</td>
        <td style="max-width:340px">${esc(r.description)}</td>
        <td>${badge(st[0], st[1])}${r.handleNote ? '<div class="muted" style="font-size:12px;margin-top:4px">' + esc(r.handleNote) + '</div>' : ''}${r.handledByName ? '<div class="muted" style="font-size:11.5px">处理人：' + esc(r.handledByName) + ' · ' + fmt(r.handledAt) + '</div>' : ''}</td>
        <td>${fmt(r.createdAt)}</td>
        <td>${r.status === 'open' ? `<button class="btn small primary" data-handle="${esc(r.id)}">处理…</button>` : '<span class="muted">—</span>'}</td>
      </tr>`;
    }).join('');
    $('#content').innerHTML = `<div class="card">
      <div class="toolbar">
        <select id="rFilter">
          <option value="all" ${state.reports.filter === 'all' ? 'selected' : ''}>全部举报</option>
          <option value="open" ${state.reports.filter === 'open' ? 'selected' : ''}>待处理</option>
          <option value="handled" ${state.reports.filter === 'handled' ? 'selected' : ''}>已处理</option>
          <option value="rejected" ${state.reports.filter === 'rejected' ? 'selected' : ''}>已驳回</option>
        </select>
        <button class="btn ghost" id="rRefresh">刷新</button>
        <span class="grow"></span><span class="muted">共 ${data.total} 条</span>
      </div>
      <div class="table-wrap"><table><thead><tr><th>举报人</th><th>被举报人</th><th>类别</th><th>描述</th><th>状态 / 处理</th><th>举报时间</th><th>操作</th></tr></thead><tbody>${rows || '<tr><td colspan="7"><div class="empty">暂无举报</div></td></tr>'}</tbody></table></div>
      <div class="notice" style="margin-top:12px">处理举报时可填写备注，并可同时封禁 / 禁言被举报人；处理结果会自动生成站内通知发给举报人。</div>
    </div>`;
    $('#rFilter').onchange = () => { state.reports.filter = $('#rFilter').value; renderReports().catch((e) => toast(e.message, true)); };
    $('#rRefresh').onclick = () => renderReports().catch((e) => toast(e.message, true));
    $$('[data-handle]').forEach((b) => {
      b.onclick = async () => {
        const rp = data.items.find((x) => x.id === b.dataset.handle);
        const options = `<option value="handled">已处理（支持 / 认可举报）</option><option value="rejected">已驳回（不认可举报）</option>`;
        const isTargetAdmin = rp.targetUsername && (rp.targetUsername === 'LuHongJian' || rp.targetUsername === 'Kuaite_15' || rp.targetUsername === 'HcYOYO');
        const r = await ask('处理举报 · 举报人 ' + rp.reporterName + (rp.targetUsername ? ' → ' + rp.targetUsername : ''), `
          <div class="notice">举报内容：${esc(REPORT_CATS[rp.category] || rp.category)} · ${esc(rp.description)}</div>
          <label>处理结果<select name="action">${options}</select></label>
          <label>处理备注（必填，会通知举报人）<textarea name="note" maxlength="500"></textarea></label>
          ${rp.targetUserId && !isTargetAdmin ? `<div class="row2">
            <label>同时封禁被举报人（天，留空不封禁）<input name="banDays" type="number" min="1" max="3650" placeholder="留空 = 不封禁" /></label>
            <label>同时禁言被举报人（天，留空不禁言）<input name="muteDays" type="number" min="1" max="3650" placeholder="留空 = 不禁言" /></label>
          </div>
          <div class="row2">
            <label>封禁原因（选填）<input name="banReason" maxlength="200" placeholder="默认使用处理备注" /></label>
            <label>禁言原因（选填）<input name="muteReason" maxlength="200" placeholder="默认使用处理备注" /></label>
          </div>` : ''}`, { wide: true, okText: '提交处理结果' });
        if (!r) return;
        if (!r.note.trim()) { toast('请填写处理备注', true); return; }
        const body = { action: r.action, note: r.note.trim() };
        if (r.action === 'handled' && rp.targetUserId && r.banDays) { body.banDays = parseInt(r.banDays, 10); if (r.banReason && r.banReason.trim()) body.banReason = r.banReason.trim(); }
        if (r.action === 'handled' && rp.targetUserId && r.muteDays) { body.muteDays = parseInt(r.muteDays, 10); if (r.muteReason && r.muteReason.trim()) body.muteReason = r.muteReason.trim(); }
        try {
          await api('/api/admin/reports/' + rp.id + '/handle', { method: 'POST', body });
          toast('已处理并通知举报人');
          renderReports();
        } catch (e) { toast(e.message, true); }
      };
    });
  }

  // ================================================ 联机房间

  async function renderRooms() {
    const data = await api('/api/admin/rooms?status=' + encodeURIComponent(state.rooms.filter) + '&page=1&pageSize=100');
    const rows = data.items.map((r) => `<tr>
      <td><b>${esc(r.name)}</b><div class="muted mono" style="font-size:11px">${esc(r.id)}</div></td>
      <td>${esc(r.ownerName)}</td>
      <td>${esc({ public: '公开', friend: '好友', password: '密码' }[r.mode] || r.mode)}${r.hasPassword ? ' · 有密码' : ''}${r.verifyOfficial ? ' · 验证正版' : ''}</td>
      <td>${r.members.length} / ${r.maxPlayers}<div style="margin-top:4px">${r.members.map((m) => badge(m.username + (m.online ? ' ●' : ''), m.online ? 'ok' : 'gray')).join(' ')}</div></td>
      <td>${r.isClosed ? badge('已关闭', 'gray') + (r.closedReason ? '<div class="muted" style="font-size:12px">' + esc(r.closedReason) + '</div>' : '') : badge('活跃', 'ok')}</td>
      <td>${fmt(r.createdAt)}<br><span class="muted">最后活跃 ${fmt(r.lastActiveAt)}</span></td>
      <td>${esc(r.gameAddress || '—')}</td>
      <td>${r.isClosed ? '<span class="muted">—</span>' : `<button class="btn small danger" data-close="${esc(r.id)}">强制关闭…</button>`}</td>
    </tr>`).join('');
    $('#content').innerHTML = `<div class="card">
      <div class="toolbar">
        <button class="tab ${state.rooms.filter === 'all' ? 'active' : ''}" data-rf="all">全部（${data.activeCount + data.closedCount}）</button>
        <button class="tab ${state.rooms.filter === 'active' ? 'active' : ''}" data-rf="active">活跃（${data.activeCount}）</button>
        <button class="tab ${state.rooms.filter === 'closed' ? 'active' : ''}" data-rf="closed">已关闭（${data.closedCount}）</button>
        <button class="btn ghost" id="rmRefresh" style="margin-left:8px">刷新</button>
      </div>
      <div class="table-wrap"><table><thead><tr><th>房间</th><th>房主</th><th>模式</th><th>成员</th><th>状态</th><th>创建 / 活跃</th><th>游戏地址</th><th>操作</th></tr></thead><tbody>${rows || '<tr><td colspan="8"><div class="empty">暂无房间</div></td></tr>'}</tbody></table></div>
    </div>`;
    $$('[data-rf]').forEach((b) => { b.onclick = () => { state.rooms.filter = b.dataset.rf; renderRooms().catch((e) => toast(e.message, true)); }; });
    $('#rmRefresh').onclick = () => renderRooms().catch((e) => toast(e.message, true));
    $$('[data-close]').forEach((b) => {
      b.onclick = async () => {
        const r = await ask('强制关闭房间', `<label>关闭原因（必填）<textarea name="reason" maxlength="200"></textarea></label><div class="notice">关闭后所有成员会被移出房间，且不能再次加入。</div>`, { danger: true, okText: '确认关闭' });
        if (!r || !r.reason.trim()) return;
        try {
          await api('/api/admin/rooms/' + b.dataset.close + '/close', { method: 'POST', body: { reason: r.reason.trim() } });
          toast('房间已关闭');
          renderRooms();
        } catch (e) { toast(e.message, true); }
      };
    });
  }

  // ================================================ 隐藏分

  async function renderScores() {
    const q = state.scores.q;
    const data = await api('/api/admin/scores?q=' + encodeURIComponent(q) + '&page=1&pageSize=100');
    const rows = data.items.map((s) => `<tr>
      <td><b>${esc(s.username)}</b><div class="muted" style="font-size:12px">${esc(s.email)}</div></td>
      <td>Lv.${s.level}</td>
      <td>${s.isSupport ? badge('Support', 'ok') : '<span class="muted">—</span>'}</td>
      <td><b style="font-size:15px">${s.score}</b> <span class="muted">/ ${s.cap}</span></td>
      <td>${s.deltaTotal ? (s.deltaTotal > 0 ? '+' : '') + s.deltaTotal : '<span class="muted">0</span>'}</td>
      <td>${s.isDeleted ? badge('已注销', 'gray') : s.isBanned ? badge('封禁中', 'danger') : s.isMuted ? badge('禁言中', 'warn') : badge('正常', 'gray')}</td>
      <td><button class="btn small ghost" data-sdetail="${esc(s.userId)}">明细</button> <button class="btn small primary" data-sadjust="${esc(s.userId)}">调整分数…</button></td>
    </tr>`).join('');
    $('#content').innerHTML = `<div class="card">
      <div class="toolbar">
        <input id="sQ" placeholder="搜索用户名 / 邮箱" value="${esc(q)}" />
        <button class="btn primary" id="sSearch">搜索</button>
        <button class="btn ghost" id="sRefresh">刷新</button>
        <span class="grow"></span><span class="muted">共 ${data.total} 位用户 · 按分数从低到高</span>
      </div>
      <div class="table-wrap"><table><thead><tr><th>用户</th><th>等级</th><th>Support</th><th>隐藏分 / 上限</th><th>累计调整</th><th>状态</th><th>操作</th></tr></thead><tbody>${rows || '<tr><td colspan="7"><div class="empty">没有用户</div></td></tr>'}</tbody></table></div>
      <div class="notice" style="margin-top:12px">隐藏分规则：初始 150 分，每日自动恢复 1 分；上限 = 150 减去同一 IP 注册账号数的扣减（>3 扣 20、>5 扣 30、>10 扣 50）。管理员可加/减分或直接设定分数，每次调整需填写原因并留记录。</div>
    </div>`;
    const doSearch = () => { state.scores.q = $('#sQ').value.trim(); renderScores().catch((e) => toast(e.message, true)); };
    $('#sSearch').onclick = doSearch;
    $('#sQ').onkeydown = (e) => { if (e.key === 'Enter') doSearch(); };
    $('#sRefresh').onclick = () => renderScores().catch((e) => toast(e.message, true));
    $$('[data-sdetail]').forEach((b) => {
      b.onclick = async () => {
        try {
          const d = await api('/api/admin/scores/' + b.dataset.sdetail);
          const ded = d.deductions.length ? d.deductions.map((x) => `<li>${esc(x.reason)}（-${x.amount}）</li>`).join('') : '<li class="muted">无扣减</li>';
          const adj = d.adjustments.length ? d.adjustments.map((a) => `<div style="padding:6px 0;border-bottom:1px solid var(--line2)"><b>${esc(a.adminName)}</b> · ${a.mode === 'set' ? '设定' : '调整'} ${a.oldScore} → ${a.newScore}（${a.delta >= 0 ? '+' : ''}${a.delta}）· ${fmt(a.createdAt)}<br><span class="muted">原因：${esc(a.reason)}</span></div>`).join('') : '<span class="muted">暂无调整记录</span>';
          viewModal('隐藏分明细 · ' + d.user.username, `
            <dl class="kv">
              <dt>用户</dt><dd>${esc(d.user.username)}（${esc(d.user.email)}）</dd>
              <dt>当前隐藏分</dt><dd><b style="font-size:18px">${d.user.score}</b> / 上限 ${d.user.cap}（基础 ${d.baseCap}，每日恢复 ${d.recoveryPerDay}）</dd>
              <dt>最近恢复日期</dt><dd>${esc(d.lastRecoveryDate || '—')}</dd>
              <dt>扣分明细</dt><dd><ul style="margin:0;padding-left:18px">${ded}</ul></dd>
            </dl>
            <div class="section-title">调整记录（${d.adjustments.length}）</div><div>${adj}</div>`, true);
        } catch (e) { toast(e.message, true); }
      };
    });
    $$('[data-sadjust]').forEach((b) => {
      b.onclick = async () => {
        const s = data.items.find((x) => x.userId === b.dataset.sadjust);
        const r = await ask('调整隐藏分 · ' + s.username, `
          <div class="notice">当前分数：<b>${s.score}</b> / 上限 ${s.cap}</div>
          <div class="row2">
            <label>调整方式<select name="mode"><option value="delta">加 / 减分（delta）</option><option value="set">直接设定分数（set）</option></select></label>
            <label>数值（delta: -1000~1000；set: 0~150）<input name="value" type="number" required /></label>
          </div>
          <label>原因（必填）<textarea name="reason" maxlength="200"></textarea></label>`, { okText: '确认调整' });
        if (!r) return;
        const value = parseInt(r.value, 10);
        if (!Number.isFinite(value)) { toast('请填写合法数值', true); return; }
        if (!r.reason.trim()) { toast('请填写调整原因', true); return; }
        try {
          const res = await api('/api/admin/scores/' + s.userId + '/adjust', { method: 'POST', body: { mode: r.mode, value, reason: r.reason.trim() } });
          toast('已调整：' + s.score + ' → ' + res.score);
          renderScores();
        } catch (e) { toast(e.message, true); }
      };
    });
  }

  // ================================================ Support 兑换码

  const CODE_STATE = { unused: ['未使用', 'ok'], used: ['已使用', 'blue'], revoked: ['已作废', 'gray'], expired: ['已过期', 'warn'] };

  async function renderCodes() {
    const data = await api('/api/admin/support-codes?status=' + encodeURIComponent(state.codes.filter) + '&page=1&pageSize=100');
    const rows = data.items.map((c) => {
      const st = CODE_STATE[c.state] || [c.state, 'gray'];
      return `<tr>
        <td class="mono" style="font-size:14px;letter-spacing:.5px"><b>${esc(c.code)}</b></td>
        <td>${daysText(c.supportDays)}</td>
        <td>${c.expiresAt ? fmt(c.expiresAt) : '永久有效'}</td>
        <td>${badge(st[0], st[1])}</td>
        <td>${c.usedByName ? esc(c.usedByName) + '<br><span class="muted">' + fmt(c.usedAt) + '</span>' : '<span class="muted">—</span>'}</td>
        <td>${esc(c.note || '—')}</td>
        <td>${esc(c.createdByName)}<br><span class="muted">${fmt(c.createdAt)}</span></td>
        <td>${c.state === 'unused' ? `<button class="btn small danger" data-revoke="${esc(c.id)}">作废…</button>` : '<span class="muted">—</span>'}</td>
      </tr>`;
    }).join('');
    $('#content').innerHTML = `<div class="card">
      <div class="toolbar">
        <button class="tab ${state.codes.filter === 'all' ? 'active' : ''}" data-cf="all">全部</button>
        <button class="tab ${state.codes.filter === 'unused' ? 'active' : ''}" data-cf="unused">未使用</button>
        <button class="tab ${state.codes.filter === 'used' ? 'active' : ''}" data-cf="used">已使用</button>
        <button class="tab ${state.codes.filter === 'revoked' ? 'active' : ''}" data-cf="revoked">已作废</button>
        <button class="tab ${state.codes.filter === 'expired' ? 'active' : ''}" data-cf="expired">已过期</button>
        <span class="grow"></span>
        <button class="btn primary" id="codeGen">＋ 生成兑换码</button>
        <button class="btn ghost" id="codeRefresh">刷新</button>
      </div>
      <div class="table-wrap"><table><thead><tr><th>兑换码</th><th>Support 时长</th><th>兑换截止</th><th>状态</th><th>使用者</th><th>备注</th><th>创建</th><th>操作</th></tr></thead><tbody>${rows || '<tr><td colspan="8"><div class="empty">还没有兑换码，点右上角“生成兑换码”</div></td></tr>'}</tbody></table></div>
      <div class="notice" style="margin-top:12px">兑换码为一次性使用，格式 MCHUB-XXXX-XXXX-XXXX；可设置 Support 时长（30/90/365 天或永久）与兑换截止有效期。旧固定兑换码已作废，只认这里生成的兑换码。</div>
    </div>`;
    $$('[data-cf]').forEach((b) => { b.onclick = () => { state.codes.filter = b.dataset.cf; renderCodes().catch((e) => toast(e.message, true)); }; });
    $('#codeRefresh').onclick = () => renderCodes().catch((e) => toast(e.message, true));
    $('#codeGen').onclick = async () => {
      const r = await ask('生成 Support 兑换码', `
        <div class="row2">
          <label>数量（1~50）<input name="count" type="number" min="1" max="50" value="1" /></label>
          <label>Support 时长<select name="supportDays"><option value="30">30 天</option><option value="90">90 天</option><option value="365">365 天</option><option value="">永久</option><option value="custom">自定义天数…</option></select></label>
        </div>
        <label>自定义 Support 天数（1~3650）<input name="customSupportDays" type="number" min="1" max="3650" /></label>
        <div class="row2">
          <label>兑换截止有效期<select name="expiresInDays"><option value="">永久有效</option><option value="7">7 天内有效</option><option value="30">30 天内有效</option><option value="90">90 天内有效</option><option value="custom">自定义天数…</option></select></label>
          <label>自定义截止天数（1~3650）<input name="customExpires" type="number" min="1" max="3650" /></label>
        </div>
        <label>备注（选填，≤100 字）<input name="note" maxlength="100" placeholder="例如：活动赠送 / 补偿" /></label>
        <div class="notice">生成后请复制兑换码发给用户；兑换码只能使用一次。</div>`, { okText: '生成', wide: true });
      if (!r) return;
      const count = parseInt(r.count, 10);
      if (!Number.isFinite(count) || count < 1 || count > 50) { toast('数量需在 1~50 之间', true); return; }
      let supportDays = r.supportDays === '' ? null : (r.supportDays === 'custom' ? parseInt(r.customSupportDays, 10) : parseInt(r.supportDays, 10));
      if (r.supportDays === 'custom' && (!Number.isFinite(supportDays) || supportDays < 1 || supportDays > 3650)) { toast('自定义 Support 天数需在 1~3650 之间', true); return; }
      let expiresInDays = r.expiresInDays === '' ? null : (r.expiresInDays === 'custom' ? parseInt(r.customExpires, 10) : parseInt(r.expiresInDays, 10));
      if (r.expiresInDays === 'custom' && (!Number.isFinite(expiresInDays) || expiresInDays < 1 || expiresInDays > 3650)) { toast('自定义截止天数需在 1~3650 之间', true); return; }
      try {
        const res = await api('/api/admin/support-codes', { method: 'POST', body: { count, supportDays, expiresInDays, note: r.note || '' } });
        const codes = res.items.map((x) => x.code).join('\n');
        renderCodes();
        const m = viewModal('已生成 ' + res.items.length + ' 个兑换码', `<div class="notice">请复制下面的兑换码发给用户（每个只能使用一次）。</div><textarea id="genCodes" readonly style="min-height:120px;font-family:Consolas,monospace;font-size:14px">${esc(codes)}</textarea><div style="margin-top:10px"><button class="btn primary" id="copyCodes">复制全部兑换码</button></div>`, false);
        const btn = $('#copyCodes', m.wrap);
        if (btn) btn.onclick = () => copyText(codes);
      } catch (e) { toast(e.message, true); }
    };
    $$('[data-revoke]').forEach((b) => {
      b.onclick = async () => {
        const c = data.items.find((x) => x.id === b.dataset.revoke);
        const r = await ask('作废兑换码', `<div class="notice">作废后该兑换码将无法再被兑换。</div><p class="mono"><b>${esc(c.code)}</b></p><label>作废原因（必填）<textarea name="reason" maxlength="200"></textarea></label>`, { danger: true, okText: '确认作废' });
        if (!r || !r.reason.trim()) return;
        try {
          await api('/api/admin/support-codes/' + c.id + '/revoke', { method: 'POST', body: { reason: r.reason.trim() } });
          toast('已作废');
          renderCodes();
        } catch (e) { toast(e.message, true); }
      };
    });
  }

  // ================================================ 系统公告

  async function renderAnnouncements() {
    const data = await api('/api/admin/announcements');
    const rows = data.items.map((a) => `<tr>
      <td><b>${esc(a.title)}</b></td>
      <td style="max-width:520px;white-space:pre-wrap">${esc(a.body)}</td>
      <td>${esc(a.createdByName)}<br><span class="muted">${fmt(a.createdAt)}</span></td>
      <td><button class="btn small danger" data-adel="${esc(a.id)}">删除</button></td>
    </tr>`).join('');
    $('#content').innerHTML = `<div class="card">
      <div class="section-title">发布系统公告</div>
      <div class="notice">系统公告为广播：会显示在所有客户端「游戏频道 → 邮箱」页面的“系统公告”区域。</div>
      <label>标题（1~80 字）<input id="annTitle" maxlength="80" placeholder="例如：服务器维护通知" /></label>
      <label>正文（1~2000 字）<textarea id="annBody" maxlength="2000" style="min-height:110px"></textarea></label>
      <button class="btn primary" id="annPublish">发布公告</button>
    </div>
    <div class="card">
      <div class="section-title">已发布公告（${data.items.length}）</div>
      <div class="table-wrap"><table><thead><tr><th>标题</th><th>正文</th><th>发布人 / 时间</th><th>操作</th></tr></thead><tbody>${rows || '<tr><td colspan="4"><div class="empty">还没有系统公告</div></td></tr>'}</tbody></table></div>
    </div>`;
    $('#annPublish').onclick = async () => {
      const title = $('#annTitle').value.trim(), body = $('#annBody').value.trim();
      if (!title) { toast('请填写公告标题', true); return; }
      if (!body) { toast('请填写公告正文', true); return; }
      try {
        await api('/api/admin/announcements', { method: 'POST', body: { title, body } });
        toast('公告已发布');
        renderAnnouncements();
      } catch (e) { toast(e.message, true); }
    };
    $$('[data-adel]').forEach((b) => {
      b.onclick = async () => {
        const a = data.items.find((x) => x.id === b.dataset.adel);
        const r = await ask('删除公告', `<div class="notice">确定删除这条公告吗？删除后客户端不再显示。</div><p><b>${esc(a.title)}</b></p>`, { danger: true, okText: '删除' });
        if (!r) return;
        try {
          await api('/api/admin/announcements/' + a.id, { method: 'DELETE' });
          toast('已删除');
          renderAnnouncements();
        } catch (e) { toast(e.message, true); }
      };
    });
  }

  // ------------------------------------------------ 事件绑定

  $('#loginForm').addEventListener('submit', async (e) => {
    e.preventDefault();
    const btn = $('#loginBtn');
    btn.disabled = true;
    $('#loginMsg').textContent = '';
    try {
      const res = await api('/api/admin/login', { method: 'POST', body: { email: $('#loginEmail').value.trim(), password: $('#loginPassword').value } });
      state.token = res.accessToken;
      state.me = res.user;
      localStorage.setItem('mchub.admin.token', state.token);
      $('#loginPassword').value = '';
      showApp();
    } catch (err) {
      $('#loginMsg').textContent = err.message;
    } finally {
      btn.disabled = false;
    }
  });

  $('#logoutBtn').onclick = () => {
    logoutLocal();
    showLogin();
    toast('已退出登录');
  };

  window.addEventListener('hashchange', () => {
    if (state.token && state.me) route();
  });

  (async function boot() {
    if (!state.token) { showLogin(); return; }
    try {
      state.me = await api('/api/admin/me');
      showApp();
    } catch (e) {
      logoutLocal();
      showLogin();
    }
  })();
})();
