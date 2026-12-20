/* MChub i18n runtime + zh-CN dictionary (default/fallback language).
 * Other languages are loaded from js/lang/*.js and merged via MC_I18N.register.
 * Usage: t("key") / t("key", { name: "x" }); placeholders use {name}.
 */
(function () {
  "use strict";
  const FALLBACK = "zh-CN";
  const LANGS = ["zh-CN", "en-GB", "en-US", "ru", "fr"];
  const CHAIN = { "en-US": ["en-US", "en-GB", FALLBACK], "en-GB": ["en-GB", FALLBACK] };
  const dicts = {};
  let current = FALLBACK;

  function register(code, dict) {
    if (!code || !dict) return;
    if (!dicts[code]) dicts[code] = {};
    Object.assign(dicts[code], dict);
  }

  function lookup(code, key) {
    const d = dicts[code];
    if (d && Object.prototype.hasOwnProperty.call(d, key)) return d[key];
    return undefined;
  }

  function setCurrent(code) {
    current = dicts[code] ? code : FALLBACK;
    try {
      document.documentElement.lang = current;
    } catch (e) {
      /* noop */
    }
    return current;
  }

  function t(key, vars) {
    const k = String(key == null ? "" : key);
    let s;
    const chain = CHAIN[current] || [current, FALLBACK];
    for (const c of chain) {
      s = lookup(c, k);
      if (s !== undefined) break;
    }
    if (s === undefined) s = lookup("en-GB", k);
    if (s === undefined) return k;
    if (typeof s === "function") s = s(vars || {});
    if (vars && typeof s === "string") {
      s = s.replace(/\{(\w+)\}/g, function (m, name) {
        return vars[name] === undefined || vars[name] === null ? m : String(vars[name]);
      });
    }
    return String(s);
  }

  window.t = t;
  const MC = (window.MC = window.MC || {});
  const api = {
    dicts: dicts,
    languages: LANGS,
    register: register,
    t: t,
    setCurrent: setCurrent,
    getCurrent: function () {
      return current;
    },
    has: function (key) {
      return lookup(current, key) !== undefined || lookup(FALLBACK, key) !== undefined;
    },
  };
  MC.i18n = api;
  window.MC_I18N = api;

  /* ------------------------------------------------------------------ */
  /* Simplified Chinese (default / fallback)                             */
  /* ------------------------------------------------------------------ */
  register("zh-CN", {
    /* about */
    "about.eyebrow": "关于 MChub",
    "about.title": "关于 MChub",
    "about.sub": "一个由 MD3 团队与社区共同打磨的 Minecraft 启动器。",
    "about.chip.opensource": "开源",
    "about.chip.ai": "AI 辅助",
    "about.chip.pcl": "遵循 PCL 协议",
    "about.introTitle": "简介",
    "about.intro1": "MChub 是一款面向 Minecraft 玩家的启动器：下载、安装、启动、联机、好友与社区功能都在同一个清爽的界面里。",
    "about.intro2": "启动器绝大部分由 AI 生成，代码与设计遵循龙腾猫跃 PCL 启动器开源协议（部分代码），并已在 GitHub 上开源。",
    "about.intro3": "我们使用 AI：DeepSeek API 参与创作与开发，让一个小团队也能把想法落地。",
    "about.valuesTitle": "方针",
    "about.valuesLine": "发现 · 提问 · 解决 · 免费 · 开源",
    "about.value.discover.name": "发现",
    "about.value.discover.desc": "发现玩家的需求。",
    "about.value.ask.name": "提问",
    "about.value.ask.desc": "询问玩家的想法。",
    "about.value.solve.name": "解决",
    "about.value.solve.desc": "解决玩家的问题。",
    "about.value.free.name": "免费",
    "about.value.free.desc": "免费向玩家开放。",
    "about.value.open.name": "开源",
    "about.value.open.desc": "开源与社区共同进步。",
    "about.wishTitle": "愿望",
    "about.wishBody": "我们衷心希望 MChub 能越来越好，MD3 团队能越来越好，Minecraft 能越来越好，游戏社区能越来越好，世界能越来越好。",
    "about.leaderTitle": "领导者表明",
    "about.leaderBody": "关于 MD3 团队领导者表明：这是世界上最好的团队之一。",
    "about.membersEyebrow": "团队",
    "about.membersTitle": "成员",
    "about.membersSub": "v5.0 整理版 · MD3 团队",
    "about.role.art": "美术",
    "about.role.dev": "开发",
    "about.role.pr": "宣发",
    "about.role.copy": "文案",
    "about.role.boss": "老大",
    "about.tag.art": "美术",
    "about.tag.dev": "开发",
    "about.tag.pr": "宣发",
    "about.tag.copy": "文案",
    "about.tag.boss": "老大",
    "about.member.hlyoyo": "一个人干三个人的活（画画人的）",
    "about.member.mrrky": "最不会写代码之人",
    "about.member.xiaoxiao": "喜欢搞事的吉祥物",
    "about.member.mi": "字迹潦草的文案担当",
    "about.member.lvhejin": "负责 MChub 开发（来自全干）",
    "about.member.kuaite": "从开发一线退下来，领导 MD3 团队",
    "about.eggLabel": "彩蛋",
    "about.eggNote": "社区玩笑，并非真实招聘信息",
    "about.eggTitle": "招人广告（认真的）",
    "about.eggBody": "目前在招人！美术（会做教程）、宣发（脑子灵活）、开发（高富帅 / 钱多活少压力小）；月工资高达 1000000000 元（晚上干活）计划有变；目前缺人，请于工作日 2 月 30 号投简历（¬‿¬）。",
    "about.eggBody2": "以上纯属团队内部玩笑，请勿当真——但如果你真的想加入，欢迎在社区里找我们聊聊。",
    "about.thanksEyebrow": "致谢",
    "about.thanksTitle": "开源致谢",
    "about.thanksSub": "站在巨人的肩膀上。",
    "about.thanks.pclTitle": "PCL 启动器开源协议",
    "about.thanks.pclBody": "感谢龙腾猫跃与 PCL 项目：MChub 部分代码遵循 PCL 启动器开源协议。",
    "about.thanks.aiTitle": "DeepSeek API",
    "about.thanks.aiBody": "感谢 DeepSeek 提供的 AI 能力，让 MChub 的开发与创作成为可能。",
    "about.thanks.communityTitle": "玩家与社区",
    "about.thanks.communityBody": "感谢每一位测试、反馈、提建议的玩家——MChub 因你们而变得更好。",
    "about.foot": "MChub {version} · MD3 团队 · 致敬每一位玩家",

    /* channel */
    "channel.loginTitle": "登录后使用游戏频道",
    "channel.loginSub": "好友、私聊与请求都需要 MChub 账号。登录后即可同步。",
    "channel.loginBtn": "登录 / 注册",
    "channel.loading": "正在加载好友…",
    "channel.loadFailed": "好友列表加载失败",
    "channel.searchPlaceholder": "搜索好友 / 备注",
    "channel.requestsTitle": "好友请求（{n}）",
    "channel.accept": "接受",
    "channel.ignore": "忽略",
    "channel.accepted": "已接受 {name} 的好友请求",
    "channel.ignored": "已忽略 {name} 的好友请求",
    "channel.ignoreUnsupported": "当前后端不支持忽略请求，请到设置页处理。",
    "channel.addFriend": "添加好友",
    "channel.addFriendTitle": "添加好友",
    "channel.addFriendHint": "输入对方的用户名，发送好友请求。",
    "channel.addFriendPlaceholder": "对方的用户名",
    "channel.addFriendSend": "发送请求",
    "channel.addFriendSent": "好友请求已发送给 {username}",
    "channel.addFriendEmpty": "请输入用户名",
    "channel.noFriends": "还没有好友",
    "channel.noFriendsSub": "去添加几个一起玩 Minecraft 的朋友吧。",
    "channel.noMatch": "没有匹配的好友",
    "channel.selectFriend": "选择一位好友开始聊天",
    "channel.selectFriendSub": "消息保存在服务器上，换设备也能看到。",
    "channel.friendsSub": "好友、私聊与好友请求都在这里。",
    "channel.friendOnline": "在线",
    "channel.friendOffline": "离线",
    "channel.tagSpecial": "特别关注",
    "channel.tagMute": "免打扰",
    "channel.tagNormal": "普通",
    "channel.editFriend": "编辑备注 / 标签",
    "channel.removeFriend": "删除好友",
    "channel.removeFriendTitle": "删除好友",
    "channel.removeFriendBody": "确定删除好友 {name} 吗？双方的好友关系与聊天入口会一并移除。",
    "channel.removed": "已删除好友 {name}",
    "channel.remark": "备注",
    "channel.remarkPlaceholder": "给好友一个备注（最多 20 字）",
    "channel.remarkHint": "备注只对自己可见。",
    "channel.remarkTooLong": "备注最多 20 个字符",
    "channel.tag": "标签",
    "channel.tagHint": "标签用于区分重要好友与免打扰好友。",
    "channel.tagSaved": "好友信息已更新",
    "channel.msgLoading": "正在加载消息…",
    "channel.msgLoadFailed": "消息加载失败",
    "channel.msgEmpty": "还没有消息，打个招呼吧。",
    "channel.msgPlaceholder": "输入消息，回车发送…",
    "channel.msgTooLong": "消息太长了（最多 2000 字）",
    "channel.send": "发送",
    "channel.enterHint": "Enter 发送 · Shift+Enter 换行",
    "channel.read": "已读",
    "channel.notFriend": "你们还不是好友，无法发送消息。",
    "channel.bulkMode": "批量删除",
    "channel.bulkCancel": "退出批量",
    "channel.bulkDelete": "删除（{n}）",
    "channel.bulkDeleteBtn": "删除（{n}）",
    "channel.bulkEmpty": "请先勾选要删除的好友",
    "channel.bulkConfirmTitle": "批量删除好友",
    "channel.bulkConfirmBody": "确定删除选中的 {n} 位好友吗？",
    "channel.bulkDone": "已删除 {n} 位好友",
    "channel.mailSub": "站内信件、系统通知与活动提醒都在这里，敬请期待。",
    "channel.forumSub": "贴吧式的讨论区，分享整合包、教程与联机故事，敬请期待。",
    "channel.plazaSub": "交友广场：找到志同道合的 MC 玩家，敬请期待。",

    /* chrome */
    "chrome.minimize": "最小化",
    "chrome.maximize": "最大化 / 还原",
    "chrome.close": "关闭",
    "chrome.browserHint": "浏览器预览 · 桌面端功能不可用",
    "chrome.browserBadge": "浏览器预览",
    "chrome.pageMissing": "页面不存在",
    "chrome.pageError": "页面出错了",

    /* common */
    "common.cancel": "取消",
    "common.close": "关闭",
    "common.save": "保存",
    "common.loading": "加载中…",
    "common.refresh": "刷新",
    "common.reset": "重置",
    "common.retry": "重试",

    /* err */
    "err.unknown": "未知错误",
    "err.needDesktop": "该功能需要在 MChub 桌面端中使用",
    "err.needDesktopLong": "该功能需要通过 MChub 桌面端窗口使用，当前浏览器预览不可用。",
    "err.bridgeTimeout": "桌面端没有响应，请稍后再试",
    "err.notReady": "接口尚未就绪，请稍后再试",
    "err.network": "网络连接失败，请检查服务器地址或网络",
    "err.timeout": "请求超时，请稍后再试",
    "err.forbidden": "没有权限执行该操作",
    "err.rateLimited": "操作太频繁，请稍后再试",

    /* friends (settings) */
    "friends.online": "在线",

    /* login */
    "login.title": "登录 MChub",
    "login.tagline": "一个账号，同步你的好友、聊天与设置。",
    "login.welcome": "欢迎回来，{name}",
    "login.tabLogin": "登录",
    "login.tabRegister": "注册",
    "login.username": "用户名",
    "login.usernamePlaceholder": "2–24 个字符",
    "login.email": "邮箱",
    "login.emailPlaceholder": "you@example.com",
    "login.password": "密码",
    "login.passwordPlaceholder": "至少 8 位",
    "login.base": "服务器地址",
    "login.basePlaceholder": "留空 = 使用当前页面地址",
    "login.baseHint": "可以填写自建的 MChub 服务器地址，例如 http://127.0.0.1:5092。",
    "login.remember": "记住账号",
    "login.auto": "自动登录",
    "login.submitLogin": "登录",
    "login.submitRegister": "注册并登录",
    "login.busy": "请稍候…",
    "login.foot": "继续即表示你同意遵守社区规范。",
    "login.savedTitle": "已保存的账号 · 点击一键登录",
    "login.oneClick": "点击一键登录",
    "login.needPassword": "需要输入密码",
    "login.autoTag": "自动登录",
    "login.savedRemove": "移除已保存账号",
    "login.needCredentials": "请输入邮箱和密码",
    "login.needPassword2": "请输入密码",
    "login.invalidUsername": "用户名需要 2–24 个字符",
    "login.invalidEmail": "邮箱格式不正确",
    "login.shortPassword": "密码至少需要 8 位",
    "login.badCredentials": "邮箱或密码不正确",
    "login.emailTaken": "该邮箱已被注册",
    "login.failed": "操作失败，请稍后再试",
    "login.loggedOut": "已退出登录",
    "login.savedExpired": "保存的登录状态已失效，请重新输入密码",
    "login.feat1Title": "好友与私聊",
    "login.feat1Sub": "QQ 风格的好友列表，消息同步到云端。",
    "login.feat2Title": "联机房间",
    "login.feat2Sub": "创建房间，把地址发给朋友一起玩。",
    "login.feat3Title": "云端设置",
    "login.feat3Sub": "主题、语言与内存设置跟随账号同步。",

    /* nav */
    "nav.mainNav": "主导航",
    "nav.start": "启动",
    "nav.startEyebrow": "MChub · 启动",
    "nav.downloads": "下载",
    "nav.downloadEyebrow": "MChub · 下载中心",
    "nav.vanilla": "原版游戏",
    "nav.vanillaEyebrow": "MChub · 原版游戏",
    "nav.versions": "版本管理",
    "nav.versionsEyebrow": "MChub · 版本管理",
    "nav.shaders": "光影包",
    "nav.shadersEyebrow": "MChub · 光影包",
    "nav.modpacks": "整合包",
    "nav.modpacksEyebrow": "MChub · 整合包",
    "nav.mods": "MOD / 数据包",
    "nav.modsEyebrow": "MChub · MOD / 数据包",
    "nav.rooms": "联机房间",
    "nav.roomsEyebrow": "MChub · 联机房间",
    "nav.channel": "游戏频道",
    "nav.channelEyebrow": "MChub · 游戏频道",
    "nav.mail": "邮箱",
    "nav.forum": "贴吧",
    "nav.friends": "好友",
    "nav.plaza": "交友广场",
    "nav.settings": "设置",
    "nav.settingsEyebrow": "MChub · 设置",
    "nav.login": "登录/注册",
    "nav.account": "账号",
    "nav.about": "关于",
    "nav.aboutEyebrow": "MChub · 关于",
    "nav.expandGroup": "展开 {name}",
    "nav.collapseGroup": "收起 {name}",

    /* placeholder */
    "placeholder.soon": "即将上线",
    "placeholder.soonSub": "{name} 正在建设中，敬请期待。",
    "placeholder.backHome": "返回启动页",
    "placeholder.goFriends": "去好友页",

    /* sub pages */
    "shaders.sub": "用光影让 Minecraft 画面更上一层楼：搜索 Modrinth 光影包，安装到已选版本。",
    "modpack.sub": "一键安装整合包，或导入 / 导出版本 ZIP。",
    "mods.sub": "搜索并安装 MOD 与数据包。",
  });
})();
